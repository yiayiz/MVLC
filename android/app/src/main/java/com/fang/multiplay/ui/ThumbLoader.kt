package com.fang.multiplay.ui

import android.content.Context
import android.graphics.Bitmap
import android.media.MediaMetadataRetriever
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.util.LruCache
import android.util.Size
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.player.HttpMediaDataSource
import com.fang.multiplay.player.SmbMediaDataSource
import com.fang.multiplay.source.HttpClients
import com.fang.multiplay.source.SmbSessionManager
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors

/**
 * 缩略图加载：内存 LRU + 磁盘缓存（ThumbStore）。
 * 本地视频用 MediaStore 缩略图 / MediaMetadataRetriever 生成；远程视频（SMB/WebDAV/HTTP）用
 * MediaMetadataRetriever + 随机读取数据源按需生成，只对可见项触发、并发 2 路，避免大目录卡顿。
 */
object ThumbLoader {
    private const val TARGET_W = 480
    private const val TARGET_H = 270

    private val executor = Executors.newFixedThreadPool(2) { r ->
        Thread(r, "mvlc-thumb").apply { isDaemon = true }
    }
    private val mainHandler = Handler(Looper.getMainLooper())
    private val memory = object : LruCache<String, Bitmap>(32 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }
    private val pending = ConcurrentHashMap<String, MutableList<(Bitmap?) -> Unit>>()

    fun cached(key: String): Bitmap? = memory.get(key) ?: ThumbStore.cached(key)

    fun load(context: Context, entry: MediaEntry, key: String, allowGenerate: Boolean, onReady: (Bitmap?) -> Unit) {
        val hit = cached(key)
        if (hit != null) {
            onReady(hit)
            return
        }
        if (!allowGenerate || entry.isDirectory) {
            onReady(null)
            return
        }
        val existing = pending[key]
        if (existing != null) {
            synchronized(existing) { existing.add(onReady) }
            return
        }
        val list = ArrayList<(Bitmap?) -> Unit>()
        list.add(onReady)
        val prev = pending.putIfAbsent(key, list)
        if (prev != null) {
            synchronized(prev) { prev.add(onReady) }
            return
        }
        val app = context.applicationContext
        executor.execute {
            var bmp: Bitmap? = null
            try {
                bmp = loadFromDisk(key)
                if (bmp == null) {
                    bmp = generate(app, entry)
                    if (bmp != null) ThumbStore.save(key, bmp)
                }
            } catch (_: Exception) {
            }
            if (bmp != null) memory.put(key, bmp)
            val callbacks = pending.remove(key)
            mainHandler.post {
                callbacks?.let { cb ->
                    synchronized(cb) { cb.toList() }.forEach { it(bmp) }
                }
            }
        }
    }

    private fun loadFromDisk(key: String): Bitmap? {
        val f = ThumbStore.fileFor(key)
        if (!f.exists()) return null
        return try {
            val opts = android.graphics.BitmapFactory.Options().apply { inSampleSize = 1 }
            android.graphics.BitmapFactory.decodeFile(f.absolutePath, opts)
        } catch (_: Exception) {
            null
        }
    }

    private fun generate(context: Context, entry: MediaEntry): Bitmap? {
        val uri = entry.uri ?: return null
        val name = entry.name
        if (name.endsWith(".m3u8", true) || name.endsWith(".mpd", true)) return null
        val scheme = uri.scheme?.lowercase() ?: ""
        val retriever = MediaMetadataRetriever()
        try {
            when (scheme) {
                "content" -> {
                    if (Build.VERSION.SDK_INT >= 29) {
                        try {
                            val bmp = context.contentResolver.loadThumbnail(uri, Size(TARGET_W, TARGET_H), null)
                            if (bmp != null) return centerCrop(bmp)
                        } catch (_: Exception) {
                        }
                    }
                    retriever.setDataSource(context, uri)
                }
                "file" -> retriever.setDataSource(context, uri)
                "smb" -> {
                    val cfg = ServerStore.get(entry.sourceId) ?: return null
                    retriever.setDataSource(SmbMediaDataSource(SmbSessionManager.get(), cfg, uri))
                }
                "http", "https" -> {
                    val cfg = ServerStore.get(entry.sourceId)
                    val client = if (cfg != null && cfg.type == SourceType.WEBDAV) HttpClients.forServer(cfg) else HttpClients.forUrl(false)
                    val headers = if (cfg != null && cfg.type == SourceType.WEBDAV) HttpClients.authHeaders(cfg) else emptyMap()
                    retriever.setDataSource(HttpMediaDataSource(client, uri.toString(), headers))
                }
                else -> return null
            }
            val frame = if (Build.VERSION.SDK_INT >= 27) {
                retriever.getScaledFrameAtTime(-1, MediaMetadataRetriever.OPTION_CLOSEST_SYNC, TARGET_W, TARGET_H)
            } else {
                retriever.frameAtTime
            }
            return frame?.let { centerCrop(it) }
        } catch (_: Exception) {
            return null
        } finally {
            try {
                retriever.release()
            } catch (_: Exception) {
            }
        }
    }

    private fun centerCrop(src: Bitmap): Bitmap {
        val sw = src.width
        val sh = src.height
        if (sw <= 0 || sh <= 0) return src
        val targetAspect = TARGET_W.toFloat() / TARGET_H
        val srcAspect = sw.toFloat() / sh
        val cropW: Int
        val cropH: Int
        if (srcAspect > targetAspect) {
            cropH = sh
            cropW = (sh * targetAspect).toInt().coerceAtLeast(1)
        } else {
            cropW = sw
            cropH = (sw / targetAspect).toInt().coerceAtLeast(1)
        }
        val x = (sw - cropW) / 2
        val y = (sh - cropH) / 2
        val cropped = Bitmap.createBitmap(src, x, y, cropW, cropH)
        val scaled = Bitmap.createScaledBitmap(cropped, TARGET_W, TARGET_H, true)
        return scaled
    }

    fun clearMemory() {
        memory.evictAll()
    }
}

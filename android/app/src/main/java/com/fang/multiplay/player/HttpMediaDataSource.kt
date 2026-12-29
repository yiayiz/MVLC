package com.fang.multiplay.player

import android.annotation.SuppressLint
import android.media.MediaDataSource
import okhttp3.OkHttpClient
import okhttp3.Request

/** 给 MediaMetadataRetriever 用的 HTTP(S) Range 随机读取数据源（生成远程视频缩略图）。 */
@SuppressLint("NewApi")
class HttpMediaDataSource(
    private val client: OkHttpClient,
    private val url: String,
    private val headers: Map<String, String>
) : MediaDataSource() {

    private var size: Long = -1L
    private var supportsRange: Boolean = false

    init {
        probe()
    }

    private fun probe() {
        try {
            val head = Request.Builder().url(url).head().apply {
                headers.forEach { (k, v) -> header(k, v) }
            }.build()
            client.newCall(head).execute().use { resp ->
                if (resp.isSuccessful) {
                    val len = resp.header("Content-Length")?.toLongOrNull() ?: -1L
                    size = len
                    supportsRange = resp.header("Accept-Ranges")?.contains("bytes", ignoreCase = true) == true
                }
            }
            if (size <= 0 || !supportsRange) {
                val req = Request.Builder().url(url).header("Range", "bytes=0-0").apply {
                    headers.forEach { (k, v) -> header(k, v) }
                }.build()
                client.newCall(req).execute().use { resp ->
                    val cr = resp.header("Content-Range")
                    if (cr != null && cr.contains("/")) {
                        size = cr.substringAfterLast('/').toLongOrNull() ?: size
                    }
                    if (resp.code == 206) supportsRange = true
                }
            }
        } catch (_: Exception) {
        }
    }

    override fun getSize(): Long = size

    override fun readAt(position: Long, buffer: ByteArray, offset: Int, length: Int): Int {
        if (!supportsRange) return -1
        if (size > 0 && position >= size) return -1
        val end = if (size > 0) minOf(position + length - 1, size - 1) else position + length - 1
        return try {
            val req = Request.Builder().url(url).header("Range", "bytes=$position-$end").apply {
                headers.forEach { (k, v) -> header(k, v) }
            }.build()
            client.newCall(req).execute().use { resp ->
                if (resp.code != 206 && resp.code != 200) return -1
                val stream = resp.body?.byteStream() ?: return -1
                var total = 0
                while (total < length) {
                    val n = stream.read(buffer, offset + total, length - total)
                    if (n < 0) break
                    total += n
                }
                if (total == 0) -1 else total
            }
        } catch (_: Exception) {
            -1
        }
    }

    override fun close() {
    }
}

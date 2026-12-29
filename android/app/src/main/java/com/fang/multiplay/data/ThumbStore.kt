package com.fang.multiplay.data

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.util.LruCache
import java.io.File
import java.io.FileOutputStream
import java.security.MessageDigest

object ThumbStore {
    private lateinit var dir: File
    private val cache = object : LruCache<String, Bitmap>(24 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }

    fun init(context: Context) {
        dir = File(context.filesDir, "thumbs")
        if (!dir.exists()) dir.mkdirs()
    }

    fun key(uri: String): String {
        val md = MessageDigest.getInstance("SHA-1")
        val bytes = md.digest(uri.toByteArray(Charsets.UTF_8))
        return bytes.joinToString("") { "%02x".format(it) }
    }

    fun fileFor(uri: String): File = File(dir, key(uri) + ".jpg")

    fun has(uri: String): Boolean = fileFor(uri).exists()

    fun save(uri: String, bitmap: Bitmap) {
        try {
            val f = fileFor(uri)
            FileOutputStream(f).use { out ->
                bitmap.compress(Bitmap.CompressFormat.JPEG, 82, out)
            }
            cache.put(uri, bitmap)
        } catch (_: Exception) {
        }
    }

    fun cached(uri: String): Bitmap? = cache.get(uri)

    fun load(uri: String): Bitmap? {
        cache.get(uri)?.let { return it }
        val f = fileFor(uri)
        if (!f.exists()) return null
        return try {
            val bmp = BitmapFactory.decodeFile(f.absolutePath)
            if (bmp != null) cache.put(uri, bmp)
            bmp
        } catch (_: Exception) {
            null
        }
    }

    fun clear() {
        cache.evictAll()
        try {
            dir.listFiles()?.forEach { it.delete() }
        } catch (_: Exception) {
        }
    }

    fun count(): Int = try {
        dir.listFiles()?.size ?: 0
    } catch (_: Exception) {
        0
    }
}

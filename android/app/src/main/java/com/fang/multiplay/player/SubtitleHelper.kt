package com.fang.multiplay.player

import android.content.ContentUris
import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.MediaStore
import java.io.File

/** 外挂字幕处理：编码统一转 UTF-8（GBK/GB18030 自动识别）、本地视频自动找同目录同名字幕。 */
object SubtitleHelper {
    private val SUB_EXTS = listOf("srt", "ass", "ssa", "vtt")

    /** 读取外挂字幕并统一转成 UTF-8 临时文件，返回可播放的 Uri；失败时原样返回。 */
    fun normalizeExternalSubtitle(context: Context, uri: Uri): Uri {
        return try {
            val bytes = context.contentResolver.openInputStream(uri)?.use { it.readBytes() } ?: return uri
            val text = decodeText(bytes)
            val name = uri.lastPathSegment?.substringAfterLast('/') ?: "subtitle.srt"
            val base = name.substringBeforeLast('.', name)
            val ext = name.substringAfterLast('.', "srt").ifEmpty { "srt" }
            val dir = File(context.cacheDir, "subtitles").apply { mkdirs() }
            val out = File(dir, "$base.utf8.$ext")
            out.writeText(text, Charsets.UTF_8)
            Uri.fromFile(out)
        } catch (_: Exception) {
            uri
        }
    }

    /** 自动识别编码：BOM → UTF-8 校验 → GB18030 兜底。 */
    fun decodeText(bytes: ByteArray): String {
        if (bytes.size >= 3 && bytes[0] == 0xEF.toByte() && bytes[1] == 0xBB.toByte() && bytes[2] == 0xBF.toByte()) {
            return String(bytes, 3, bytes.size - 3, Charsets.UTF_8)
        }
        if (bytes.size >= 2 && bytes[0] == 0xFF.toByte() && bytes[1] == 0xFE.toByte()) {
            return String(bytes, 2, bytes.size - 2, Charsets.UTF_16LE)
        }
        if (bytes.size >= 2 && bytes[0] == 0xFE.toByte() && bytes[1] == 0xFF.toByte()) {
            return String(bytes, 2, bytes.size - 2, Charsets.UTF_16BE)
        }
        if (isValidUtf8(bytes)) return String(bytes, Charsets.UTF_8)
        return try {
            String(bytes, charset("GB18030"))
        } catch (_: Exception) {
            String(bytes, Charsets.ISO_8859_1)
        }
    }

    private fun isValidUtf8(bytes: ByteArray): Boolean {
        var i = 0
        while (i < bytes.size) {
            val b = bytes[i].toInt() and 0xFF
            if (b < 0x80) {
                i++
                continue
            }
            val n = when {
                b and 0xE0 == 0xC0 -> 2
                b and 0xF0 == 0xE0 -> 3
                b and 0xF8 == 0xF0 -> 4
                else -> return false
            }
            if (i + n > bytes.size) return false
            for (j in 1 until n) {
                val c = bytes[i + j].toInt() and 0xFF
                if (c and 0xC0 != 0x80) return false
            }
            i += n
        }
        return true
    }

    /** 本地 MediaStore 视频：查找同目录同名的 .srt/.ass/.ssa/.vtt 字幕。 */
    fun findSameNameSubtitle(context: Context, videoUri: Uri, title: String): Uri? {
        if (videoUri.scheme != "content" || !videoUri.toString().startsWith("content://media")) return null
        val base = title.substringBeforeLast('.', title)
        if (base.isEmpty()) return null
        val candidates = SUB_EXTS.map { "$base.$it" }
        return try {
            val videoId = ContentUris.parseId(videoUri)
            var relPath = ""
            var dirPath = ""
            context.contentResolver.query(
                MediaStore.Video.Media.EXTERNAL_CONTENT_URI,
                arrayOf(MediaStore.Video.Media.DATA),
                "${MediaStore.Video.Media._ID} = ?",
                arrayOf(videoId.toString()),
                null
            )?.use { c ->
                if (c.moveToFirst()) {
                    val data = c.getString(0) ?: ""
                    if (data.isNotEmpty()) dirPath = data.substringBeforeLast('/', "")
                }
            }
            if (Build.VERSION.SDK_INT >= 29) {
                context.contentResolver.query(
                    MediaStore.Video.Media.EXTERNAL_CONTENT_URI,
                    arrayOf(MediaStore.Video.Media.RELATIVE_PATH),
                    "${MediaStore.Video.Media._ID} = ?",
                    arrayOf(videoId.toString()),
                    null
                )?.use { c ->
                    if (c.moveToFirst()) relPath = c.getString(0) ?: ""
                }
            }
            val filesUri = MediaStore.Files.getContentUri("external")
            val placeholders = candidates.joinToString(",") { "?" }
            val args = ArrayList<String>()
            args.addAll(candidates)
            val selection: String
            if (Build.VERSION.SDK_INT >= 29 && relPath.isNotEmpty()) {
                selection = "${MediaStore.Files.FileColumns.DISPLAY_NAME} IN ($placeholders) AND ${MediaStore.Files.FileColumns.RELATIVE_PATH} = ?"
                args.add(relPath)
            } else if (dirPath.isNotEmpty()) {
                selection = "${MediaStore.Files.FileColumns.DISPLAY_NAME} IN ($placeholders) AND ${MediaStore.Files.FileColumns.DATA} LIKE ?"
                args.add("$dirPath/%")
            } else {
                return null
            }
            context.contentResolver.query(
                filesUri,
                arrayOf(MediaStore.Files.FileColumns._ID),
                selection,
                args.toTypedArray(),
                null
            )?.use { c ->
                if (c.moveToFirst()) {
                    val id = c.getLong(0)
                    return ContentUris.withAppendedId(filesUri, id)
                }
            }
            null
        } catch (_: Exception) {
            null
        }
    }
}

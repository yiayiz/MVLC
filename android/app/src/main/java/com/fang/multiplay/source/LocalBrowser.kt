package com.fang.multiplay.source

import android.content.ContentUris
import android.content.Context
import android.os.Build
import android.provider.MediaStore
import com.fang.multiplay.data.MediaEntry

object LocalBrowser {

    fun queryVideos(context: Context): List<MediaEntry> {
        val result = ArrayList<MediaEntry>()
        val collection = MediaStore.Video.Media.EXTERNAL_CONTENT_URI
        val projection = arrayOf(
            MediaStore.Video.Media._ID,
            MediaStore.Video.Media.DISPLAY_NAME,
            MediaStore.Video.Media.SIZE,
            MediaStore.Video.Media.DATE_MODIFIED,
            MediaStore.Video.Media.BUCKET_DISPLAY_NAME,
            MediaStore.Video.Media.DURATION,
            MediaStore.Video.Media.DATA
        )
        try {
            context.contentResolver.query(
                collection,
                projection,
                null,
                null,
                "${MediaStore.Video.Media.DATE_MODIFIED} DESC"
            )?.use { c ->
                val idCol = c.getColumnIndexOrThrow(MediaStore.Video.Media._ID)
                val nameCol = c.getColumnIndexOrThrow(MediaStore.Video.Media.DISPLAY_NAME)
                val sizeCol = c.getColumnIndexOrThrow(MediaStore.Video.Media.SIZE)
                val dateCol = c.getColumnIndexOrThrow(MediaStore.Video.Media.DATE_MODIFIED)
                val bucketCol = c.getColumnIndexOrThrow(MediaStore.Video.Media.BUCKET_DISPLAY_NAME)
                val durCol = c.getColumnIndex(MediaStore.Video.Media.DURATION)
                val dataCol = c.getColumnIndex(MediaStore.Video.Media.DATA)
                val relCol = if (Build.VERSION.SDK_INT >= 29) c.getColumnIndex(MediaStore.Video.Media.RELATIVE_PATH) else -1
                while (c.moveToNext()) {
                    val id = c.getLong(idCol)
                    val name = c.getString(nameCol) ?: continue
                    val size = c.getLong(sizeCol)
                    val date = c.getLong(dateCol) * 1000L
                    val bucket = c.getString(bucketCol) ?: ""
                    val duration = if (durCol >= 0) c.getLong(durCol) else 0L
                    val data = if (dataCol >= 0) c.getString(dataCol) ?: "" else ""
                    val dirPath = if (data.isNotEmpty()) data.substringBeforeLast('/', "") else ""
                    val relPath = if (relCol >= 0) c.getString(relCol) ?: "" else ""
                    result.add(
                        MediaEntry(
                            name = name,
                            path = bucket,
                            isDirectory = false,
                            size = size,
                            lastModified = date,
                            sourceId = "local",
                            uri = ContentUris.withAppendedId(collection, id),
                            isVideo = true,
                            durationMs = duration,
                            relativePath = relPath,
                            dirPath = dirPath
                        )
                    )
                }
            }
        } catch (_: Exception) {
        }
        return result
    }
}

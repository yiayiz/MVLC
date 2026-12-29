package com.fang.multiplay.source

import android.content.ContentUris
import android.content.Context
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
            MediaStore.Video.Media.BUCKET_DISPLAY_NAME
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
                while (c.moveToNext()) {
                    val id = c.getLong(idCol)
                    val name = c.getString(nameCol) ?: continue
                    val size = c.getLong(sizeCol)
                    val date = c.getLong(dateCol) * 1000L
                    val bucket = c.getString(bucketCol) ?: ""
                    result.add(
                        MediaEntry(
                            name = name,
                            path = bucket,
                            isDirectory = false,
                            size = size,
                            lastModified = date,
                            sourceId = "local",
                            uri = ContentUris.withAppendedId(collection, id),
                            isVideo = true
                        )
                    )
                }
            }
        } catch (_: Exception) {
        }
        return result
    }
}

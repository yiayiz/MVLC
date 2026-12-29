package com.fang.multiplay.source

import android.net.Uri
import com.fang.multiplay.data.PlayItem

object M3uParser {

    fun parse(content: String, baseUri: Uri? = null): List<PlayItem> {
        val items = ArrayList<PlayItem>()
        var pendingTitle: String? = null
        for (raw in content.lineSequence()) {
            val line = raw.trim()
            if (line.isEmpty()) continue
            if (line.startsWith("#EXTINF", ignoreCase = true)) {
                val afterComma = line.substringAfterLast(',', "")
                pendingTitle = afterComma.trim().ifEmpty { null }
                continue
            }
            if (line.startsWith("#")) continue
            val uri = resolve(line, baseUri) ?: continue
            val title = pendingTitle ?: uri.lastPathSegment ?: line
            items.add(
                PlayItem(
                    title = title,
                    uri = uri,
                    isHls = VideoFiles.isHls(uri.toString()),
                    isDash = VideoFiles.isDash(uri.toString())
                )
            )
            pendingTitle = null
        }
        return items
    }

    private fun resolve(line: String, baseUri: Uri?): Uri? {
        return try {
            val u = Uri.parse(line)
            if (u.scheme.isNullOrEmpty()) {
                if (baseUri != null) baseUri.buildUpon().appendEncodedPath(line).build() else null
            } else {
                u
            }
        } catch (_: Exception) {
            null
        }
    }
}

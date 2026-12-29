package com.fang.multiplay.data

import android.net.Uri

enum class SourceType { LOCAL, WEBDAV, SMB }

data class ServerConfig(
    val id: String,
    val type: SourceType,
    val name: String,
    val host: String,
    val port: Int,
    val username: String = "",
    val password: String = "",
    val share: String = "",
    val basePath: String = "",
    val useHttps: Boolean = false,
    val trustAllCerts: Boolean = false,
    val domain: String = ""
) {
    val scheme: String get() = if (useHttps) "https" else "http"

    val rootUrl: String
        get() {
            val defaultPort = (useHttps && port == 443) || (!useHttps && port == 80)
            val portPart = if (port > 0 && !defaultPort) ":$port" else ""
            val bp = basePath.trim().trim('/')
            return "$scheme://$host$portPart" + if (bp.isEmpty()) "" else "/$bp"
        }
}

data class MediaEntry(
    val name: String,
    val path: String,
    val isDirectory: Boolean,
    val size: Long = -1L,
    val lastModified: Long = 0L,
    val sourceId: String = "local",
    val uri: Uri? = null,
    val isVideo: Boolean = false,
    val durationMs: Long = 0L,
    val relativePath: String = "",
    val dirPath: String = "",
    val progressMs: Long = 0L
)

data class PlayItem(
    val title: String,
    val uri: Uri,
    val sourceId: String = "",
    val isHls: Boolean = false,
    val isDash: Boolean = false,
    val trustAllCerts: Boolean = false
) {
    fun toJson(): org.json.JSONObject {
        val o = org.json.JSONObject()
        o.put("title", title)
        o.put("uri", uri.toString())
        o.put("sourceId", sourceId)
        o.put("isHls", isHls)
        o.put("isDash", isDash)
        o.put("trustAllCerts", trustAllCerts)
        return o
    }

    companion object {
        fun fromJson(o: org.json.JSONObject): PlayItem = PlayItem(
            title = o.optString("title"),
            uri = Uri.parse(o.optString("uri")),
            sourceId = o.optString("sourceId"),
            isHls = o.optBoolean("isHls"),
            isDash = o.optBoolean("isDash"),
            trustAllCerts = o.optBoolean("trustAllCerts")
        )

        fun listToJson(items: List<PlayItem>): String {
            val arr = org.json.JSONArray()
            items.forEach { arr.put(it.toJson()) }
            return arr.toString()
        }

        fun listFromJson(json: String?): List<PlayItem> {
            if (json.isNullOrEmpty()) return emptyList()
            return try {
                val arr = org.json.JSONArray(json)
                (0 until arr.length()).map { fromJson(arr.getJSONObject(it)) }
            } catch (e: Exception) {
                emptyList()
            }
        }
    }
}

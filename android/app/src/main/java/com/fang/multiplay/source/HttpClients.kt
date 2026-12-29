package com.fang.multiplay.source

import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.data.SourceType
import okhttp3.Credentials
import okhttp3.OkHttpClient
import java.util.concurrent.ConcurrentHashMap

object HttpClients {
    private val cache = ConcurrentHashMap<String, OkHttpClient>()

    fun forServer(config: ServerConfig): OkHttpClient =
        cache.getOrPut("srv:${config.id}:${config.trustAllCerts}") { WebDavClient.buildClient(config) }

    fun forUrl(trustAll: Boolean): OkHttpClient =
        cache.getOrPut("url:$trustAll") {
            WebDavClient.buildClient(
                ServerConfig(
                    id = "url",
                    type = SourceType.WEBDAV,
                    name = "url",
                    host = "",
                    port = 0,
                    trustAllCerts = trustAll
                )
            )
        }

    fun authHeaders(config: ServerConfig): Map<String, String> =
        if (config.username.isNotEmpty()) {
            mapOf("Authorization" to Credentials.basic(config.username, config.password, Charsets.UTF_8))
        } else {
            emptyMap()
        }
}

package com.fang.multiplay.data

import org.json.JSONArray
import org.json.JSONObject

/** 配置备份 / 恢复：服务器（含密码）、收藏夹与分组、网络地址，JSON 文本。 */
object BackupManager {
    const val VERSION = 1

    data class ImportResult(val servers: Int, val favorites: Int, val urls: Int)

    fun exportJson(): String {
        val root = JSONObject()
        root.put("app", "MVLC")
        root.put("version", VERSION)
        root.put("exportedAt", System.currentTimeMillis())
        val servers = JSONArray()
        for (s in ServerStore.all()) {
            servers.put(JSONObject().apply {
                put("id", s.id)
                put("type", s.type.name)
                put("name", s.name)
                put("host", s.host)
                put("port", s.port)
                put("username", s.username)
                put("password", s.password)
                put("share", s.share)
                put("basePath", s.basePath)
                put("useHttps", s.useHttps)
                put("trustAllCerts", s.trustAllCerts)
                put("domain", s.domain)
            })
        }
        root.put("servers", servers)
        val favs = JSONArray()
        for (item in FavoriteStore.all()) {
            val o = item.toJson()
            o.put("group", FavoriteStore.groupOf(item.uri.toString()))
            favs.put(o)
        }
        root.put("favorites", favs)
        root.put("favoriteGroups", JSONArray(FavoriteStore.groups()))
        val urls = JSONArray()
        for (u in UrlStore.all()) urls.put(u.toJson())
        root.put("urls", urls)
        return root.toString(2)
    }

    fun importJson(text: String): ImportResult {
        val root = JSONObject(text)
        var servers = 0
        var favs = 0
        var urls = 0
        root.optJSONArray("favoriteGroups")?.let { arr ->
            for (i in 0 until arr.length()) {
                val g = arr.optString(i).trim()
                if (g.isNotEmpty()) FavoriteStore.addGroup(g)
            }
        }
        root.optJSONArray("servers")?.let { arr ->
            for (i in 0 until arr.length()) {
                val o = arr.optJSONObject(i) ?: continue
                val host = o.optString("host").trim()
                if (host.isEmpty()) continue
                val cfg = ServerConfig(
                    id = o.optString("id").ifEmpty { ServerStore.newId() },
                    type = try {
                        SourceType.valueOf(o.optString("type", "WEBDAV"))
                    } catch (_: Exception) {
                        SourceType.WEBDAV
                    },
                    name = o.optString("name").ifEmpty { host },
                    host = host,
                    port = o.optInt("port", 0),
                    username = o.optString("username"),
                    password = o.optString("password"),
                    share = o.optString("share"),
                    basePath = o.optString("basePath"),
                    useHttps = o.optBoolean("useHttps"),
                    trustAllCerts = o.optBoolean("trustAllCerts"),
                    domain = o.optString("domain")
                )
                ServerStore.save(cfg)
                servers++
            }
        }
        root.optJSONArray("favorites")?.let { arr ->
            for (i in 0 until arr.length()) {
                val o = arr.optJSONObject(i) ?: continue
                val item = PlayItem.fromJson(o)
                if (item.uri.toString().isEmpty()) continue
                val g = o.optString("group", FavoriteStore.DEFAULT_GROUP).ifEmpty { FavoriteStore.DEFAULT_GROUP }
                if (g != FavoriteStore.DEFAULT_GROUP) FavoriteStore.addGroup(g)
                FavoriteStore.add(item, g)
                favs++
            }
        }
        root.optJSONArray("urls")?.let { arr ->
            for (i in 0 until arr.length()) {
                val o = arr.optJSONObject(i) ?: continue
                val item = PlayItem.fromJson(o)
                if (item.uri.toString().isEmpty()) continue
                UrlStore.add(item)
                urls++
            }
        }
        return ImportResult(servers, favs, urls)
    }
}

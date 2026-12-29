package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

object ServerStore {
    private const val PREFS = "multiplay_servers"
    private const val KEY_SERVERS = "servers"
    private const val KEY_RECENT = "recent"

    private lateinit var prefs: SharedPreferences
    private val servers = ArrayList<ServerConfig>()
    private val recent = ArrayList<PlayItem>()

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        servers.clear()
        servers.addAll(loadServers())
        recent.clear()
        recent.addAll(PlayItem.listFromJson(prefs.getString(KEY_RECENT, null)))
    }

    fun all(): List<ServerConfig> = ArrayList(servers)

    fun get(id: String?): ServerConfig? = servers.firstOrNull { it.id == id }

    fun save(config: ServerConfig) {
        val idx = servers.indexOfFirst { it.id == config.id }
        if (idx >= 0) servers[idx] = config else servers.add(config)
        persistServers()
    }

    fun delete(id: String) {
        servers.removeAll { it.id == id }
        persistServers()
    }

    fun newId(): String = UUID.randomUUID().toString()

    private fun persistServers() {
        val arr = JSONArray()
        servers.forEach { arr.put(toJson(it)) }
        prefs.edit().putString(KEY_SERVERS, arr.toString()).apply()
    }

    private fun loadServers(): List<ServerConfig> {
        val raw = prefs.getString(KEY_SERVERS, null) ?: return emptyList()
        return try {
            val arr = JSONArray(raw)
            (0 until arr.length()).map { fromJson(arr.getJSONObject(it)) }
        } catch (e: Exception) {
            emptyList()
        }
    }

    private fun toJson(c: ServerConfig): JSONObject = JSONObject().apply {
        put("id", c.id)
        put("type", c.type.name)
        put("name", c.name)
        put("host", c.host)
        put("port", c.port)
        put("username", c.username)
        put("password", CryptoBox.encrypt(c.password))
        put("share", c.share)
        put("basePath", c.basePath)
        put("useHttps", c.useHttps)
        put("trustAllCerts", c.trustAllCerts)
        put("domain", c.domain)
    }

    private fun fromJson(o: JSONObject): ServerConfig = ServerConfig(
        id = o.optString("id"),
        type = try {
            SourceType.valueOf(o.optString("type", "WEBDAV"))
        } catch (e: Exception) {
            SourceType.WEBDAV
        },
        name = o.optString("name"),
        host = o.optString("host"),
        port = o.optInt("port", 0),
        username = o.optString("username"),
        password = CryptoBox.decrypt(o.optString("password")),
        share = o.optString("share"),
        basePath = o.optString("basePath"),
        useHttps = o.optBoolean("useHttps"),
        trustAllCerts = o.optBoolean("trustAllCerts"),
        domain = o.optString("domain")
    )

    fun recent(): List<PlayItem> = ArrayList(recent)

    fun addRecent(item: PlayItem) {
        recent.removeAll { it.uri == item.uri }
        recent.add(0, item)
        while (recent.size > 40) recent.removeAt(recent.size - 1)
        val arr = JSONArray()
        recent.forEach { arr.put(it.toJson()) }
        prefs.edit().putString(KEY_RECENT, arr.toString()).apply()
    }

    fun clearRecent() {
        recent.clear()
        prefs.edit().remove(KEY_RECENT).apply()
    }

    fun removeRecent(uri: String) {
        recent.removeAll { it.uri.toString() == uri }
        val arr = JSONArray()
        recent.forEach { arr.put(it.toJson()) }
        prefs.edit().putString(KEY_RECENT, arr.toString()).apply()
    }
}

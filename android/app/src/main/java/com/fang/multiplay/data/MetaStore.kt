package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences
import org.json.JSONObject

/** 每个视频的附加信息：时长、上次播放位置、播放次数（用于列表/缩略图墙显示与统计）。 */
object MetaStore {
    private const val PREFS = "multiplay_meta"
    private const val KEY = "meta"

    data class Meta(var durationMs: Long = 0, var positionMs: Long = 0, var plays: Int = 0)

    private lateinit var prefs: SharedPreferences
    private val map = HashMap<String, Meta>()

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        map.clear()
        val raw = prefs.getString(KEY, null)
        if (!raw.isNullOrEmpty()) {
            try {
                val o = JSONObject(raw)
                for (k in o.keys()) {
                    val m = o.optJSONObject(k) ?: continue
                    map[k] = Meta(m.optLong("d"), m.optLong("p"), m.optInt("n"))
                }
            } catch (_: Exception) {
            }
        }
    }

    fun get(uri: String): Meta = map[uri] ?: Meta()

    fun duration(uri: String): Long = get(uri).durationMs

    fun position(uri: String): Long = get(uri).positionMs

    fun plays(uri: String): Int = get(uri).plays

    fun setDuration(uri: String, ms: Long) {
        if (ms <= 0) return
        val m = ensure(uri)
        if (m.durationMs != ms) {
            m.durationMs = ms
            persist()
        }
    }

    fun setPosition(uri: String, ms: Long) {
        val m = ensure(uri)
        if (m.positionMs != ms) {
            m.positionMs = ms
            persist()
        }
    }

    fun addPlay(uri: String) {
        val m = ensure(uri)
        m.plays += 1
        persist()
    }

    fun clear() {
        map.clear()
        if (::prefs.isInitialized) prefs.edit().remove(KEY).apply()
    }

    private fun ensure(uri: String): Meta = map.getOrPut(uri) { Meta() }

    private fun persist() {
        if (!::prefs.isInitialized) return
        val o = JSONObject()
        for ((k, m) in map) {
            o.put(k, JSONObject().put("d", m.durationMs).put("p", m.positionMs).put("n", m.plays))
        }
        prefs.edit().putString(KEY, o.toString()).apply()
    }
}

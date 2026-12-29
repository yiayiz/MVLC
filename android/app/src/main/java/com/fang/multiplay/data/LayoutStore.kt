package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences
import com.fang.multiplay.ui.LayoutCodec
import com.fang.multiplay.ui.LayoutNode
import org.json.JSONArray
import org.json.JSONObject
import java.util.UUID

data class SavedLayout(
    val id: String,
    val name: String,
    val paneCount: Int,
    val treeJson: String,
    val createdAt: Long
)

object LayoutStore {
    private const val PREFS = "multiplay_layouts"
    private const val KEY_SAVED = "saved"
    private const val KEY_LAST_CUSTOM = "last_custom"

    private lateinit var prefs: SharedPreferences
    private val saved = ArrayList<SavedLayout>()
    private var lastCustom: SavedLayout? = null

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        saved.clear()
        val raw = prefs.getString(KEY_SAVED, null)
        if (!raw.isNullOrEmpty()) {
            try {
                val arr = JSONArray(raw)
                for (i in 0 until arr.length()) {
                    saved.add(fromJson(arr.getJSONObject(i)))
                }
            } catch (_: Exception) {
            }
        }
        val lc = prefs.getString(KEY_LAST_CUSTOM, null)
        lastCustom = if (lc.isNullOrEmpty()) null else try {
            fromJson(JSONObject(lc))
        } catch (_: Exception) {
            null
        }
    }

    fun all(): List<SavedLayout> = ArrayList(saved)

    fun get(id: String): SavedLayout? = saved.firstOrNull { it.id == id }

    fun save(name: String, tree: LayoutNode): SavedLayout {
        val layout = SavedLayout(
            id = UUID.randomUUID().toString(),
            name = name,
            paneCount = tree.leaves().size,
            treeJson = LayoutCodec.encode(tree),
            createdAt = System.currentTimeMillis()
        )
        saved.add(0, layout)
        persistSaved()
        return layout
    }

    fun delete(id: String) {
        saved.removeAll { it.id == id }
        persistSaved()
    }

    fun lastCustom(): SavedLayout? = lastCustom

    fun saveLastCustom(tree: LayoutNode) {
        val layout = SavedLayout(
            id = "last_custom",
            name = "上次自定义布局",
            paneCount = tree.leaves().size,
            treeJson = LayoutCodec.encode(tree),
            createdAt = System.currentTimeMillis()
        )
        lastCustom = layout
        prefs.edit().putString(KEY_LAST_CUSTOM, toJson(layout).toString()).apply()
    }

    fun clearLastCustom() {
        lastCustom = null
        prefs.edit().remove(KEY_LAST_CUSTOM).apply()
    }

    private fun persistSaved() {
        val arr = JSONArray()
        saved.forEach { arr.put(toJson(it)) }
        prefs.edit().putString(KEY_SAVED, arr.toString()).apply()
    }

    private fun toJson(l: SavedLayout): JSONObject = JSONObject().apply {
        put("id", l.id)
        put("name", l.name)
        put("paneCount", l.paneCount)
        put("treeJson", l.treeJson)
        put("createdAt", l.createdAt)
    }

    private fun fromJson(o: JSONObject): SavedLayout = SavedLayout(
        id = o.optString("id"),
        name = o.optString("name"),
        paneCount = o.optInt("paneCount"),
        treeJson = o.optString("treeJson"),
        createdAt = o.optLong("createdAt")
    )
}

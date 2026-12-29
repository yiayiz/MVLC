package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences
import org.json.JSONArray
import org.json.JSONObject

/** 收藏夹：支持分组（默认分组 + 自定义分组），收藏项记住来源服务器。 */
object FavoriteStore {
    private const val PREFS = "multiplay_favorites"
    private const val KEY = "favorites"
    private const val KEY_GROUPS = "groups"
    const val DEFAULT_GROUP = "默认"

    private lateinit var prefs: SharedPreferences
    private val items = ArrayList<PlayItem>()
    private val itemGroup = HashMap<String, String>()
    private val groups = ArrayList<String>()

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        items.clear()
        itemGroup.clear()
        groups.clear()
        val savedGroups = prefs.getString(KEY_GROUPS, null)
        if (!savedGroups.isNullOrEmpty()) {
            try {
                val arr = JSONArray(savedGroups)
                for (i in 0 until arr.length()) {
                    val g = arr.optString(i).trim()
                    if (g.isNotEmpty() && g !in groups) groups.add(g)
                }
            } catch (_: Exception) {
            }
        }
        if (groups.isEmpty()) groups.add(DEFAULT_GROUP)
        loadItems()
    }

    private fun loadItems() {
        val raw = prefs.getString(KEY, null) ?: return
        try {
            if (raw.trimStart().startsWith("{")) {
                val o = JSONObject(raw)
                val arr = o.optJSONArray("items") ?: JSONArray()
                for (i in 0 until arr.length()) {
                    val jo = arr.getJSONObject(i)
                    val item = PlayItem.fromJson(jo)
                    val g = jo.optString("group", DEFAULT_GROUP).ifEmpty { DEFAULT_GROUP }
                    items.add(item)
                    itemGroup[item.uri.toString()] = if (g in groups) g else DEFAULT_GROUP
                }
            } else {
                val arr = JSONArray(raw)
                for (i in 0 until arr.length()) {
                    val item = PlayItem.fromJson(arr.getJSONObject(i))
                    items.add(item)
                    itemGroup[item.uri.toString()] = DEFAULT_GROUP
                }
            }
        } catch (_: Exception) {
        }
    }

    fun all(): List<PlayItem> = ArrayList(items)

    /** group 为 null 或空表示全部。 */
    fun all(group: String?): List<PlayItem> {
        if (group.isNullOrEmpty()) return ArrayList(items)
        return items.filter { groupOf(it.uri.toString()) == group }
    }

    fun groups(): List<String> = ArrayList(groups)

    fun groupOf(uri: String): String = itemGroup[uri] ?: DEFAULT_GROUP

    fun count(group: String): Int = items.count { groupOf(it.uri.toString()) == group }

    fun isFavorite(uri: String): Boolean = items.any { it.uri.toString() == uri }

    fun add(item: PlayItem, group: String = DEFAULT_GROUP) {
        val key = item.uri.toString()
        items.removeAll { it.uri.toString() == key }
        items.add(0, item)
        val g = if (group in groups) group else DEFAULT_GROUP
        itemGroup[key] = g
        persist()
    }

    fun remove(uri: String) {
        items.removeAll { it.uri.toString() == uri }
        itemGroup.remove(uri)
        persist()
    }

    fun toggle(item: PlayItem): Boolean {
        val key = item.uri.toString()
        return if (isFavorite(key)) {
            remove(key)
            false
        } else {
            add(item)
            true
        }
    }

    fun moveToGroup(uri: String, group: String): Boolean {
        if (group !in groups) return false
        if (!isFavorite(uri)) return false
        itemGroup[uri] = group
        persist()
        return true
    }

    fun addGroup(name: String): Boolean {
        val n = name.trim()
        if (n.isEmpty() || n in groups) return false
        groups.add(n)
        persist()
        return true
    }

    fun renameGroup(oldName: String, newName: String): Boolean {
        val n = newName.trim()
        if (oldName == DEFAULT_GROUP || n.isEmpty() || n in groups || oldName !in groups) return false
        val idx = groups.indexOf(oldName)
        groups[idx] = n
        for ((k, v) in itemGroup) {
            if (v == oldName) itemGroup[k] = n
        }
        persist()
        return true
    }

    fun deleteGroup(name: String): Boolean {
        if (name == DEFAULT_GROUP || name !in groups) return false
        groups.remove(name)
        for ((k, v) in itemGroup) {
            if (v == name) itemGroup[k] = DEFAULT_GROUP
        }
        persist()
        return true
    }

    private fun persist() {
        if (!::prefs.isInitialized) return
        val arr = JSONArray()
        for (item in items) {
            val o = item.toJson()
            o.put("group", groupOf(item.uri.toString()))
            arr.put(o)
        }
        val root = JSONObject().apply {
            put("items", arr)
            put("groups", JSONArray(groups))
        }
        prefs.edit().putString(KEY, root.toString()).putString(KEY_GROUPS, JSONArray(groups).toString()).apply()
    }
}

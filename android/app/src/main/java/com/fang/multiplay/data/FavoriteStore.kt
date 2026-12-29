package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences

object FavoriteStore {
    private const val PREFS = "multiplay_favorites"
    private const val KEY = "favorites"

    private lateinit var prefs: SharedPreferences
    private val items = ArrayList<PlayItem>()

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        items.clear()
        items.addAll(PlayItem.listFromJson(prefs.getString(KEY, null)))
    }

    fun all(): List<PlayItem> = ArrayList(items)

    fun isFavorite(uri: String): Boolean = items.any { it.uri.toString() == uri }

    fun add(item: PlayItem) {
        items.removeAll { it.uri == item.uri }
        items.add(0, item)
        persist()
    }

    fun remove(uri: String) {
        items.removeAll { it.uri.toString() == uri }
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

    private fun persist() {
        prefs.edit().putString(KEY, PlayItem.listToJson(items)).apply()
    }
}

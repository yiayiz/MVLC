package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences

object UrlStore {
    private const val PREFS = "multiplay_urls"
    private const val KEY = "urls"

    private lateinit var prefs: SharedPreferences
    private val items = ArrayList<PlayItem>()

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        items.clear()
        items.addAll(PlayItem.listFromJson(prefs.getString(KEY, null)))
    }

    fun all(): List<PlayItem> = ArrayList(items)

    fun add(item: PlayItem) {
        items.removeAll { it.uri == item.uri }
        items.add(0, item)
        persist()
    }

    fun addAll(list: List<PlayItem>) {
        list.forEach { item ->
            items.removeAll { it.uri == item.uri }
            items.add(0, item)
        }
        persist()
    }

    fun remove(uri: String) {
        items.removeAll { it.uri.toString() == uri }
        persist()
    }

    private fun persist() {
        prefs.edit().putString(KEY, PlayItem.listToJson(items)).apply()
    }
}

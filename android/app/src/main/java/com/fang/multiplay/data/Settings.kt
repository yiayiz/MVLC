package com.fang.multiplay.data

import android.content.Context
import android.content.SharedPreferences

object Settings {
    private const val PREFS = "multiplay_settings"
    private const val KEY_SPEED = "default_speed"
    private const val KEY_AUDIO_MODE = "audio_mode"
    private const val KEY_AUTO_LAYOUT = "auto_layout"
    private const val KEY_ASPECT = "aspect_mode"
    private const val KEY_REMEMBER = "remember_position"
    private const val KEY_KEEP_SCREEN_ON = "keep_screen_on"
    private const val KEY_ORIENTATION = "orientation"
    private const val KEY_AUTO_LOAD_LAYOUT = "auto_load_layout"
    private const val KEY_AUTO_THUMB = "auto_thumbnail"
    private const val KEY_LAST_LAYOUT = "last_layout"
    private const val KEY_LOOP_ONE = "loop_one"
    private const val KEY_VIEW_MODE = "view_mode"
    private const val KEY_SORT_MODE = "sort_mode"
    private const val KEY_THEME_MODE = "theme_mode"
    private const val KEY_SUBTITLE_SIZE = "subtitle_size"
    private const val KEY_AUTO_NEXT = "auto_next"
    private const val KEY_BACKGROUND_PLAY = "background_play"
    private const val KEY_PIP = "pip_enabled"
    private const val KEY_AUTO_SUBTITLE = "auto_subtitle"
    private const val KEY_APP_LOCK = "app_lock_enabled"
    private const val KEY_LOCK_TIMEOUT = "app_lock_timeout"

    const val AUDIO_ALL = 0
    const val AUDIO_ACTIVE_ONLY = 1
    const val AUDIO_MUTE_ALL = 2

    const val ASPECT_FIT = 0
    const val ASPECT_FILL = 1
    const val ASPECT_STRETCH = 2

    const val ORIENT_AUTO = 0
    const val ORIENT_PORTRAIT = 1
    const val ORIENT_LANDSCAPE = 2

    const val VIEW_GRID = "grid"
    const val VIEW_LIST = "list"

    const val SORT_NAME_ASC = "name_asc"
    const val SORT_NAME_DESC = "name_desc"
    const val SORT_DATE_DESC = "date_desc"
    const val SORT_DATE_ASC = "date_asc"
    const val SORT_SIZE_DESC = "size_desc"
    const val SORT_SIZE_ASC = "size_asc"

    const val THEME_SYSTEM = 0
    const val THEME_DARK = 1
    const val THEME_LIGHT = 2

    const val SUBTITLE_SMALL = 0
    const val SUBTITLE_MEDIUM = 1
    const val SUBTITLE_LARGE = 2
    const val SUBTITLE_XLARGE = 3

    private lateinit var prefs: SharedPreferences

    fun init(context: Context) {
        prefs = context.applicationContext.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
    }

    var defaultSpeed: Float
        get() = prefs.getFloat(KEY_SPEED, 1.0f)
        set(v) = prefs.edit().putFloat(KEY_SPEED, v).apply()

    var audioMode: Int
        get() = prefs.getInt(KEY_AUDIO_MODE, AUDIO_ACTIVE_ONLY)
        set(v) = prefs.edit().putInt(KEY_AUDIO_MODE, v).apply()

    var autoLayout: Boolean
        get() = prefs.getBoolean(KEY_AUTO_LAYOUT, true)
        set(v) = prefs.edit().putBoolean(KEY_AUTO_LAYOUT, v).apply()

    var aspectMode: Int
        get() = prefs.getInt(KEY_ASPECT, ASPECT_FIT)
        set(v) = prefs.edit().putInt(KEY_ASPECT, v).apply()

    var rememberPosition: Boolean
        get() = prefs.getBoolean(KEY_REMEMBER, true)
        set(v) = prefs.edit().putBoolean(KEY_REMEMBER, v).apply()

    var keepScreenOn: Boolean
        get() = prefs.getBoolean(KEY_KEEP_SCREEN_ON, true)
        set(v) = prefs.edit().putBoolean(KEY_KEEP_SCREEN_ON, v).apply()

    var orientation: Int
        get() = prefs.getInt(KEY_ORIENTATION, ORIENT_AUTO)
        set(v) = prefs.edit().putInt(KEY_ORIENTATION, v).apply()

    var autoLoadLayout: Boolean
        get() = prefs.getBoolean(KEY_AUTO_LOAD_LAYOUT, true)
        set(v) = prefs.edit().putBoolean(KEY_AUTO_LOAD_LAYOUT, v).apply()

    var autoThumbnail: Boolean
        get() = prefs.getBoolean(KEY_AUTO_THUMB, true)
        set(v) = prefs.edit().putBoolean(KEY_AUTO_THUMB, v).apply()

    var lastLayout: String
        get() = prefs.getString(KEY_LAST_LAYOUT, "auto") ?: "auto"
        set(v) = prefs.edit().putString(KEY_LAST_LAYOUT, v).apply()

    var loopOne: Boolean
        get() = prefs.getBoolean(KEY_LOOP_ONE, false)
        set(v) = prefs.edit().putBoolean(KEY_LOOP_ONE, v).apply()

    var viewMode: String
        get() = prefs.getString(KEY_VIEW_MODE, VIEW_GRID) ?: VIEW_GRID
        set(v) = prefs.edit().putString(KEY_VIEW_MODE, v).apply()

    var sortMode: String
        get() = prefs.getString(KEY_SORT_MODE, SORT_NAME_ASC) ?: SORT_NAME_ASC
        set(v) = prefs.edit().putString(KEY_SORT_MODE, v).apply()

    var themeMode: Int
        get() = prefs.getInt(KEY_THEME_MODE, THEME_DARK)
        set(v) = prefs.edit().putInt(KEY_THEME_MODE, v).apply()

    var subtitleSize: Int
        get() = prefs.getInt(KEY_SUBTITLE_SIZE, SUBTITLE_MEDIUM)
        set(v) = prefs.edit().putInt(KEY_SUBTITLE_SIZE, v).apply()

    var autoNext: Boolean
        get() = prefs.getBoolean(KEY_AUTO_NEXT, true)
        set(v) = prefs.edit().putBoolean(KEY_AUTO_NEXT, v).apply()

    var backgroundPlay: Boolean
        get() = prefs.getBoolean(KEY_BACKGROUND_PLAY, false)
        set(v) = prefs.edit().putBoolean(KEY_BACKGROUND_PLAY, v).apply()

    var pipEnabled: Boolean
        get() = prefs.getBoolean(KEY_PIP, true)
        set(v) = prefs.edit().putBoolean(KEY_PIP, v).apply()

    var autoSubtitle: Boolean
        get() = prefs.getBoolean(KEY_AUTO_SUBTITLE, true)
        set(v) = prefs.edit().putBoolean(KEY_AUTO_SUBTITLE, v).apply()

    var appLockEnabled: Boolean
        get() = prefs.getBoolean(KEY_APP_LOCK, false)
        set(v) = prefs.edit().putBoolean(KEY_APP_LOCK, v).apply()

    var lockTimeoutSec: Int
        get() = prefs.getInt(KEY_LOCK_TIMEOUT, 60)
        set(v) = prefs.edit().putInt(KEY_LOCK_TIMEOUT, v).apply()

    fun positionKey(uri: String): String = "pos_" + uri.hashCode().toString()

    fun getPosition(uri: String): Long = prefs.getLong(positionKey(uri), 0L)

    fun setPosition(uri: String, ms: Long) {
        prefs.edit().putLong(positionKey(uri), ms).apply()
    }
}

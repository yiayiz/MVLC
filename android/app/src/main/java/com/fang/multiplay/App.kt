package com.fang.multiplay

import android.app.Activity
import android.app.Application
import android.os.Bundle
import androidx.appcompat.app.AppCompatDelegate
import com.fang.multiplay.data.AppLock
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.data.UrlStore
import com.fang.multiplay.source.SmbSessionManager

class App : Application() {
    var startedCount = 0
    var backgroundAt = 0L
    var foregroundAt = 0L

    override fun onCreate() {
        super.onCreate()
        Settings.init(this)
        ServerStore.init(this)
        UrlStore.init(this)
        FavoriteStore.init(this)
        ThumbStore.init(this)
        LayoutStore.init(this)
        MetaStore.init(this)
        AppLock.init(this)
        AppLog.init(this)
        applyTheme()
        registerActivityLifecycleCallbacks(object : ActivityLifecycleCallbacks {
            override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) {}
            override fun onActivityStarted(activity: Activity) {
                if (startedCount == 0) foregroundAt = System.currentTimeMillis()
                startedCount++
            }

            override fun onActivityResumed(activity: Activity) {}
            override fun onActivityPaused(activity: Activity) {}
            override fun onActivityStopped(activity: Activity) {
                startedCount--
                if (startedCount <= 0) {
                    startedCount = 0
                    backgroundAt = System.currentTimeMillis()
                }
            }

            override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) {}
            override fun onActivityDestroyed(activity: Activity) {}
        })
    }

    private fun applyTheme() {
        AppCompatDelegate.setDefaultNightMode(
            when (Settings.themeMode) {
                Settings.THEME_LIGHT -> AppCompatDelegate.MODE_NIGHT_NO
                Settings.THEME_SYSTEM -> AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
                else -> AppCompatDelegate.MODE_NIGHT_YES
            }
        )
    }

    override fun onTerminate() {
        SmbSessionManager.get().closeAll()
        super.onTerminate()
    }
}

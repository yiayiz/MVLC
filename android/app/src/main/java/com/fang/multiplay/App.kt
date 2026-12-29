package com.fang.multiplay

import android.app.Application
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.data.UrlStore
import com.fang.multiplay.source.SmbSessionManager

class App : Application() {
    override fun onCreate() {
        super.onCreate()
        Settings.init(this)
        ServerStore.init(this)
        UrlStore.init(this)
        FavoriteStore.init(this)
        ThumbStore.init(this)
        LayoutStore.init(this)
    }

    override fun onTerminate() {
        SmbSessionManager.get().closeAll()
        super.onTerminate()
    }
}

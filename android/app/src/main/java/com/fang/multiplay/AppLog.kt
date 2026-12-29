package com.fang.multiplay

import android.content.Context
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

/** 轻量文件日志 + 崩溃记录（设置 → 导出日志）。 */
object AppLog {
    private const val MAX_BYTES = 256 * 1024L
    private lateinit var dir: File
    private lateinit var file: File

    fun init(context: Context) {
        dir = File(context.filesDir, "logs").apply { mkdirs() }
        file = File(dir, "mvlc.log")
        val prev = Thread.getDefaultUncaughtExceptionHandler()
        Thread.setDefaultUncaughtExceptionHandler { t, e ->
            try {
                append("CRASH", "${e.javaClass.name}: ${e.message}\n" + e.stackTraceToString())
            } catch (_: Exception) {
            }
            prev?.uncaughtException(t, e)
        }
    }

    @Synchronized
    fun append(tag: String, msg: String) {
        try {
            if (!::file.isInitialized) return
            if (file.exists() && file.length() > MAX_BYTES) {
                val old = File(dir, "mvlc.log.old")
                if (old.exists()) old.delete()
                file.renameTo(old)
            }
            val ts = SimpleDateFormat("MM-dd HH:mm:ss", Locale.US).format(Date())
            file.appendText("$ts [$tag] $msg\n")
        } catch (_: Exception) {
        }
    }

    fun readAll(): String {
        if (!::file.isInitialized) return ""
        return try {
            val sb = StringBuilder()
            val old = File(dir, "mvlc.log.old")
            if (old.exists()) sb.append(old.readText())
            if (file.exists()) sb.append(file.readText())
            sb.toString()
        } catch (_: Exception) {
            ""
        }
    }

    fun clear() {
        if (!::file.isInitialized) return
        try {
            file.delete()
            File(dir, "mvlc.log.old").delete()
        } catch (_: Exception) {
        }
    }
}

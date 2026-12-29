package com.fang.multiplay.source

object VideoFiles {
    private val VIDEO_EXTS = setOf(
        "mp4", "mkv", "webm", "avi", "mov", "m4v", "ts", "m2ts", "mts", "flv", "wmv",
        "mpg", "mpeg", "3gp", "rmvb", "rm", "ogv", "divx", "vob", "f4v", "asf", "m3u8", "mpd"
    )
    private val SUBTITLE_EXTS = setOf("srt", "ass", "ssa", "vtt", "sub")

    fun ext(name: String): String = name.substringAfterLast('.', "").lowercase()

    fun isVideo(name: String): Boolean = ext(name) in VIDEO_EXTS

    fun isHls(name: String): Boolean = name.endsWith(".m3u8", ignoreCase = true)

    fun isDash(name: String): Boolean = name.endsWith(".mpd", ignoreCase = true)

    fun isM3uPlaylist(name: String): Boolean = name.endsWith(".m3u", ignoreCase = true)

    fun isSubtitle(name: String): Boolean = ext(name) in SUBTITLE_EXTS

    fun formatSize(bytes: Long): String {
        if (bytes < 0) return ""
        if (bytes < 1024) return "$bytes B"
        val kb = bytes / 1024.0
        if (kb < 1024) return String.format("%.0f KB", kb)
        val mb = kb / 1024.0
        if (mb < 1024) return String.format("%.1f MB", mb)
        return String.format("%.2f GB", mb / 1024.0)
    }

    fun formatDuration(ms: Long): String {
        if (ms <= 0) return "00:00"
        val totalSec = ms / 1000
        val h = totalSec / 3600
        val m = (totalSec % 3600) / 60
        val s = totalSec % 60
        return if (h > 0) String.format("%d:%02d:%02d", h, m, s) else String.format("%02d:%02d", m, s)
    }
}

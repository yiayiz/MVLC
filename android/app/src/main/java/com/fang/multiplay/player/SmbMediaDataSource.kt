package com.fang.multiplay.player

import android.annotation.SuppressLint
import android.media.MediaDataSource
import android.net.Uri
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.source.SmbSessionManager
import com.hierynomus.smbj.share.File

/** 给 MediaMetadataRetriever 用的 SMB 随机读取数据源（生成远程视频缩略图）。 */
@SuppressLint("NewApi")
class SmbMediaDataSource(
    private val manager: SmbSessionManager,
    private val cfg: ServerConfig,
    uri: Uri
) : MediaDataSource() {

    private val loc = SmbSessionManager.parseSmbUri(uri)
    private val file: File = manager.openFile(cfg, loc.share, loc.path)
    private val size: Long = manager.fileSize(file)

    override fun getSize(): Long = size

    override fun readAt(position: Long, buffer: ByteArray, offset: Int, length: Int): Int {
        if (position >= size) return -1
        val toRead = minOf(length.toLong(), size - position).toInt()
        if (toRead <= 0) return -1
        val n = file.read(buffer, position, offset, toRead)
        return if (n <= 0) -1 else n
    }

    override fun close() {
        runCatching { file.close() }
    }
}

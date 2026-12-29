package com.fang.multiplay.player

import android.net.Uri
import androidx.media3.common.C
import androidx.media3.common.PlaybackException
import androidx.annotation.OptIn
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.BaseDataSource
import androidx.media3.datasource.DataSource
import androidx.media3.datasource.DataSourceException
import androidx.media3.datasource.DataSpec
import com.fang.multiplay.AppLog
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.source.SmbLocation
import com.fang.multiplay.source.SmbSessionManager
import com.hierynomus.smbj.share.File

@OptIn(UnstableApi::class)
class SmbDataSource(
    private val manager: SmbSessionManager,
    private val config: ServerConfig
) : BaseDataSource(true) {

    private var file: File? = null
    private var uri: Uri? = null
    private var location: SmbLocation? = null
    private var position = 0L
    private var bytesRemaining = 0L
    private var opened = false
    private var retried = false

    override fun open(dataSpec: DataSpec): Long {
        uri = dataSpec.uri
        try {
            val loc = SmbSessionManager.parseSmbUri(dataSpec.uri)
            location = loc
            val f = openWithRetry(loc)
            val size = manager.fileSize(f)
            position = dataSpec.position
            bytesRemaining = if (dataSpec.length != C.LENGTH_UNSET.toLong()) dataSpec.length else size - position
            if (bytesRemaining < 0) {
                throw DataSourceException(PlaybackException.ERROR_CODE_IO_READ_POSITION_OUT_OF_RANGE)
            }
            opened = true
            retried = false
            transferInitializing(dataSpec)
            transferStarted(dataSpec)
            return bytesRemaining
        } catch (e: Exception) {
            closeQuietly()
            if (e is DataSourceException) throw e
            AppLog.append("smb", "open failed ${dataSpec.uri}: ${e.message}")
            throw DataSourceException(e, PlaybackException.ERROR_CODE_IO_UNSPECIFIED)
        }
    }

    private fun openWithRetry(loc: SmbLocation): File {
        return try {
            manager.openFile(config, loc.share, loc.path)
        } catch (e: Exception) {
            AppLog.append("smb", "open retry after ${e.message}")
            manager.invalidate(config, loc.share)
            manager.openFile(config, loc.share, loc.path)
        }
    }

    override fun read(buffer: ByteArray, offset: Int, length: Int): Int {
        if (length == 0) return 0
        if (bytesRemaining == 0L) return C.RESULT_END_OF_INPUT
        val f = file ?: return C.RESULT_END_OF_INPUT
        val toRead = minOf(length.toLong(), bytesRemaining).toInt()
        val n = try {
            f.read(buffer, position, offset, toRead)
        } catch (e: Exception) {
            if (!retried) {
                retried = true
                try {
                    reconnect()
                    file?.read(buffer, position, offset, toRead) ?: throw e
                } catch (e2: Exception) {
                    AppLog.append("smb", "read retry failed: ${e2.message}")
                    throw DataSourceException(e2, PlaybackException.ERROR_CODE_IO_UNSPECIFIED)
                }
            } else {
                AppLog.append("smb", "read failed: ${e.message}")
                throw DataSourceException(e, PlaybackException.ERROR_CODE_IO_UNSPECIFIED)
            }
        }
        if (n == -1) return C.RESULT_END_OF_INPUT
        position += n
        bytesRemaining -= n
        bytesTransferred(n)
        return n
    }

    private fun reconnect() {
        val loc = location ?: return
        closeQuietly()
        manager.invalidate(config, loc.share)
        file = manager.openFile(config, loc.share, loc.path)
    }

    override fun getUri(): Uri? = uri

    override fun close() {
        closeQuietly()
        if (opened) {
            opened = false
            transferEnded()
        }
    }

    private fun closeQuietly() {
        runCatching { file?.close() }
        file = null
    }

    class Factory(
        private val manager: SmbSessionManager,
        private val config: ServerConfig
    ) : DataSource.Factory {
        override fun createDataSource(): DataSource = SmbDataSource(manager, config)
    }
}

package com.fang.multiplay.source

import android.net.Uri
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.ServerConfig
import com.hierynomus.msdtyp.AccessMask
import com.hierynomus.msfscc.FileAttributes
import com.hierynomus.msfscc.fileinformation.FileStandardInformation
import com.hierynomus.mssmb2.SMB2CreateDisposition
import com.hierynomus.mssmb2.SMB2ShareAccess
import com.hierynomus.security.jce.JceSecurityProvider
import com.hierynomus.smbj.SMBClient
import com.hierynomus.smbj.SmbConfig
import com.hierynomus.smbj.auth.AuthenticationContext
import com.hierynomus.smbj.connection.Connection
import com.hierynomus.smbj.session.Session
import com.hierynomus.smbj.share.DiskShare
import com.hierynomus.smbj.share.File
import java.io.IOException
import java.util.EnumSet
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit

data class SmbLocation(val host: String, val port: Int, val share: String, val path: String)

class SmbSessionManager private constructor() {

    private class Handle(
        val client: SMBClient,
        val connection: Connection,
        val session: Session,
        val share: DiskShare
    )

    private val handles = ConcurrentHashMap<String, Handle>()

    private val smbConfig: SmbConfig = SmbConfig.builder()
        .withSecurityProvider(JceSecurityProvider())
        .withTimeout(15, TimeUnit.SECONDS)
        .withSoTimeout(30, TimeUnit.SECONDS)
        .withReadTimeout(30, TimeUnit.SECONDS)
        .withWriteTimeout(30, TimeUnit.SECONDS)
        .withEncryptData(false)
        .withSigningRequired(false)
        .withMultiProtocolNegotiate(true)
        .build()

    @Synchronized
    fun getShare(cfg: ServerConfig, shareName: String): DiskShare {
        val key = "${cfg.id}|${cfg.host}:${cfg.port}:${cfg.username}:$shareName"
        val existing = handles[key]
        if (existing != null) {
            if (existing.connection.isConnected) return existing.share
            handles.remove(key)
            runCatching { existing.client.close() }
        }
        val client = SMBClient(smbConfig)
        val connection = client.connect(cfg.host, if (cfg.port > 0) cfg.port else 445)
        val auth = if (cfg.username.isEmpty()) {
            AuthenticationContext.guest()
        } else {
            AuthenticationContext(cfg.username, cfg.password.toCharArray(), cfg.domain.ifEmpty { null })
        }
        val session = connection.authenticate(auth)
        val share = session.connectShare(shareName) as? DiskShare
            ?: throw IOException("无法打开共享: $shareName")
        handles[key] = Handle(client, connection, session, share)
        return share
    }

    fun list(cfg: ServerConfig, shareName: String, path: String): List<MediaEntry> {
        val share = getShare(cfg, shareName)
        val smbPath = toSmbPath(path)
        val items = share.list(smbPath)
        return items.mapNotNull { info ->
            val name = info.fileName
            if (name == "." || name == ".." || name.isEmpty()) return@mapNotNull null
            val isDir = (info.fileAttributes and FileAttributes.FILE_ATTRIBUTE_DIRECTORY.value) != 0L
            val childPath = if (path.isEmpty()) name else "$path/$name"
            MediaEntry(
                name = name,
                path = childPath,
                isDirectory = isDir,
                size = info.endOfFile,
                lastModified = info.lastWriteTime.toEpochMillis(),
                sourceId = cfg.id,
                uri = if (isDir) null else buildSmbUri(cfg, shareName, childPath),
                isVideo = !isDir && VideoFiles.isVideo(name)
            )
        }.sortedWith(compareBy<MediaEntry> { !it.isDirectory }.thenBy { it.name.lowercase() })
    }

    fun openFile(cfg: ServerConfig, shareName: String, path: String): File {
        val share = getShare(cfg, shareName)
        return share.openFile(
            toSmbPath(path),
            EnumSet.of(AccessMask.GENERIC_READ),
            null,
            SMB2ShareAccess.ALL,
            SMB2CreateDisposition.FILE_OPEN,
            null
        )
    }

    fun fileSize(file: File): Long = file.getFileInformation(FileStandardInformation::class.java).endOfFile

    @Synchronized
    fun closeAll() {
        handles.values.forEach { h -> runCatching { h.client.close() } }
        handles.clear()
    }

    /** 丢弃某个共享的缓存会话（断线重连时调用）。 */
    @Synchronized
    fun invalidate(cfg: ServerConfig, shareName: String) {
        val key = "${cfg.id}|${cfg.host}:${cfg.port}:${cfg.username}:$shareName"
        handles.remove(key)?.let { h -> runCatching { h.client.close() } }
    }

    @Synchronized
    fun closeServer(serverId: String) {
        val keys = handles.keys.filter { it.startsWith("$serverId|") }
        keys.forEach { k ->
            handles.remove(k)?.let { h -> runCatching { h.client.close() } }
        }
    }

    companion object {
        private val instance = SmbSessionManager()

        fun get(): SmbSessionManager = instance

        fun toSmbPath(path: String): String = path.trim('/').replace('/', '\\')

        fun buildSmbUri(cfg: ServerConfig, shareName: String, path: String): Uri {
            val b = Uri.Builder()
                .scheme("smb")
                .encodedAuthority("${cfg.host}:${if (cfg.port > 0) cfg.port else 445}")
                .appendPath(shareName)
            path.trim('/').split('/').filter { it.isNotEmpty() }.forEach { b.appendPath(it) }
            return b.build()
        }

        fun parseSmbUri(uri: Uri): SmbLocation {
            val host = uri.host ?: throw IOException("无效的 SMB 地址")
            val port = if (uri.port > 0) uri.port else 445
            val segs = uri.pathSegments
            if (segs.isEmpty()) throw IOException("SMB 地址缺少共享名")
            val share = segs[0]
            val path = segs.drop(1).joinToString("/")
            return SmbLocation(host, port, share, path)
        }
    }
}

package com.fang.multiplay.player

import android.content.Context
import android.net.Uri
import androidx.annotation.OptIn
import androidx.media3.common.C
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.MimeTypes
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DataSource
import androidx.media3.datasource.DefaultDataSource
import androidx.media3.datasource.okhttp.OkHttpDataSource
import androidx.media3.exoplayer.dash.DashMediaSource
import androidx.media3.exoplayer.hls.HlsMediaSource
import androidx.media3.exoplayer.source.MediaSource
import androidx.media3.exoplayer.source.ProgressiveMediaSource
import androidx.media3.extractor.DefaultExtractorsFactory
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.source.HttpClients
import com.fang.multiplay.source.SmbSessionManager
import com.fang.multiplay.source.VideoFiles

@OptIn(UnstableApi::class)
object MediaSourceBuilder {

    fun build(context: Context, item: PlayItem, subtitleUri: Uri? = null): MediaSource {
        val scheme = item.uri.scheme?.lowercase() ?: ""
        val base: DataSource.Factory = when (scheme) {
            "smb" -> {
                val cfg = ServerStore.get(item.sourceId)
                    ?: throw IllegalStateException("找不到 SMB 服务器配置")
                SmbDataSource.Factory(SmbSessionManager.get(), cfg)
            }
            "http", "https" -> {
                val server = ServerStore.get(item.sourceId)
                val client = if (server != null && server.type == SourceType.WEBDAV) {
                    HttpClients.forServer(server)
                } else {
                    HttpClients.forUrl(item.trustAllCerts)
                }
                val headers = if (server != null && server.type == SourceType.WEBDAV) {
                    HttpClients.authHeaders(server)
                } else {
                    emptyMap()
                }
                OkHttpDataSource.Factory(client).setDefaultRequestProperties(headers)
            }
            else -> DefaultDataSource.Factory(context)
        }
        // DefaultDataSource handles file://, content:// (including external subtitles) and
        // delegates http/https/smb to the base factory.
        val factory: DataSource.Factory = when (scheme) {
            "http", "https", "smb" -> DefaultDataSource.Factory(context, base)
            else -> base
        }

        val builder = MediaItem.Builder()
            .setUri(item.uri)
            .setMediaMetadata(MediaMetadata.Builder().setTitle(item.title).build())
        if (subtitleUri != null) {
            val ext = VideoFiles.ext(subtitleUri.lastPathSegment ?: "")
            val mime = when (ext) {
                "ass", "ssa" -> MimeTypes.TEXT_SSA
                "vtt" -> MimeTypes.TEXT_VTT
                else -> MimeTypes.APPLICATION_SUBRIP
            }
            builder.setSubtitleConfigurations(
                listOf(
                    MediaItem.SubtitleConfiguration.Builder(subtitleUri)
                        .setMimeType(mime)
                        .setLanguage("und")
                        .setSelectionFlags(C.SELECTION_FLAG_DEFAULT)
                        .build()
                )
            )
        }
        val mediaItem = builder.build()

        val path = item.uri.path ?: item.title
        return when {
            item.isHls || VideoFiles.isHls(path) ->
                HlsMediaSource.Factory(factory)
                    .setAllowChunklessPreparation(true)
                    .createMediaSource(mediaItem)
            item.isDash || VideoFiles.isDash(path) ->
                DashMediaSource.Factory(factory).createMediaSource(mediaItem)
            else ->
                ProgressiveMediaSource.Factory(
                    factory,
                    DefaultExtractorsFactory().setConstantBitrateSeekingEnabled(true)
                ).createMediaSource(mediaItem)
        }
    }
}

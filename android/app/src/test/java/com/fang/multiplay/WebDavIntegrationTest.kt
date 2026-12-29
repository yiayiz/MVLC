package com.fang.multiplay

import android.content.Context
import androidx.annotation.OptIn
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.hls.HlsMediaSource
import androidx.media3.exoplayer.source.ProgressiveMediaSource
import androidx.test.core.app.ApplicationProvider
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.player.MediaSourceBuilder
import com.fang.multiplay.source.WebDavClient
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.net.Socket

@OptIn(UnstableApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class WebDavIntegrationTest {

    private val cfg = ServerConfig(
        id = "davtest",
        type = SourceType.WEBDAV,
        name = "local-dav",
        host = "127.0.0.1",
        port = 8088,
        username = "davuser",
        password = "davpass",
        basePath = "/dav"
    )

    private fun serverAvailable(): Boolean = try {
        Socket("127.0.0.1", 8088).use { true }
    } catch (e: Exception) {
        false
    }

    @Test
    fun listAndBuildSourcesOverWebDav() {
        assumeTrue("local WebDAV test server (127.0.0.1:8088) not running", serverAvailable())
        val client = WebDavClient(cfg)
        val root = client.list("")
        println("WebDAV root: " + root.map { "${it.name}(dir=${it.isDirectory},size=${it.size})" })
        assertTrue(root.any { it.name == "hello.txt" && !it.isDirectory && it.size == 34L })
        assertTrue(root.any { it.name == "sub" && it.isDirectory })
        assertTrue(root.any { it.name == "电影" && it.isDirectory })

        val movieDir = client.list("电影")
        println("WebDAV 电影: " + movieDir.map { "${it.name} -> ${it.uri}" })
        val video = movieDir.firstOrNull { it.name == "测试 视频.mp4" }
        assertTrue("expected 测试 视频.mp4 in $movieDir", video != null)
        assertTrue(video!!.uri.toString().contains("%E7%94%B5%E5%BD%B1"))
        assertTrue(video.uri.toString().contains("%20"))

        val sub = client.list("sub")
        val hls = sub.firstOrNull { it.name == "a.m3u8" }
        assertTrue(hls != null)

        ServerStore.save(cfg)
        val context = ApplicationProvider.getApplicationContext<Context>()
        val mp4Item = PlayItem("测试 视频.mp4", video.uri!!, sourceId = cfg.id)
        val mp4Source = MediaSourceBuilder.build(context, mp4Item)
        assertTrue("mp4 should use ProgressiveMediaSource", mp4Source is ProgressiveMediaSource)

        val hlsItem = PlayItem("a.m3u8", hls!!.uri!!, sourceId = cfg.id, isHls = true)
        val hlsSource = MediaSourceBuilder.build(context, hlsItem)
        assertTrue("m3u8 should use HlsMediaSource", hlsSource is HlsMediaSource)

        val localItem = PlayItem("local.mp4", android.net.Uri.parse("file:///sdcard/movie.mp4"))
        val localSource = MediaSourceBuilder.build(context, localItem)
        assertTrue(localSource is ProgressiveMediaSource)
        assertEquals("local.mp4", localItem.title)
    }
}

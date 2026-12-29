package com.fang.multiplay

import androidx.annotation.OptIn
import androidx.media3.common.util.UnstableApi
import androidx.media3.datasource.DataSpec
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.player.SmbDataSource
import com.fang.multiplay.source.SmbSessionManager
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config
import java.io.ByteArrayOutputStream
import java.net.Socket

@OptIn(UnstableApi::class)
@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class SmbIntegrationTest {

    private val cfg = ServerConfig(
        id = "smbtest",
        type = SourceType.SMB,
        name = "local-test",
        host = "127.0.0.1",
        port = 4455,
        username = "test",
        password = "test123",
        share = "share"
    )

    private fun serverAvailable(): Boolean = try {
        Socket("127.0.0.1", 4455).use { true }
    } catch (e: Exception) {
        false
    }

    @Test
    fun listAndReadOverSmb() {
        assumeTrue("local SMB test server (127.0.0.1:4455) not running", serverAvailable())
        val mgr = SmbSessionManager.get()
        val root = mgr.list(cfg, "share", "")
        println("SMB root: " + root.map { "${it.name}(dir=${it.isDirectory},size=${it.size})" })
        assertTrue(root.any { it.name == "hello.txt" && !it.isDirectory })
        assertTrue(root.any { it.name == "sub" && it.isDirectory })

        val sub = mgr.list(cfg, "share", "sub")
        println("SMB sub: " + sub.map { "${it.name} -> ${it.uri}" })
        assertTrue(sub.any { it.name == "video.mp4" && it.uri != null })

        val uri = SmbSessionManager.buildSmbUri(cfg, "share", "hello.txt")
        val expected = "Hello MultiPlay SMB! 0123456789 ABCDEFGHIJKLMNOPQRSTUVWXYZ"

        val ds = SmbDataSource(mgr, cfg)
        val len = ds.open(DataSpec.Builder().setUri(uri).build())
        val buf = ByteArray(1024)
        val out = ByteArrayOutputStream()
        while (true) {
            val n = ds.read(buf, 0, buf.size)
            if (n == -1) break
            out.write(buf, 0, n)
        }
        ds.close()
        assertEquals(expected, out.toString("UTF-8"))
        assertEquals(expected.length.toLong(), len)

        val ds2 = SmbDataSource(mgr, cfg)
        val len2 = ds2.open(DataSpec.Builder().setUri(uri).setPosition(6).build())
        val b2 = ByteArray(9)
        val n2 = ds2.read(b2, 0, 9)
        ds2.close()
        assertEquals("MultiPlay", String(b2, 0, n2))
        assertEquals(expected.length - 6L, len2)

        mgr.closeAll()
    }
}

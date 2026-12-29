package com.fang.multiplay

import android.net.Uri
import androidx.test.core.app.ApplicationProvider
import com.fang.multiplay.data.AppLock
import com.fang.multiplay.data.BackupManager
import com.fang.multiplay.data.CryptoBox
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.data.UrlStore
import com.fang.multiplay.player.SubtitleHelper
import com.fang.multiplay.ui.LayoutPreset
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class UpgradeTest {

    private fun item(name: String, url: String, sourceId: String = "") =
        PlayItem(name, Uri.parse(url), sourceId = sourceId)

    @Test
    fun layoutPresetCountIs27PlusAuto() {
        val presets = LayoutPreset.values().filter { it != LayoutPreset.AUTO }
        assertEquals(27, presets.size)
        assertEquals(28, LayoutPreset.values().size)
        assertEquals(27, presets.map { it.name }.distinct().size)
    }

    @Test
    fun favoriteGroupsWork() {
        val a = item("A", "smb://192.168.1.10:445/video/a.mp4", "srv1")
        val b = item("B", "http://192.168.1.10:5005/dav/b.m3u8")
        FavoriteStore.remove(a.uri.toString())
        FavoriteStore.remove(b.uri.toString())
        assertTrue(FavoriteStore.addGroup("电影"))
        assertFalse(FavoriteStore.addGroup("电影"))
        FavoriteStore.add(a, "电影")
        FavoriteStore.add(b)
        assertEquals("电影", FavoriteStore.groupOf(a.uri.toString()))
        assertEquals(FavoriteStore.DEFAULT_GROUP, FavoriteStore.groupOf(b.uri.toString()))
        assertTrue(FavoriteStore.all("电影").any { it.uri == a.uri })
        assertFalse(FavoriteStore.all("电影").any { it.uri == b.uri })
        assertTrue(FavoriteStore.all(null).size >= 2)
        assertTrue(FavoriteStore.moveToGroup(b.uri.toString(), "电影"))
        assertEquals("电影", FavoriteStore.groupOf(b.uri.toString()))
        assertTrue(FavoriteStore.renameGroup("电影", "影片"))
        assertEquals("影片", FavoriteStore.groupOf(a.uri.toString()))
        assertTrue(FavoriteStore.deleteGroup("影片"))
        assertEquals(FavoriteStore.DEFAULT_GROUP, FavoriteStore.groupOf(a.uri.toString()))
        assertFalse(FavoriteStore.deleteGroup(FavoriteStore.DEFAULT_GROUP))
        FavoriteStore.remove(a.uri.toString())
        FavoriteStore.remove(b.uri.toString())
    }

    @Test
    fun cryptoBoxRoundTrip() {
        val plain = "p@ssw0rd-中文"
        val enc = CryptoBox.encrypt(plain)
        assertEquals(plain, CryptoBox.decrypt(enc))
        assertEquals("legacy-plain", CryptoBox.decrypt("legacy-plain"))
        assertEquals("", CryptoBox.decrypt(""))
    }

    @Test
    fun serverStoreEncryptsPassword() {
        val cfg = ServerConfig(
            id = "test-enc-" + System.nanoTime(),
            type = SourceType.SMB,
            name = "测试",
            host = "192.168.1.10",
            port = 445,
            username = "u",
            password = "secret123",
            share = "video"
        )
        ServerStore.save(cfg)
        val loaded = ServerStore.get(cfg.id)
        assertNotNull(loaded)
        assertEquals("secret123", loaded!!.password)
        ServerStore.delete(cfg.id)
    }

    @Test
    fun metaStoreTracksDurationPositionAndPlays() {
        val uri = "http://example.com/meta-test.mp4"
        MetaStore.clear()
        assertEquals(0L, MetaStore.duration(uri))
        MetaStore.setDuration(uri, 120_000)
        MetaStore.setPosition(uri, 45_000)
        MetaStore.addPlay(uri)
        MetaStore.addPlay(uri)
        assertEquals(120_000L, MetaStore.duration(uri))
        assertEquals(45_000L, MetaStore.position(uri))
        assertEquals(2, MetaStore.plays(uri))
        MetaStore.clear()
        assertEquals(0, MetaStore.plays(uri))
    }

    @Test
    fun appLockSetVerifyClear() {
        AppLock.clear()
        assertFalse(AppLock.isSet())
        AppLock.setPin("1234")
        assertTrue(AppLock.isSet())
        assertTrue(AppLock.verify("1234"))
        assertFalse(AppLock.verify("0000"))
        AppLock.clear()
        assertFalse(AppLock.isSet())
        assertFalse(AppLock.verify("1234"))
    }

    @Test
    fun backupExportImportRoundTrip() {
        val cfg = ServerConfig(
            id = "test-backup-" + System.nanoTime(),
            type = SourceType.WEBDAV,
            name = "备份测试",
            host = "192.168.1.20",
            port = 5005,
            username = "u",
            password = "pw",
            basePath = "/dav"
        )
        ServerStore.save(cfg)
        val fav = item("备份收藏", "http://example.com/backup-fav.mp4")
        FavoriteStore.addGroup("备份分组")
        FavoriteStore.add(fav, "备份分组")
        val url = item("备份地址", "http://example.com/backup-url.m3u8")
        UrlStore.add(url)

        val json = BackupManager.exportJson()
        assertTrue(json.contains("备份测试"))
        assertTrue(json.contains("备份分组"))

        ServerStore.delete(cfg.id)
        FavoriteStore.remove(fav.uri.toString())
        UrlStore.remove(url.uri.toString())

        val res = BackupManager.importJson(json)
        assertTrue(res.servers >= 1)
        assertTrue(res.favorites >= 1)
        assertTrue(res.urls >= 1)
        assertNotNull(ServerStore.get(cfg.id))
        assertEquals("pw", ServerStore.get(cfg.id)!!.password)
        assertTrue(FavoriteStore.isFavorite(fav.uri.toString()))
        assertEquals("备份分组", FavoriteStore.groupOf(fav.uri.toString()))
        assertTrue(UrlStore.all().any { it.uri == url.uri })

        ServerStore.delete(cfg.id)
        FavoriteStore.remove(fav.uri.toString())
        UrlStore.remove(url.uri.toString())
    }

    @Test
    fun subtitleDecodeHandlesUtf8GbkAndBom() {
        val text = "1\n00:00:01,000 --> 00:00:02,000\n你好，世界\n"
        assertEquals(text, SubtitleHelper.decodeText(text.toByteArray(Charsets.UTF_8)))
        val gbk = text.toByteArray(charset("GB18030"))
        assertEquals(text, SubtitleHelper.decodeText(gbk))
        val bom = byteArrayOf(0xEF.toByte(), 0xBB.toByte(), 0xBF.toByte()) + text.toByteArray(Charsets.UTF_8)
        assertEquals(text, SubtitleHelper.decodeText(bom))
        val utf16 = byteArrayOf(0xFF.toByte(), 0xFE.toByte()) + text.toByteArray(Charsets.UTF_16LE)
        assertEquals(text, SubtitleHelper.decodeText(utf16))
    }

    @Test
    fun newSettingsDefaults() {
        assertEquals(Settings.VIEW_GRID, Settings.viewMode)
        assertEquals(Settings.SORT_NAME_ASC, Settings.sortMode)
        assertEquals(Settings.THEME_DARK, Settings.themeMode)
        assertEquals(Settings.SUBTITLE_MEDIUM, Settings.subtitleSize)
        assertTrue(Settings.autoNext)
        assertTrue(Settings.pipEnabled)
        assertTrue(Settings.autoSubtitle)
        assertFalse(Settings.backgroundPlay)
        Settings.viewMode = Settings.VIEW_LIST
        assertEquals(Settings.VIEW_LIST, Settings.viewMode)
        Settings.viewMode = Settings.VIEW_GRID
        Settings.themeMode = Settings.THEME_LIGHT
        assertEquals(Settings.THEME_LIGHT, Settings.themeMode)
        Settings.themeMode = Settings.THEME_DARK
    }

    @Test
    fun appLogWritesAndClears() {
        val ctx = ApplicationProvider.getApplicationContext<android.content.Context>()
        AppLog.init(ctx)
        AppLog.clear()
        AppLog.append("test", "hello log")
        assertTrue(AppLog.readAll().contains("hello log"))
        AppLog.clear()
        assertFalse(AppLog.readAll().contains("hello log"))
    }

    @Test
    fun entryAdapterSupportsGridAndList() {
        val adapter = com.fang.multiplay.ui.EntryAdapter({}, {}, {})
        val entries = listOf(
            com.fang.multiplay.data.MediaEntry(
                name = "a.mp4",
                path = "a",
                isDirectory = false,
                size = 100,
                sourceId = "local",
                uri = Uri.parse("content://media/external/video/media/1"),
                isVideo = true,
                durationMs = 60_000
            ),
            com.fang.multiplay.data.MediaEntry(name = "folder", path = "f", isDirectory = true)
        )
        adapter.submit(entries, emptySet(), emptySet())
        adapter.setViewMode(true)
        assertEquals(2, adapter.itemCount)
        assertEquals(1, adapter.getItemViewType(0))
        adapter.setViewMode(false)
        assertEquals(0, adapter.getItemViewType(0))
    }
}

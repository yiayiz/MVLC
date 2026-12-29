package com.fang.multiplay

import android.content.Context
import android.graphics.Bitmap
import android.net.Uri
import android.view.ContextThemeWrapper
import androidx.test.core.app.ApplicationProvider
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.ui.LayoutCodec
import com.fang.multiplay.ui.LayoutEngine
import com.fang.multiplay.ui.LayoutNode
import com.fang.multiplay.ui.LayoutPreset
import com.fang.multiplay.ui.PlayerPaneView
import com.fang.multiplay.ui.SplitOrientation
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class FeatureTest {

    private fun item(name: String, url: String, sourceId: String = "") =
        PlayItem(name, Uri.parse(url), sourceId = sourceId)

    @Test
    fun favoriteStoreToggleAndPersist() {
        val a = item("A", "smb://192.168.1.10:445/video/a.mp4", "srv1")
        val b = item("B", "http://192.168.1.10:5005/dav/b.m3u8")
        FavoriteStore.remove(a.uri.toString())
        FavoriteStore.remove(b.uri.toString())
        assertFalse(FavoriteStore.isFavorite(a.uri.toString()))
        assertTrue(FavoriteStore.toggle(a))
        assertTrue(FavoriteStore.isFavorite(a.uri.toString()))
        assertTrue(FavoriteStore.all().any { it.uri == a.uri && it.sourceId == "srv1" })
        assertFalse(FavoriteStore.toggle(a))
        assertFalse(FavoriteStore.isFavorite(a.uri.toString()))
        FavoriteStore.add(b)
        assertTrue(FavoriteStore.isFavorite(b.uri.toString()))
        FavoriteStore.remove(b.uri.toString())
        assertFalse(FavoriteStore.isFavorite(b.uri.toString()))
    }

    @Test
    fun thumbStoreSaveLoadClear() {
        val uri = "http://example.com/thumb-test.mp4"
        ThumbStore.clear()
        assertFalse(ThumbStore.has(uri))
        val bmp = Bitmap.createBitmap(64, 36, Bitmap.Config.ARGB_8888)
        bmp.eraseColor(0xFF336699.toInt())
        ThumbStore.save(uri, bmp)
        assertTrue(ThumbStore.has(uri))
        assertTrue(ThumbStore.count() >= 1)
        val loaded = ThumbStore.load(uri)
        assertNotNull(loaded)
        assertEquals(64, loaded!!.width)
        assertEquals(36, loaded.height)
        ThumbStore.clear()
        assertFalse(ThumbStore.has(uri))
        assertEquals(0, ThumbStore.count())
    }

    @Test
    fun layoutCodecRoundTrip() {
        val ids = listOf(11, 12, 13)
        val tree = LayoutNode.Split(
            SplitOrientation.VERTICAL,
            mutableListOf(
                LayoutNode.Leaf(11),
                LayoutNode.Split(
                    SplitOrientation.HORIZONTAL,
                    mutableListOf(LayoutNode.Leaf(12), LayoutNode.Leaf(13)),
                    mutableListOf(0.3f, 0.7f)
                )
            ),
            mutableListOf(0.6f, 0.4f)
        )
        val json = LayoutCodec.encode(tree)
        val decoded = LayoutCodec.decode(json, ids)
        assertNotNull(decoded)
        assertEquals("V(L11,H(L12,L13))", decoded!!.describe())
        val root = decoded as LayoutNode.Split
        assertEquals(0.6f, root.weights[0], 0.001f)
        assertEquals(0.4f, root.weights[1], 0.001f)
        val inner = root.children[1] as LayoutNode.Split
        assertEquals(0.3f, inner.weights[0], 0.001f)
        assertEquals(0.7f, inner.weights[1], 0.001f)
        // wrong pane count -> null
        assertNull(LayoutCodec.decode(json, listOf(1, 2)))
    }

    @Test
    fun layoutStoreSaveApplyDelete() {
        val ids = listOf(1, 2, 3)
        val tree = LayoutEngine.build(LayoutPreset.TOP1_BOTTOM2, ids, mapOf(1 to 16f / 9f, 2 to 16f / 9f, 3 to 16f / 9f), 2480f, 2200f, 42f)
        val saved = LayoutStore.save("测试布局", tree)
        assertNotNull(LayoutStore.get(saved.id))
        assertEquals(3, saved.paneCount)
        val decoded = LayoutCodec.decode(saved.treeJson, listOf(21, 22, 23))
        assertNotNull(decoded)
        assertEquals("V(L21,H(L22,L23))", decoded!!.describe())
        LayoutStore.delete(saved.id)
        assertNull(LayoutStore.get(saved.id))

        LayoutStore.saveLastCustom(tree)
        val lc = LayoutStore.lastCustom()
        assertNotNull(lc)
        assertEquals(3, lc!!.paneCount)
        LayoutStore.clearLastCustom()
        assertNull(LayoutStore.lastCustom())
    }

    @Test
    fun newPresetsBuildValidTrees() {
        val aspects = (1..9).associateWith { 16f / 9f }
        for (n in 1..9) {
            val ids = (1..n).toList()
            for (p in LayoutPreset.forCount(n)) {
                val tree = LayoutEngine.build(p, ids, aspects, 2480f, 2200f, 42f)
                assertEquals("preset ${p.name} for $n panes", n, tree.leaves().size)
                for (s in tree.splits()) {
                    assertEquals("weights sum for ${p.name}", 1f, s.weights.sum(), 0.001f)
                    assertTrue(s.weights.all { it > 0f })
                }
            }
        }
        assertTrue(LayoutPreset.forCount(4).any { it == LayoutPreset.TOP1_BOTTOM3 })
        assertTrue(LayoutPreset.forCount(5).any { it == LayoutPreset.MAIN_4 })
        assertTrue(LayoutPreset.forCount(8).any { it == LayoutPreset.GRID_2X4 })
        assertTrue(LayoutPreset.forCount(9).any { it == LayoutPreset.MAIN_8 })
    }

    @Test
    fun settingsActivityLaunches() {
        val controller = Robolectric.buildActivity(SettingsActivity::class.java).setup()
        assertNotNull(controller.get())
        controller.pause().stop().destroy()
    }

    @Test
    fun settingsDefaultsAndOrientation() {
        Settings.orientation = Settings.ORIENT_AUTO
        assertEquals(Settings.ORIENT_AUTO, Settings.orientation)
        Settings.orientation = Settings.ORIENT_LANDSCAPE
        assertEquals(Settings.ORIENT_LANDSCAPE, Settings.orientation)
        Settings.orientation = Settings.ORIENT_AUTO
        assertTrue(Settings.autoLoadLayout)
        assertTrue(Settings.autoThumbnail)
    }

    @Test
    fun paneFavoriteState() {
        val base = ApplicationProvider.getApplicationContext<Context>()
        val themed = ContextThemeWrapper(base, R.style.Theme_MultiPlay_Player)
        val pane = PlayerPaneView(themed, 1, item("A", "http://example.com/a.mp4"), object : PlayerPaneView.Listener {
            override fun onPaneActivated(pane: PlayerPaneView) {}
            override fun onPaneClose(pane: PlayerPaneView) {}
            override fun onPaneMaximizeToggle(pane: PlayerPaneView) {}
            override fun onPaneSpeedChanged(pane: PlayerPaneView, speed: Float) {}
            override fun onPaneAspectChanged(pane: PlayerPaneView, mode: Int) {}
            override fun onPaneMuteChanged(pane: PlayerPaneView, muted: Boolean) {}
            override fun onPaneVideoSize(pane: PlayerPaneView, aspect: Float) {}
            override fun onPaneTracksRequested(pane: PlayerPaneView) {}
            override fun onPaneRetry(pane: PlayerPaneView) {}
            override fun onPaneFavoriteToggle(pane: PlayerPaneView) {}
            override fun onPaneFirstFrame(pane: PlayerPaneView) {}
            override fun onPaneVolumeChanged(pane: PlayerPaneView, volume: Float) {}
        })
        assertFalse(pane.favorite)
        pane.setFavorite(true)
        assertTrue(pane.favorite)
        pane.setFavorite(false)
        assertFalse(pane.favorite)
        // no player attached: togglePlay must not crash
        pane.togglePlay()
    }
}

package com.fang.multiplay

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Looper
import android.view.ContextThemeWrapper
import android.view.View
import android.view.View.MeasureSpec
import androidx.test.core.app.ApplicationProvider
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.ui.LayoutEngine
import com.fang.multiplay.ui.PlayerPaneView
import com.fang.multiplay.ui.SplitLayout
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.Robolectric
import org.robolectric.RobolectricTestRunner
import org.robolectric.Shadows.shadowOf
import org.robolectric.annotation.Config

@RunWith(RobolectricTestRunner::class)
@Config(sdk = [34])
class RobolectricSmokeTest {

    @Test
    fun mainActivityLaunches() {
        val controller = Robolectric.buildActivity(MainActivity::class.java).setup()
        val activity = controller.get()
        assertNotNull(activity)
        assertNotNull(activity.findViewById<View>(R.id.recycler))
        assertNotNull(activity.findViewById<View>(R.id.chipGroup))
        controller.pause().stop().destroy()
    }

    @Test
    fun playerActivityLaunchesWithThreeItems() {
        val items = listOf(
            PlayItem("A", Uri.parse("http://127.0.0.1:1/a.mp4")),
            PlayItem("B", Uri.parse("http://127.0.0.1:1/b.mp4")),
            PlayItem("C", Uri.parse("http://127.0.0.1:1/c.mp4"))
        )
        val intent = Intent(ApplicationProvider.getApplicationContext(), PlayerActivity::class.java)
        intent.putExtra(PlayerActivity.EXTRA_ITEMS, PlayItem.listToJson(items))
        val controller = Robolectric.buildActivity(PlayerActivity::class.java, intent).setup()
        val activity = controller.get()
        shadowOf(Looper.getMainLooper()).idle()
        val split = activity.findViewById<SplitLayout>(R.id.splitLayout)
        assertNotNull(split)
        assertNotNull("tree should be built", split.tree)
        assertEquals(3, split.tree!!.leaves().size)
        assertTrue("layout should contain pane views", split.childCount >= 3)
        controller.pause().stop().destroy()
    }

    @Test
    fun playerPaneViewConstructs() {
        val base = ApplicationProvider.getApplicationContext<Context>()
        val themed = ContextThemeWrapper(base, R.style.Theme_MultiPlay_Player)
        val item = PlayItem("测试视频", Uri.parse("http://example.com/a.mp4"))
        val pane = PlayerPaneView(themed, 1, item, object : PlayerPaneView.Listener {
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
        assertNotNull(pane)
        pane.setSpeed(1.5f)
        assertEquals(1.5f, pane.speed, 0.001f)
        pane.setAspectMode(1)
        assertEquals(1, pane.aspectMode)
        pane.setMuted(true)
        assertTrue(pane.muted)
        pane.setLocked(true)
        assertTrue(pane.locked)
        pane.setLocked(false)
        pane.setMaximized(true)
        pane.showErrorText("测试错误")
        pane.hideError()
    }

    @Test
    fun splitLayoutLaysOutThreePanes() {
        val base = ApplicationProvider.getApplicationContext<Context>()
        val themed = ContextThemeWrapper(base, R.style.Theme_MultiPlay_Player)
        val layout = SplitLayout(themed)
        val views = (1..3).associateWith { View(themed) }
        val aspects = mapOf(1 to 16f / 9f, 2 to 16f / 9f, 3 to 16f / 9f)
        val tree = LayoutEngine.auto(views.keys.toList(), aspects, 2480f, 2200f, 42f)
        layout.setTree(tree, views)
        layout.measure(
            MeasureSpec.makeMeasureSpec(2480, MeasureSpec.EXACTLY),
            MeasureSpec.makeMeasureSpec(2200, MeasureSpec.EXACTLY)
        )
        layout.layout(0, 0, 2480, 2200)
        val areas = views.values.map { it.width.toLong() * it.height.toLong() }
        assertTrue("all panes should have non-zero area: $areas", areas.all { it > 0 })
        val total = areas.sum()
        assertTrue("panes should cover most of the screen, covered=$total", total > 2480L * 2200L * 0.9)
    }

    @Test
    fun splitLayoutFocusModeGivesFullScreenToPane() {
        val base = ApplicationProvider.getApplicationContext<Context>()
        val themed = ContextThemeWrapper(base, R.style.Theme_MultiPlay_Player)
        val layout = SplitLayout(themed)
        val views = (1..2).associateWith { View(themed) }
        val tree = LayoutEngine.auto(listOf(1, 2), mapOf(1 to 16f / 9f, 2 to 16f / 9f), 1000f, 2000f, 42f)
        layout.setTree(tree, views)
        layout.focusedPaneId = 2
        layout.measure(
            MeasureSpec.makeMeasureSpec(1000, MeasureSpec.EXACTLY),
            MeasureSpec.makeMeasureSpec(2000, MeasureSpec.EXACTLY)
        )
        layout.layout(0, 0, 1000, 2000)
        assertEquals(1000, views[2]!!.width)
        assertEquals(2000, views[2]!!.height)
        assertEquals(0, views[1]!!.width)
    }
}

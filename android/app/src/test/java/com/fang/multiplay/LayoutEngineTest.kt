package com.fang.multiplay

import com.fang.multiplay.ui.LayoutEngine
import com.fang.multiplay.ui.LayoutNode
import com.fang.multiplay.ui.LayoutPreset
import com.fang.multiplay.ui.SplitOrientation
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LayoutEngineTest {

    private val landscape = 16f / 9f
    private val portrait = 9f / 16f
    private val divider = 42f

    private fun aspects(vararg a: Float): Map<Int, Float> =
        a.mapIndexed { i, v -> (i + 1) to v }.toMap()

    private fun ids(n: Int) = (1..n).toList()

    @Test
    fun threeLandscapeOnUnfolded() {
        // vivo X Fold 5 inner screen landscape: 2480 x 2200
        val w = 2480f
        val h = 2200f
        val tree = LayoutEngine.auto(ids(3), aspects(landscape, landscape, landscape), w, h, divider)
        val score = LayoutEngine.score(tree, aspects(landscape, landscape, landscape), w, h, divider)
        val ratio = score / (w * h).toDouble()
        println("3 landscape unfolded -> ${tree.describe()} weights=${weights(tree)} coverage=${"%.3f".format(ratio)}")
        assertTrue("coverage should be > 0.9, was $ratio", ratio > 0.9)
        // best arrangement: two videos on top, one full-width video below (or mirrored)
        assertTrue(tree.describe() == "V(H(L1,L2),L3)" || tree.describe() == "V(L1,H(L2,L3))")
    }

    @Test
    fun twoPortraitOnUnfolded() {
        val w = 2480f
        val h = 2200f
        val a = aspects(portrait, portrait)
        val tree = LayoutEngine.auto(ids(2), a, w, h, divider)
        val score = LayoutEngine.score(tree, a, w, h, divider)
        val ratio = score / (w * h).toDouble()
        println("2 portrait unfolded -> ${tree.describe()} weights=${weights(tree)} coverage=${"%.3f".format(ratio)}")
        assertEquals("H(L1,L2)", tree.describe())
        assertTrue("coverage should be > 0.9, was $ratio", ratio > 0.9)
    }

    @Test
    fun twoLandscapeOnFolded() {
        // outer screen: 1216 x 2640
        val w = 1216f
        val h = 2640f
        val a = aspects(landscape, landscape)
        val tree = LayoutEngine.auto(ids(2), a, w, h, divider)
        println("2 landscape folded -> ${tree.describe()} weights=${weights(tree)}")
        assertEquals("V(L1,L2)", tree.describe())
    }

    @Test
    fun threeLandscapeOnFolded() {
        val w = 1216f
        val h = 2640f
        val a = aspects(landscape, landscape, landscape)
        val tree = LayoutEngine.auto(ids(3), a, w, h, divider)
        println("3 landscape folded -> ${tree.describe()} weights=${weights(tree)}")
        assertEquals("V(L1,L2,L3)", tree.describe())
    }

    @Test
    fun threePortraitOnFolded() {
        val w = 1216f
        val h = 2640f
        val a = aspects(portrait, portrait, portrait)
        val tree = LayoutEngine.auto(ids(3), a, w, h, divider)
        val score = LayoutEngine.score(tree, a, w, h, divider)
        val ratio = score / (w * h).toDouble()
        println("3 portrait folded -> ${tree.describe()} weights=${weights(tree)} coverage=${"%.3f".format(ratio)}")
        // two portrait videos side by side on top, one below uses the tall screen far better than 3 columns
        assertEquals("V(H(L1,L2),L3)", tree.describe())
        assertTrue("coverage should be > 0.65, was $ratio", ratio > 0.65)
    }

    @Test
    fun fourLandscapeOnUnfolded() {
        val w = 2480f
        val h = 2200f
        val a = aspects(landscape, landscape, landscape, landscape)
        val tree = LayoutEngine.auto(ids(4), a, w, h, divider)
        println("4 landscape unfolded -> ${tree.describe()} weights=${weights(tree)}")
        assertTrue(tree.describe().contains("H(L") && tree.describe().contains("V("))
    }

    @Test
    fun sixLandscapeOnUnfolded() {
        val w = 2480f
        val h = 2200f
        val a = aspects(landscape, landscape, landscape, landscape, landscape, landscape)
        val tree = LayoutEngine.auto(ids(6), a, w, h, divider)
        val score = LayoutEngine.score(tree, a, w, h, divider)
        val ratio = score / (w * h).toDouble()
        println("6 landscape unfolded -> ${tree.describe()} weights=${weights(tree)} coverage=${"%.3f".format(ratio)}")
        assertTrue("coverage should be > 0.85, was $ratio", ratio > 0.85)
    }

    @Test
    fun mixedLandscapeAndPortrait() {
        val w = 2480f
        val h = 2200f
        val a = aspects(landscape, portrait, landscape)
        val tree = LayoutEngine.auto(ids(3), a, w, h, divider)
        val score = LayoutEngine.score(tree, a, w, h, divider)
        println("mixed unfolded -> ${tree.describe()} weights=${weights(tree)} coverage=${"%.3f".format(score / (w * h))}")
        assertTrue(score > 0)
    }

    @Test
    fun weightsAlwaysSumToOne() {
        for (n in 1..9) {
            val a = aspects(*FloatArray(n) { if (it % 2 == 0) landscape else portrait })
            val tree = LayoutEngine.auto(ids(n), a, 2480f, 2200f, divider)
            for (s in tree.splits()) {
                val sum = s.weights.sum()
                assertEquals("split weights sum for n=$n", 1f, sum, 0.001f)
                assertTrue(s.weights.all { it > 0f })
            }
        }
    }

    @Test
    fun presetsBuildExpectedShapes() {
        val a = aspects(landscape, landscape, landscape)
        assertEquals("V(L1,H(L2,L3))", LayoutEngine.build(LayoutPreset.TOP1_BOTTOM2, ids(3), a, 2480f, 2200f, divider).describe())
        assertEquals("V(H(L1,L2),L3)", LayoutEngine.build(LayoutPreset.TOP2_BOTTOM1, ids(3), a, 2480f, 2200f, divider).describe())
        assertEquals("H(L1,L2,L3)", LayoutEngine.build(LayoutPreset.COLS_3, ids(3), a, 2480f, 2200f, divider).describe())
        assertEquals("V(L1,L2,L3)", LayoutEngine.build(LayoutPreset.ROWS_3, ids(3), a, 2480f, 2200f, divider).describe())
        val four = aspects(landscape, landscape, landscape, landscape)
        assertEquals("V(H(L1,L2),H(L3,L4))", LayoutEngine.build(LayoutPreset.GRID_2X2, ids(4), four, 2480f, 2200f, divider).describe())
    }

    @Test
    fun manualWeightsForTop1Bottom2() {
        val a = aspects(landscape, landscape, landscape)
        val tree = LayoutEngine.build(LayoutPreset.TOP1_BOTTOM2, ids(3), a, 2480f, 2200f, divider)
        val root = tree as LayoutNode.Split
        assertEquals(SplitOrientation.VERTICAL, root.orientation)
        // top video wants full width 2480 -> height 1395; bottom two want 1240 wide -> height 697.5
        // ratio 1395 : 697.5 = 2 : 1
        assertEquals(2f / 3f, root.weights[0], 0.02f)
        assertEquals(1f / 3f, root.weights[1], 0.02f)
    }

    private fun weights(tree: LayoutNode): String =
        tree.splits().joinToString(";") { s -> s.weights.joinToString(",") { "%.2f".format(it) } }
}

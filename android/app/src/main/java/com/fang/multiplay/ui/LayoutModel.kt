package com.fang.multiplay.ui

import kotlin.math.max
import kotlin.math.min

enum class SplitOrientation { HORIZONTAL, VERTICAL }

sealed class LayoutNode {
    class Leaf(val paneId: Int) : LayoutNode()

    class Split(
        val orientation: SplitOrientation,
        val children: MutableList<LayoutNode>,
        val weights: MutableList<Float>
    ) : LayoutNode()

    fun leaves(): List<Leaf> = when (this) {
        is Leaf -> listOf(this)
        is Split -> children.flatMap { it.leaves() }
    }

    fun splits(): List<Split> = when (this) {
        is Leaf -> emptyList()
        is Split -> listOf(this) + children.flatMap { it.splits() }
    }

    fun copy(): LayoutNode = when (this) {
        is Leaf -> Leaf(paneId)
        is Split -> Split(orientation, children.map { it.copy() }.toMutableList(), weights.toMutableList())
    }

    fun describe(): String = when (this) {
        is Leaf -> "L$paneId"
        is Split -> (if (orientation == SplitOrientation.HORIZONTAL) "H(" else "V(") +
            children.joinToString(",") { it.describe() } + ")"
    }
}

enum class LayoutPreset(val label: String, val expectedCount: Int) {
    AUTO("自动布局", 0),
    SINGLE("单画面", 1),
    COLS_2("左右 2 分屏", 2),
    ROWS_2("上下 2 分屏", 2),
    COLS_3("三列", 3),
    ROWS_3("三行", 3),
    TOP1_BOTTOM2("上 1 下 2", 3),
    TOP2_BOTTOM1("上 2 下 1", 3),
    LEFT1_RIGHT2("左 1 右 2", 3),
    LEFT2_RIGHT1("左 2 右 1", 3),
    GRID_2X2("2×2 四宫格", 4),
    MAIN_3("1 大 3 小（左大右三）", 4),
    TOP1_BOTTOM3("上 1 下 3", 4),
    TOP3_BOTTOM1("上 3 下 1", 4),
    LEFT1_RIGHT3("左 1 右 3", 4),
    LEFT3_RIGHT1("左 3 右 1", 4),
    TOP2_BOTTOM3("上 2 下 3", 5),
    TOP3_BOTTOM2("上 3 下 2", 5),
    LEFT2_RIGHT3("左 2 右 3", 5),
    LEFT3_RIGHT2("左 3 右 2", 5),
    MAIN_4("1 大 4 小（左大右四）", 5),
    GRID_2X3("2 列 × 3 行", 6),
    GRID_3X2("3 列 × 2 行", 6),
    MAIN_5("1 大 5 小（左大右五）", 6),
    GRID_2X4("2 列 × 4 行", 8),
    GRID_4X2("4 列 × 2 行", 8),
    GRID_3X3("3×3 九宫格", 9),
    MAIN_8("1 大 8 小（左大右八）", 9);

    companion object {
        fun forCount(n: Int): List<LayoutPreset> = values().filter { it == AUTO || it.expectedCount == n }
    }
}

object LayoutEngine {
    const val DEFAULT_ASPECT = 16f / 9f

    private sealed class TNode
    private class TLeaf(val index: Int) : TNode()
    private class TSplit(val orientation: SplitOrientation, val children: List<TNode>) : TNode()

    fun auto(
        paneIds: List<Int>,
        aspects: Map<Int, Float>,
        width: Float,
        height: Float,
        dividerPx: Float
    ): LayoutNode {
        if (paneIds.isEmpty()) return LayoutNode.Leaf(0)
        if (paneIds.size == 1) return LayoutNode.Leaf(paneIds[0])
        var best: LayoutNode? = null
        var bestScore = -1.0
        for (tpl in candidates(paneIds.size)) {
            val tree = instantiate(tpl, paneIds)
            assignWeights(tree, aspects, width, height, dividerPx)
            val sc = score(tree, aspects, width, height, dividerPx)
            if (sc > bestScore + 1e-6) {
                bestScore = sc
                best = tree
            }
        }
        return best ?: LayoutNode.Leaf(paneIds[0])
    }

    fun build(
        preset: LayoutPreset,
        paneIds: List<Int>,
        aspects: Map<Int, Float>,
        width: Float,
        height: Float,
        dividerPx: Float
    ): LayoutNode {
        if (paneIds.isEmpty()) return LayoutNode.Leaf(0)
        if (preset == LayoutPreset.AUTO || preset.expectedCount != paneIds.size) {
            return auto(paneIds, aspects, width, height, dividerPx)
        }
        val ids = paneIds
        val tree: LayoutNode = when (preset) {
            LayoutPreset.SINGLE -> LayoutNode.Leaf(ids[0])
            LayoutPreset.COLS_2 -> split(SplitOrientation.HORIZONTAL, ids)
            LayoutPreset.ROWS_2 -> split(SplitOrientation.VERTICAL, ids)
            LayoutPreset.COLS_3 -> split(SplitOrientation.HORIZONTAL, ids)
            LayoutPreset.ROWS_3 -> split(SplitOrientation.VERTICAL, ids)
            LayoutPreset.TOP1_BOTTOM2 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.HORIZONTAL, ids.drop(1)))
            )
            LayoutPreset.TOP2_BOTTOM1 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(split(SplitOrientation.HORIZONTAL, ids.take(2)), LayoutNode.Leaf(ids[2]))
            )
            LayoutPreset.LEFT1_RIGHT2 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.LEFT2_RIGHT1 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(split(SplitOrientation.VERTICAL, ids.take(2)), LayoutNode.Leaf(ids[2]))
            )
            LayoutPreset.GRID_2X2 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(
                    split(SplitOrientation.HORIZONTAL, ids.take(2)),
                    split(SplitOrientation.HORIZONTAL, ids.drop(2))
                )
            )
            LayoutPreset.MAIN_3 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.GRID_2X3 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(
                    split(SplitOrientation.HORIZONTAL, ids.take(2)),
                    split(SplitOrientation.HORIZONTAL, ids.subList(2, 4)),
                    split(SplitOrientation.HORIZONTAL, ids.subList(4, 6))
                )
            )
            LayoutPreset.GRID_3X2 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(
                    split(SplitOrientation.HORIZONTAL, ids.take(3)),
                    split(SplitOrientation.HORIZONTAL, ids.drop(3))
                )
            )
            LayoutPreset.GRID_3X3 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(
                    split(SplitOrientation.HORIZONTAL, ids.subList(0, 3)),
                    split(SplitOrientation.HORIZONTAL, ids.subList(3, 6)),
                    split(SplitOrientation.HORIZONTAL, ids.subList(6, 9))
                )
            )
            LayoutPreset.TOP1_BOTTOM3 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.HORIZONTAL, ids.drop(1)))
            )
            LayoutPreset.TOP3_BOTTOM1 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(split(SplitOrientation.HORIZONTAL, ids.take(3)), LayoutNode.Leaf(ids[3]))
            )
            LayoutPreset.LEFT1_RIGHT3 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.LEFT3_RIGHT1 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(split(SplitOrientation.VERTICAL, ids.take(3)), LayoutNode.Leaf(ids[3]))
            )
            LayoutPreset.TOP2_BOTTOM3 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(split(SplitOrientation.HORIZONTAL, ids.take(2)), split(SplitOrientation.HORIZONTAL, ids.drop(2)))
            )
            LayoutPreset.TOP3_BOTTOM2 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(split(SplitOrientation.HORIZONTAL, ids.take(3)), split(SplitOrientation.HORIZONTAL, ids.drop(3)))
            )
            LayoutPreset.LEFT2_RIGHT3 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(split(SplitOrientation.VERTICAL, ids.take(2)), split(SplitOrientation.VERTICAL, ids.drop(2)))
            )
            LayoutPreset.LEFT3_RIGHT2 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(split(SplitOrientation.VERTICAL, ids.take(3)), split(SplitOrientation.VERTICAL, ids.drop(3)))
            )
            LayoutPreset.MAIN_4 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.MAIN_5 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.GRID_2X4 -> splitNodes(
                SplitOrientation.VERTICAL,
                (0 until 4).map { split(SplitOrientation.HORIZONTAL, ids.subList(it * 2, it * 2 + 2)) }
            )
            LayoutPreset.GRID_4X2 -> splitNodes(
                SplitOrientation.VERTICAL,
                listOf(split(SplitOrientation.HORIZONTAL, ids.take(4)), split(SplitOrientation.HORIZONTAL, ids.drop(4)))
            )
            LayoutPreset.MAIN_8 -> splitNodes(
                SplitOrientation.HORIZONTAL,
                listOf(LayoutNode.Leaf(ids[0]), split(SplitOrientation.VERTICAL, ids.drop(1)))
            )
            LayoutPreset.AUTO -> auto(paneIds, aspects, width, height, dividerPx)
        }
        assignWeights(tree, aspects, width, height, dividerPx)
        return tree
    }

    private fun split(orientation: SplitOrientation, ids: List<Int>): LayoutNode.Split =
        LayoutNode.Split(
            orientation,
            ids.map { LayoutNode.Leaf(it) as LayoutNode }.toMutableList(),
            MutableList(ids.size) { 1f / ids.size }
        )

    private fun splitNodes(orientation: SplitOrientation, nodes: List<LayoutNode>): LayoutNode.Split =
        LayoutNode.Split(
            orientation,
            nodes.toMutableList(),
            MutableList(nodes.size) { 1f / nodes.size }
        )

    fun assignWeights(
        tree: LayoutNode,
        aspects: Map<Int, Float>,
        width: Float,
        height: Float,
        dividerPx: Float
    ) {
        if (tree !is LayoutNode.Split) return
        val n = tree.children.size
        val horizontal = tree.orientation == SplitOrientation.HORIZONTAL
        val cross = if (horizontal) height else width
        val desired = FloatArray(n) { desiredExtent(tree.children[it], tree.orientation, cross, aspects) }
        val sum = desired.sum()
        if (sum > 0f) {
            for (i in 0 until n) tree.weights[i] = max(0.02f, desired[i] / sum)
            val s2 = tree.weights.sum()
            for (i in 0 until n) tree.weights[i] = tree.weights[i] / s2
        } else {
            for (i in 0 until n) tree.weights[i] = 1f / n
        }
        val avail = (if (horizontal) width else height) - dividerPx * (n - 1)
        for (i in 0 until n) {
            val ext = max(1f, avail * tree.weights[i])
            val cw = if (horizontal) ext else width
            val ch = if (horizontal) height else ext
            assignWeights(tree.children[i], aspects, cw, ch, dividerPx)
        }
    }

    private fun desiredExtent(
        node: LayoutNode,
        orientation: SplitOrientation,
        cross: Float,
        aspects: Map<Int, Float>
    ): Float = when (node) {
        is LayoutNode.Leaf -> {
            val a = aspects[node.paneId] ?: DEFAULT_ASPECT
            if (orientation == SplitOrientation.HORIZONTAL) cross * a else cross / a
        }
        is LayoutNode.Split -> {
            if (node.orientation == orientation) {
                var s = 0f
                for (c in node.children) s += desiredExtent(c, orientation, cross, aspects)
                s
            } else {
                val k = node.children.size
                val subCross = cross / k
                var m = 0f
                for (c in node.children) m = max(m, desiredExtent(c, orientation, subCross, aspects))
                m
            }
        }
    }

    fun score(
        tree: LayoutNode,
        aspects: Map<Int, Float>,
        width: Float,
        height: Float,
        dividerPx: Float
    ): Double = when (tree) {
        is LayoutNode.Leaf -> {
            val a = aspects[tree.paneId] ?: DEFAULT_ASPECT
            val vw = min(width, height * a)
            val vh = min(height, width / a)
            (vw * vh).toDouble()
        }
        is LayoutNode.Split -> {
            val n = tree.children.size
            val horizontal = tree.orientation == SplitOrientation.HORIZONTAL
            val avail = (if (horizontal) width else height) - dividerPx * (n - 1)
            var s = 0.0
            for (i in 0 until n) {
                val ext = max(1f, avail * tree.weights[i])
                val cw = if (horizontal) ext else width
                val ch = if (horizontal) height else ext
                s += score(tree.children[i], aspects, cw, ch, dividerPx)
            }
            s
        }
    }

    private fun candidates(n: Int): List<TNode> {
        val out = LinkedHashMap<String, TNode>()
        fun add(node: TNode) {
            out.putIfAbsent(key(node), node)
        }
        if (n == 1) {
            add(TLeaf(0))
            return out.values.toList()
        }
        add(TSplit(SplitOrientation.HORIZONTAL, (0 until n).map { TLeaf(it) }))
        add(TSplit(SplitOrientation.VERTICAL, (0 until n).map { TLeaf(it) }))
        for (rows in 2..minOf(3, n)) {
            for (cols in 2..minOf(4, n)) {
                if (rows * cols < n) continue
                if (rows * cols > n + 2) continue
                add(grid(rows, cols, n))
            }
        }
        for (rest in listOf(
            TSplit(SplitOrientation.VERTICAL, (1 until n).map { TLeaf(it) }),
            TSplit(SplitOrientation.HORIZONTAL, (1 until n).map { TLeaf(it) })
        )) {
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), rest)))
            add(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), rest)))
        }
        if (n == 3) {
            add(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(1), TLeaf(2))))))
            add(TSplit(SplitOrientation.VERTICAL, listOf(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), TLeaf(1))), TLeaf(2))))
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(1), TLeaf(2))))))
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), TLeaf(1))), TLeaf(2))))
        }
        if (n == 4) {
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(1), TLeaf(2), TLeaf(3))))))
            add(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(1), TLeaf(2), TLeaf(3))))))
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), TLeaf(1), TLeaf(2))), TLeaf(3))))
            add(TSplit(SplitOrientation.VERTICAL, listOf(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), TLeaf(1), TLeaf(2))), TLeaf(3))))
        }
        if (n == 5) {
            add(TSplit(SplitOrientation.HORIZONTAL, listOf(TLeaf(0), TSplit(SplitOrientation.VERTICAL, (1 until 5).map { TLeaf(it) }))))
            add(TSplit(SplitOrientation.VERTICAL, listOf(TLeaf(0), TSplit(SplitOrientation.HORIZONTAL, (1 until 5).map { TLeaf(it) }))))
        }
        return out.values.toList()
    }

    private fun grid(rows: Int, cols: Int, n: Int): TNode {
        val rowNodes = ArrayList<TNode>()
        var idx = 0
        for (r in 0 until rows) {
            val cells = ArrayList<TNode>()
            for (c in 0 until cols) {
                if (idx < n) {
                    cells.add(TLeaf(idx))
                    idx++
                }
            }
            if (cells.size == 1) rowNodes.add(cells[0])
            else if (cells.size > 1) rowNodes.add(TSplit(SplitOrientation.HORIZONTAL, cells))
        }
        return if (rowNodes.size == 1) rowNodes[0] else TSplit(SplitOrientation.VERTICAL, rowNodes)
    }

    private fun key(node: TNode): String = when (node) {
        is TLeaf -> "L${node.index}"
        is TSplit -> (if (node.orientation == SplitOrientation.HORIZONTAL) "H(" else "V(") +
            node.children.joinToString(",") { key(it) } + ")"
    }

    private fun instantiate(tpl: TNode, paneIds: List<Int>): LayoutNode = when (tpl) {
        is TLeaf -> LayoutNode.Leaf(paneIds[tpl.index])
        is TSplit -> LayoutNode.Split(
            tpl.orientation,
            tpl.children.map { instantiate(it, paneIds) }.toMutableList(),
            MutableList(tpl.children.size) { 1f / tpl.children.size }
        )
    }
}

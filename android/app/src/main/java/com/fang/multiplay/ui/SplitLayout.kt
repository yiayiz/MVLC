package com.fang.multiplay.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Rect
import android.graphics.RectF
import android.util.AttributeSet
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import kotlin.math.max

class SplitLayout @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null
) : ViewGroup(context, attrs) {

    var tree: LayoutNode? = null
        private set

    private val paneViews = HashMap<Int, View>()
    private val dividerViews = ArrayList<DividerView>()
    private val rects = HashMap<View, Rect>()
    private val dividerRects = HashMap<View, Rect>()
    private val splitRects = HashMap<LayoutNode.Split, Rect>()

    var focusedPaneId: Int? = null
        set(value) {
            if (field != value) {
                field = value
                requestLayout()
            }
        }

    val dividerSize: Int = dpPx(14f)
    var minPaneSize: Int = dpPx(56f)
    var onWeightsChanged: (() -> Unit)? = null
    var onDividerDragStart: (() -> Unit)? = null
    var onDividerDragEnd: (() -> Unit)? = null

    private val handlePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#66FFFFFF")
        style = Paint.Style.FILL
    }
    private val handleActivePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#FF4F9DFF")
        style = Paint.Style.FILL
    }
    private val linePaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.parseColor("#1AFFFFFF")
        style = Paint.Style.FILL
    }
    private val handleRect = RectF()

    fun setTree(newTree: LayoutNode?, views: Map<Int, View>) {
        val old = tree
        val sameStructure = newTree != null && old != null &&
            newTree.describe() == old.describe() && paneViews.keys == views.keys
        tree = newTree
        paneViews.clear()
        paneViews.putAll(views)
        if (sameStructure) {
            val oldSplits = old.splits()
            val newSplits = newTree.splits()
            for (d in dividerViews) {
                val idx = oldSplits.indexOfFirst { it === d.split }
                if (idx >= 0 && idx < newSplits.size) d.split = newSplits[idx]
            }
            requestLayout()
            return
        }
        removeAllViews()
        dividerViews.clear()
        if (newTree != null) {
            for (leaf in newTree.leaves()) {
                val v = paneViews[leaf.paneId] ?: continue
                (v.parent as? ViewGroup)?.removeView(v)
                addView(v)
            }
            for (split in newTree.splits()) {
                for (i in 0 until split.children.size - 1) {
                    val d = DividerView(context, split, i)
                    dividerViews.add(d)
                    addView(d)
                }
            }
        }
        requestLayout()
    }

    fun paneView(paneId: Int): View? = paneViews[paneId]

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        val w = MeasureSpec.getSize(widthMeasureSpec)
        val h = MeasureSpec.getSize(heightMeasureSpec)
        rects.clear()
        dividerRects.clear()
        splitRects.clear()
        val root = tree
        if (root != null) {
            val focus = focusedPaneId
            if (focus != null) {
                val v = paneViews[focus]
                if (v != null) rects[v] = Rect(0, 0, w, h)
            } else {
                computeRects(root, 0, 0, w, h)
            }
        }
        for (i in 0 until childCount) {
            val child = getChildAt(i)
            val rect = rects[child] ?: dividerRects[child] ?: Rect(0, 0, 0, 0)
            child.measure(
                MeasureSpec.makeMeasureSpec(max(0, rect.width()), MeasureSpec.EXACTLY),
                MeasureSpec.makeMeasureSpec(max(0, rect.height()), MeasureSpec.EXACTLY)
            )
        }
        setMeasuredDimension(w, h)
    }

    override fun onLayout(changed: Boolean, l: Int, t: Int, r: Int, b: Int) {
        for (i in 0 until childCount) {
            val child = getChildAt(i)
            val rect = rects[child] ?: dividerRects[child] ?: Rect(0, 0, 0, 0)
            child.layout(rect.left, rect.top, rect.right, rect.bottom)
        }
    }

    private fun computeRects(node: LayoutNode, l: Int, t: Int, r: Int, b: Int) {
        when (node) {
            is LayoutNode.Leaf -> {
                val v = paneViews[node.paneId] ?: return
                rects[v] = Rect(l, t, r, b)
            }
            is LayoutNode.Split -> {
                splitRects[node] = Rect(l, t, r, b)
                val n = node.children.size
                if (n == 0) return
                val horizontal = node.orientation == SplitOrientation.HORIZONTAL
                val total = node.weights.sum().let { if (it > 0f) it else n.toFloat() }
                val avail = ((if (horizontal) r - l else b - t) - dividerSize * (n - 1)).coerceAtLeast(1)
                var pos = if (horizontal) l else t
                for (i in 0 until n) {
                    val ext = if (i == n - 1) {
                        (if (horizontal) r else b) - pos
                    } else {
                        max(1, (avail * node.weights[i] / total).toInt())
                    }
                    val cl = if (horizontal) pos else l
                    val ct = if (horizontal) t else pos
                    val cr = if (horizontal) pos + ext else r
                    val cb = if (horizontal) b else pos + ext
                    computeRects(node.children[i], cl, ct, cr, cb)
                    pos += ext
                    if (i < n - 1) {
                        val dl = if (horizontal) pos else l
                        val dt = if (horizontal) t else pos
                        val dr = if (horizontal) pos + dividerSize else r
                        val db = if (horizontal) b else pos + dividerSize
                        val dv = dividerViews.firstOrNull { it.split === node && it.index == i }
                        if (dv != null) dividerRects[dv] = Rect(dl, dt, dr, db)
                        pos += dividerSize
                    }
                }
            }
        }
    }

    private fun dpPx(v: Float): Int = (v * resources.displayMetrics.density + 0.5f).toInt()

    @SuppressLint("ClickableViewAccessibility")
    inner class DividerView(
        context: Context,
        var split: LayoutNode.Split,
        val index: Int
    ) : View(context) {

        private var dragging = false
        private var startX = 0f
        private var startY = 0f
        private var startW1 = 0f
        private var startW2 = 0f
        private var pxPerWeight = 1f
        private var lastDownTime = 0L

        init {
            isClickable = true
            setBackgroundColor(Color.TRANSPARENT)
        }

        override fun onTouchEvent(event: MotionEvent): Boolean {
            when (event.actionMasked) {
                MotionEvent.ACTION_DOWN -> {
                    val now = System.currentTimeMillis()
                    if (now - lastDownTime < 280) {
                        lastDownTime = 0L
                        resetSplit()
                        return true
                    }
                    lastDownTime = now
                    val rect = splitRects[split] ?: return false
                    val horizontal = split.orientation == SplitOrientation.HORIZONTAL
                    val n = split.children.size
                    val total = split.weights.sum().let { if (it > 0f) it else n.toFloat() }
                    val avail = ((if (horizontal) rect.width() else rect.height()) - dividerSize * (n - 1)).coerceAtLeast(1)
                    pxPerWeight = avail / total
                    startX = event.rawX
                    startY = event.rawY
                    startW1 = split.weights[index]
                    startW2 = split.weights[index + 1]
                    dragging = true
                    onDividerDragStart?.invoke()
                    invalidate()
                    return true
                }
                MotionEvent.ACTION_MOVE -> {
                    if (!dragging) return false
                    val delta = if (split.orientation == SplitOrientation.HORIZONTAL) {
                        event.rawX - startX
                    } else {
                        event.rawY - startY
                    }
                    val dw = delta / pxPerWeight
                    val minW = (minPaneSize / pxPerWeight).coerceAtMost((startW1 + startW2) / 2f)
                    val sum = startW1 + startW2
                    val w1 = (startW1 + dw).coerceIn(minW, sum - minW)
                    split.weights[index] = w1
                    split.weights[index + 1] = sum - w1
                    requestLayout()
                    invalidate()
                    return true
                }
                MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                    if (dragging) {
                        dragging = false
                        invalidate()
                        onWeightsChanged?.invoke()
                        onDividerDragEnd?.invoke()
                    }
                    return true
                }
            }
            return super.onTouchEvent(event)
        }

        private fun resetSplit() {
            val n = split.children.size
            for (i in 0 until n) split.weights[i] = 1f / n
            requestLayout()
            onWeightsChanged?.invoke()
        }

        override fun onDraw(canvas: Canvas) {
            super.onDraw(canvas)
            val w = width.toFloat()
            val h = height.toFloat()
            val horizontal = split.orientation == SplitOrientation.HORIZONTAL
            val paint = if (dragging) handleActivePaint else handlePaint
            if (horizontal) {
                canvas.drawRect(w / 2f - dpPx(0.5f), 0f, w / 2f + dpPx(0.5f), h, linePaint)
                val barW = dpPx(3f).toFloat()
                val barH = minOf(h * 0.32f, dpPx(56f).toFloat()).coerceAtLeast(dpPx(24f).toFloat())
                handleRect.set(w / 2f - barW / 2f, h / 2f - barH / 2f, w / 2f + barW / 2f, h / 2f + barH / 2f)
                canvas.drawRoundRect(handleRect, barW, barW, paint)
            } else {
                canvas.drawRect(0f, h / 2f - dpPx(0.5f), w, h / 2f + dpPx(0.5f), linePaint)
                val barH = dpPx(3f).toFloat()
                val barW = minOf(w * 0.32f, dpPx(56f).toFloat()).coerceAtLeast(dpPx(24f).toFloat())
                handleRect.set(w / 2f - barW / 2f, h / 2f - barH / 2f, w / 2f + barW / 2f, h / 2f + barH / 2f)
                canvas.drawRoundRect(handleRect, barH, barH, paint)
            }
        }
    }
}

package com.fang.multiplay.ui

import org.json.JSONArray
import org.json.JSONObject

object LayoutCodec {

    fun encode(tree: LayoutNode): String {
        val index = HashMap<Int, Int>()
        tree.leaves().forEachIndexed { i, leaf -> index[leaf.paneId] = i }
        return encodeNode(tree, index).toString()
    }

    private fun encodeNode(node: LayoutNode, index: Map<Int, Int>): JSONObject = when (node) {
        is LayoutNode.Leaf -> JSONObject().put("l", index[node.paneId] ?: 0)
        is LayoutNode.Split -> JSONObject().apply {
            put("o", if (node.orientation == SplitOrientation.HORIZONTAL) "H" else "V")
            put("w", JSONArray().apply { node.weights.forEach { put(it.toDouble()) } })
            put("c", JSONArray().apply { node.children.forEach { put(encodeNode(it, index)) } })
        }
    }

    fun decode(json: String, paneIds: List<Int>): LayoutNode? {
        return try {
            val node = decodeNode(JSONObject(json), paneIds)
            if (node.leaves().size == paneIds.size) node else null
        } catch (_: Exception) {
            null
        }
    }

    private fun decodeNode(o: JSONObject, paneIds: List<Int>): LayoutNode {
        if (o.has("l")) {
            val idx = o.optInt("l", 0)
            return LayoutNode.Leaf(paneIds.getOrElse(idx) { paneIds.last() })
        }
        val orientation = if (o.optString("o") == "H") SplitOrientation.HORIZONTAL else SplitOrientation.VERTICAL
        val childrenArr = o.optJSONArray("c") ?: JSONArray()
        val weightsArr = o.optJSONArray("w")
        val children = ArrayList<LayoutNode>()
        val weights = ArrayList<Float>()
        for (i in 0 until childrenArr.length()) {
            children.add(decodeNode(childrenArr.getJSONObject(i), paneIds))
            weights.add(weightsArr?.optDouble(i, 1.0)?.toFloat() ?: 1f)
        }
        val sum = weights.sum()
        if (sum > 0f) {
            for (i in weights.indices) weights[i] = weights[i] / sum
        }
        return LayoutNode.Split(orientation, children, weights)
    }
}

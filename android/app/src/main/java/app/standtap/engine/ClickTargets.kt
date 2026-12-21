package app.standtap.engine

import kotlin.math.abs
import kotlin.math.max

/** Screen rectangle in pixels, matching AccessibilityNodeInfo bounds. */
data class TargetBox(val left: Int, val top: Int, val right: Int, val bottom: Int) {
    val width: Int get() = (right - left).coerceAtLeast(0)
    val height: Int get() = (bottom - top).coerceAtLeast(0)
    val area: Long get() = width.toLong() * height.toLong()

    fun contains(x: Int, y: Int): Boolean {
        return width > 0 && height > 0 && x >= left && x < right && y >= top && y < bottom
    }

    fun closeTo(other: TargetBox, slack: Int): Boolean {
        return abs(left - other.left) <= slack &&
            abs(top - other.top) <= slack &&
            abs(right - other.right) <= slack &&
            abs(bottom - other.bottom) <= slack
    }
}

/** Snapshot of one accessibility node; text is deliberately not part of identity. */
data class TargetNode(
    val path: List<Int>,
    val packageName: String?,
    val viewId: String?,
    val className: String?,
    val box: TargetBox,
    val clickable: Boolean,
    val enabled: Boolean,
    val visible: Boolean,
    val supportsClick: Boolean
)

/**
 * The control a dot is bound to. A unique view id is the strongest identity;
 * otherwise the tree path plus bounds are used. Text/label is never used,
 * because a counter button may change its label after the first click.
 */
data class ClickTarget(
    val packageName: String?,
    val viewId: String?,
    val className: String?,
    val path: List<Int>,
    val box: TargetBox,
    val pointX: Int,
    val pointY: Int
)

enum class TargetFailure {
    UNBOUND,
    MISSING,
    AMBIGUOUS,
    NOT_CLICKABLE,
    PAGE_CHANGED,
    REJECTED
}

sealed class TargetCheck {
    data class Ok(val node: TargetNode) : TargetCheck()
    data class Failed(val reason: TargetFailure) : TargetCheck()
}

object ClickTargets {
    /**
     * Finds the clickable control under a dot. Starts at the smallest node that
     * contains the point and walks up to the first clickable ancestor.
     */
    fun pick(nodes: List<TargetNode>, x: Int, y: Int): TargetNode? {
        val byPath = HashMap<List<Int>, TargetNode>(nodes.size)
        for (node in nodes) byPath[node.path] = node
        val hit = nodes.asSequence()
            .filter { it.visible && it.box.contains(x, y) }
            .minWithOrNull(compareBy<TargetNode>({ it.box.area }, { -it.path.size }))
            ?: return null

        var current: TargetNode? = hit
        while (current != null) {
            if (current.clickable) {
                return if (current.enabled && current.supportsClick) current else null
            }
            if (current.path.isEmpty()) break
            current = byPath[current.path.dropLast(1)]
        }
        return null
    }

    fun targetOf(node: TargetNode, pointX: Int, pointY: Int): ClickTarget {
        return ClickTarget(
            packageName = node.packageName,
            viewId = node.viewId?.takeIf { it.isNotEmpty() },
            className = node.className,
            path = node.path.toList(),
            box = node.box,
            pointX = pointX,
            pointY = pointY
        )
    }

    /**
     * Re-finds the bound control in a fresh tree. Any ambiguity or visible
     * change fails; this never picks a nearby guess and never falls back to a
     * coordinate gesture.
     */
    fun check(nodes: List<TargetNode>, target: ClickTarget, x: Int, y: Int): TargetCheck {
        val pool = nodes.filter { it.visible && it.packageName == target.packageName }
        if (pool.isEmpty()) return TargetCheck.Failed(TargetFailure.PAGE_CHANGED)

        val matches: List<TargetNode>
        if (!target.viewId.isNullOrEmpty()) {
            matches = pool.filter { it.viewId == target.viewId && it.className == target.className }
        } else {
            val slack = slackFor(target.box)
            matches = pool.filter {
                it.className == target.className && it.box.closeTo(target.box, slack)
            }
        }
        if (matches.isEmpty()) return TargetCheck.Failed(TargetFailure.MISSING)
        val samePath = matches.filter { it.path == target.path }
        val node = when {
            samePath.size == 1 -> samePath[0]
            matches.size == 1 -> matches[0]
            else -> return TargetCheck.Failed(TargetFailure.AMBIGUOUS)
        }
        if (!node.clickable || !node.enabled || !node.supportsClick) {
            return TargetCheck.Failed(TargetFailure.NOT_CLICKABLE)
        }
        val slack = slackFor(target.box)
        if (!node.box.contains(x, y)) return TargetCheck.Failed(TargetFailure.PAGE_CHANGED)
        if (!node.box.closeTo(target.box, slack)) return TargetCheck.Failed(TargetFailure.PAGE_CHANGED)
        return TargetCheck.Ok(node)
    }

    private fun slackFor(box: TargetBox): Int {
        return max(20, max(box.width, box.height) / 8)
    }
}

package app.standtap.engine

import kotlin.math.max
import kotlin.math.min

data class Box(var x: Float, var y: Float, var w: Float, var h: Float) {
    fun copyBox(): Box = Box(x, y, w, h)
}

data class Screen(val w: Float, val h: Float)

object SwipeMath {
fun initialBox(screen: Screen, density: Float): Box {
    val margin = 8f * density
    val minBox = 120f * density
    val maxW = max(minBox, screen.w - margin * 2f)
    val maxH = max(minBox, screen.h - margin * 2f)
    var w = screen.w * 0.4f
    var h = screen.h * 0.3f
    if (w < 240f * density) w = min(maxW, 240f * density)
    if (h < 200f * density) h = min(maxH, 220f * density)
    w = w.coerceIn(min(minBox, maxW), maxW)
    h = h.coerceIn(min(minBox, maxH), maxH)
    return Box(
        x = (screen.w - w) / 2f,
        y = (screen.h - h) / 2f,
        w = w,
        h = h
    )
}

fun moveBox(base: Box, dx: Float, dy: Float, screen: Screen, margin: Float): Box {
    val x = (base.x + dx).coerceIn(margin, max(margin, screen.w - base.w - margin))
    val y = (base.y + dy).coerceIn(margin, max(margin, screen.h - base.h - margin))
    return Box(x, y, base.w, base.h)
}

fun resizeBox(base: Box, edge: String, dx: Float, dy: Float, screen: Screen, minBox: Float, margin: Float): Box {
    val maxW = max(minBox, screen.w - margin * 2f)
    val maxH = max(minBox, screen.h - margin * 2f)
    var left = base.x
    var top = base.y
    var w = base.w
    var h = base.h
    val west = edge == "w" || edge == "nw" || edge == "sw"
    val east = edge == "e" || edge == "ne" || edge == "se"
    val north = edge == "n" || edge == "nw" || edge == "ne"
    val south = edge == "s" || edge == "sw" || edge == "se"
    if (east) w = (base.w + dx).coerceIn(minBox, maxW)
    if (west) {
        w = (base.w - dx).coerceIn(minBox, maxW)
        left = base.x + base.w - w
    }
    if (south) h = (base.h + dy).coerceIn(minBox, maxH)
    if (north) {
        h = (base.h - dy).coerceIn(minBox, maxH)
        top = base.y + base.h - h
    }
    if (left < margin) left = margin
    if (top < margin) top = margin
    if (left + w > screen.w - margin) {
        if (west) left = screen.w - margin - w
        else w = max(minBox, screen.w - margin - left)
    }
    if (top + h > screen.h - margin) {
        if (north) top = screen.h - margin - h
        else h = max(minBox, screen.h - margin - top)
    }
    if (left < margin) left = margin
    if (top < margin) top = margin
    return Box(left, top, w, h)
}

/** Which edge or corner a local point hits. Null means the interior. */
fun hitEdge(x: Float, y: Float, w: Float, h: Float, edge: Float, corner: Float): String? {
    if (w <= 0f || h <= 0f) return null
    if (x < corner && y < corner) return "nw"
    if (x > w - corner && y < corner) return "ne"
    if (x < corner && y > h - corner) return "sw"
    if (x > w - corner && y > h - corner) return "se"
    if (y < edge && x > corner && x < w - corner) return "n"
    if (y > h - edge && x > corner && x < w - corner) return "s"
    if (x < edge && y > corner && y < h - corner) return "w"
    if (x > w - edge && y > corner && y < h - corner) return "e"
    return null
}

/** Same rectangle the glass box draws and the touch window uses. 40dp matches the prototype; compact boxes use 8dp. */
fun startButtonRect(boxW: Float, boxH: Float, density: Float): FloatArray {
    val compact = boxW < 260f * density || boxH < 210f * density
    val inset = (if (compact) 8f else 40f) * density
    val size = (if (compact) 48f else 64f) * density
    return floatArrayOf(boxW - inset - size, boxH - inset - size, size)
}
}

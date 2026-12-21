package app.standtap.engine

data class XY(val x: Float, val y: Float)

data class PlanPoint(val x: Float, val y: Float, val tMs: Long)

data class PlanStroke(
    val points: List<XY>,
    val startMs: Long,
    val durationMs: Long,
    val willContinue: Boolean
)

/**
 * Splits a recorded path into at most [maxStrokes] continued strokes.
 * One dispatchGesture is still one gesture; strokes only preserve slow and fast parts.
 */
fun planGesture(points: List<PlanPoint>, maxStrokes: Int, maxDurationMs: Long): List<PlanStroke> {
    if (points.size < 2 || maxStrokes < 1) return emptyList()
    val shifted = normalizeTimes(points, maxDurationMs.coerceAtLeast(20L))
    val pieces = (shifted.size - 1).coerceAtMost(maxStrokes).coerceAtLeast(1)
    val index = splitIndices(shifted.size, pieces)
    val out = ArrayList<PlanStroke>(pieces)
    var cursor = 0L
    for (i in 0 until pieces) {
        val a = index[i]
        val b = index[i + 1]
        val slice = ArrayList<XY>(b - a + 1)
        for (k in a..b) slice.add(XY(shifted[k].x, shifted[k].y))
        val dur = (shifted[b].tMs - shifted[a].tMs).coerceAtLeast(1L)
        out.add(PlanStroke(slice, cursor, dur, willContinue = i != pieces - 1))
        cursor += dur
    }
    return out
}

internal fun splitIndices(pointCount: Int, pieces: Int): IntArray {
    val idx = IntArray(pieces + 1)
    idx[0] = 0
    idx[pieces] = pointCount - 1
    if (pieces == 1) return idx
    val used = HashSet<Int>()
    used.add(0)
    used.add(pointCount - 1)
    for (i in 1 until pieces) {
        var at = (i.toDouble() * (pointCount - 1) / pieces).toInt()
        if (at <= 0) at = 1
        if (at >= pointCount - 1) at = pointCount - 2
        var guard = 0
        while (at in used && guard < pointCount) {
            at++
            if (at >= pointCount - 1) at = 1
            guard++
        }
        used.add(at)
        idx[i] = at
    }
    idx.sort()
    for (i in 1 until idx.size) {
        if (idx[i] <= idx[i - 1]) idx[i] = idx[i - 1] + 1
    }
    idx[idx.lastIndex] = pointCount - 1
    return idx
}

private fun normalizeTimes(points: List<PlanPoint>, maxDurationMs: Long): List<PlanPoint> {
    val t0 = points.first().tMs
    var shifted = points.map { it.copy(tMs = (it.tMs - t0).coerceAtLeast(0L)) }
    var total = shifted.last().tMs
    if (total < 20L) {
        if (total <= 0L) {
            val step = 20.0 / (shifted.size - 1).coerceAtLeast(1)
            shifted = shifted.mapIndexed { i, p -> p.copy(tMs = (i * step).toLong()) }
        } else {
            val scale = 20.0 / total.toDouble()
            shifted = shifted.map { it.copy(tMs = (it.tMs * scale).toLong()) }
        }
        total = shifted.last().tMs.coerceAtLeast(20L)
        shifted = shifted.dropLast(1) + shifted.last().copy(tMs = total)
    }
    if (shifted.last().tMs > maxDurationMs) {
        val scale = maxDurationMs.toDouble() / shifted.last().tMs.toDouble()
        shifted = shifted.map { it.copy(tMs = (it.tMs * scale).toLong()) }
        shifted = shifted.dropLast(1) + shifted.last().copy(tMs = maxDurationMs)
    }
    return shifted
}

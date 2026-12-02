package app.standtap.engine

import java.util.Locale
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.round

/**
 * Click timing and swipe timing are different settings and are parsed apart.
 * Secondary-dot delay: 0.1 step, default 1, range 0.1–999.
 * Main-dot interval: from 0.1, default 1.0, suggested cap 60.
 */
object TimeValues {
    const val INTERVAL_MIN = 0.1
    const val INTERVAL_MAX = 60.0
    const val INTERVAL_DEFAULT = 1.0
    const val DELAY_MIN = 0.1
    const val DELAY_MAX = 999.0
    const val DELAY_DEFAULT = 1.0
    const val COUNT_MIN = 1
    const val COUNT_MAX = 9999
    const val COUNT_DEFAULT = 10
    const val SWIPE_INTERVAL_MIN = 0.2
    const val SWIPE_INTERVAL_MAX = 60.0
    const val SWIPE_INTERVAL_DEFAULT = 1.0
    const val MAX_DOTS = 8

    fun roundTenth(value: Double): Double = round(value * 10.0) / 10.0

    fun formatSeconds(sec: Double): String {
        val n = roundTenth(sec)
        val asInt = n.toInt()
        return if (abs(n - asInt) < 0.001) asInt.toString()
        else String.format(Locale.US, "%.1f", n)
    }

    fun parseInterval(text: String): Double? = parseRange(text, INTERVAL_MIN, INTERVAL_MAX)

    fun parseDelay(text: String): Double? = parseRange(text, DELAY_MIN, DELAY_MAX)

    fun parseSwipeInterval(text: String): Double? = parseRange(text, SWIPE_INTERVAL_MIN, SWIPE_INTERVAL_MAX)

    fun parseCount(text: String): Int? {
        val n = text.trim().toDoubleOrNull() ?: return null
        if (!n.isFinite()) return null
        val rounded = round(n).toInt()
        if (rounded < COUNT_MIN || rounded > COUNT_MAX) return null
        return rounded
    }

    /** Green flash on a real click. About 200ms, shorter when the same dot repeats sooner. */
    fun flashHoldMs(intervalSec: Double, secondaryDelays: List<Double>, dotCount: Int): Int {
        var chain = 0.05 * max(1, dotCount)
        for (delay in secondaryDelays) chain += delay
        val cycleMs = max(0.0, max(intervalSec, chain) * 1000.0)
        return min(200.0, cycleMs * 0.5).toInt()
    }

    private fun parseRange(text: String, minV: Double, maxV: Double): Double? {
        val n = text.trim().toDoubleOrNull() ?: return null
        if (!n.isFinite()) return null
        val rounded = roundTenth(n)
        if (rounded < minV - 0.001 || rounded > maxV + 0.001) return null
        return rounded
    }
}

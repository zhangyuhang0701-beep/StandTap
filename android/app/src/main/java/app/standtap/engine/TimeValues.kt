package app.standtap.engine

import java.util.Locale
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.round

/**
 * Click timing uses whole seconds. Swipe timing remains a separate decimal setting.
 * Main-dot interval: whole seconds 1–60, default 1.
 * Secondary-dot delay: whole seconds 1–999, default 1.
 */
object TimeValues {
    const val INTERVAL_MIN_SECONDS = 1
    const val INTERVAL_MAX_SECONDS = 60
    const val INTERVAL_DEFAULT = 1.0
    const val DELAY_MIN_SECONDS = 1
    const val DELAY_MAX_SECONDS = 999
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

    /** Strict whole seconds: ASCII digits only, non-empty, inside 1–60. */
    fun parseInterval(text: String): Double? = parseWholeSeconds(text, INTERVAL_MIN_SECONDS, INTERVAL_MAX_SECONDS)?.toDouble()

    /** Strict whole seconds: ASCII digits only, non-empty, inside 1–999. */
    fun parseDelay(text: String): Double? = parseWholeSeconds(text, DELAY_MIN_SECONDS, DELAY_MAX_SECONDS)?.toDouble()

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

    private fun parseWholeSeconds(text: String, minV: Int, maxV: Int): Int? {
        if (text.isEmpty()) return null
        for (c in text) if (c !in '0'..'9') return null
        val n = text.toIntOrNull() ?: return null
        return if (n in minV..maxV) n else null
    }

    private fun parseRange(text: String, minV: Double, maxV: Double): Double? {
        val n = text.trim().toDoubleOrNull() ?: return null
        if (!n.isFinite()) return null
        val rounded = roundTenth(n)
        if (rounded < minV - 0.001 || rounded > maxV + 0.001) return null
        return rounded
    }
}

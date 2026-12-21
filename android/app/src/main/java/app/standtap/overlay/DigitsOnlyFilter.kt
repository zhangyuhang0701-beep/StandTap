package app.standtap.overlay

import android.text.InputFilter
import android.text.Spanned

/**
 * Accepts ASCII digits only. Any mixed insertion (for example a pasted "1a2")
 * is rejected as a whole, so the previous value is kept instead of becoming 12.
 * Empty text is allowed while editing; commit-time validation handles it.
 */
internal object DigitRules {
    fun accepts(source: CharSequence, destLength: Int, dstart: Int, dend: Int, maxDigits: Int): Boolean {
        if (source.isEmpty()) return true
        for (c in source) if (c !in '0'..'9') return false
        val nextLength = destLength - (dend - dstart) + source.length
        return nextLength <= maxDigits
    }
}

class DigitsOnlyFilter(private val maxDigits: Int) : InputFilter {
    override fun filter(
        source: CharSequence?,
        start: Int,
        end: Int,
        dest: Spanned?,
        dstart: Int,
        dend: Int
    ): CharSequence? {
        if (source == null || source.isEmpty()) return null
        fun keepOriginal(): CharSequence {
            // Returning the replaced slice keeps the old text intact. Returning
            // "" would delete a selected old value when a mixed paste is rejected.
            return if (dest != null && dstart in 0..dend && dend <= dest.length) {
                dest.subSequence(dstart, dend)
            } else {
                ""
            }
        }
        val piece = source.subSequence(start, end).toString()
        val destLength = dest?.length ?: 0
        if (!DigitRules.accepts(piece, destLength, dstart, dend, maxDigits)) return keepOriginal()
        return null
    }
}

package app.standtap.overlay

import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class DigitRulesTest {
    @Test
    fun onlyAsciiDigitsAreAccepted() {
        assertTrue(DigitRules.accepts("60", 0, 0, 0, 3))
        assertTrue(DigitRules.accepts("", 2, 0, 2, 3))
        assertFalse(DigitRules.accepts("1a2", 0, 0, 0, 3))
        assertFalse(DigitRules.accepts("5s", 0, 0, 0, 3))
        assertFalse(DigitRules.accepts(" 5", 0, 0, 0, 3))
        assertFalse(DigitRules.accepts("5.0", 0, 0, 0, 3))
        assertFalse(DigitRules.accepts("-1", 0, 0, 0, 3))
        assertFalse(DigitRules.accepts("１２", 0, 0, 0, 3))
    }

    @Test
    fun overlengthInsertionIsRejectedAsAWhole() {
        assertFalse(DigitRules.accepts("1234", 0, 0, 0, 3))
        assertTrue(DigitRules.accepts("12", 1, 0, 1, 3))
        assertFalse(DigitRules.accepts("123", 2, 0, 1, 3))
    }
}

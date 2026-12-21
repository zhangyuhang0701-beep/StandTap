package app.standtap.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class TimeAndGestureTest {
    @Test
    fun clickTimelineAcceptsWholeSecondsOnly() {
        assertEquals(1.0, TimeValues.parseInterval("1")!!, 0.001)
        assertEquals(60.0, TimeValues.parseInterval("60")!!, 0.001)
        assertNull(TimeValues.parseInterval("0"))
        assertNull(TimeValues.parseInterval("0.1"))
        assertNull(TimeValues.parseInterval("1.5"))
        assertNull(TimeValues.parseInterval("61"))
        assertNull(TimeValues.parseInterval("1a2"))
        assertNull(TimeValues.parseInterval(" 5"))
        assertNull(TimeValues.parseInterval("5s"))
        assertNull(TimeValues.parseInterval("+5"))
        assertNull(TimeValues.parseInterval("-1"))
        assertNull(TimeValues.parseInterval(""))

        assertEquals(1.0, TimeValues.parseDelay("1")!!, 0.001)
        assertEquals(999.0, TimeValues.parseDelay("999")!!, 0.001)
        assertNull(TimeValues.parseDelay("0"))
        assertNull(TimeValues.parseDelay("0.1"))
        assertNull(TimeValues.parseDelay("1000"))
        assertNull(TimeValues.parseDelay("1a2"))
        assertNull(TimeValues.parseDelay("999.9"))
        assertNull(TimeValues.parseDelay(""))

        assertEquals("1", TimeValues.formatSeconds(1.0))
        assertEquals("60", TimeValues.formatSeconds(60.0))
    }

    @Test
    fun swipeIntervalIsNotTheClickInterval() {
        assertNull(TimeValues.parseSwipeInterval("0.1"))
        assertEquals(0.2, TimeValues.parseSwipeInterval("0.2")!!, 0.001)
        assertEquals(10, TimeValues.parseCount("10"))
        assertNull(TimeValues.parseCount("0"))
        assertNull(TimeValues.parseCount("10000"))
    }

    @Test
    fun flashIsShortWhenTheCycleIsShort() {
        assertEquals(200, TimeValues.flashHoldMs(1.0, emptyList(), 1))
        assertTrue(TimeValues.flashHoldMs(0.1, emptyList(), 1) <= 50)
    }

    @Test
    fun gesturePlanRespectsStrokeBudgetAndDuration() {
        val points = (0..30).map { i -> PlanPoint(i.toFloat(), 0f, i * 50L) }
        val strokes = planGesture(points, maxStrokes = 10, maxDurationMs = 60_000L)
        assertEquals(10, strokes.size)
        assertEquals(false, strokes.last().willContinue)
        assertTrue(strokes.dropLast(1).all { it.willContinue })
        assertEquals(0L, strokes.first().startMs)
        var cursor = 0L
        for (stroke in strokes) {
            assertEquals(cursor, stroke.startMs)
            assertTrue(stroke.durationMs >= 1L)
            assertTrue(stroke.points.size >= 2)
            cursor += stroke.durationMs
        }
    }

    @Test
    fun shortSwipeStillProducesOnePositiveStroke() {
        val strokes = planGesture(
            listOf(PlanPoint(0f, 0f, 0L), PlanPoint(40f, 10f, 5L)),
            maxStrokes = 20,
            maxDurationMs = 60_000L
        )
        assertEquals(1, strokes.size)
        assertTrue(strokes[0].durationMs >= 20L)
        assertEquals(false, strokes[0].willContinue)
    }

    @Test
    fun moveAndResizeKeepTheBoxOnScreen() {
        val screen = Screen(1000f, 2000f)
        val moved = SwipeMath.moveBox(Box(100f, 100f, 200f, 200f), dx = -500f, dy = 50f, screen, margin = 8f)
        assertEquals(8f, moved.x, 0.01f)
        assertEquals(150f, moved.y, 0.01f)
        val grown = SwipeMath.resizeBox(Box(100f, 100f, 200f, 200f), "se", dx = 80f, dy = 40f, screen, minBox = 120f, margin = 8f)
        assertEquals(280f, grown.w, 0.01f)
        assertEquals(240f, grown.h, 0.01f)
        assertEquals("sw", SwipeMath.hitEdge(10f, 190f, 200f, 200f, edge = 28f, corner = 32f))
        assertEquals("se", SwipeMath.hitEdge(190f, 190f, 200f, 200f, edge = 28f, corner = 32f))
        assertNull(SwipeMath.hitEdge(100f, 100f, 200f, 200f, edge = 28f, corner = 32f))
        val start = SwipeMath.startButtonRect(400f, 300f, density = 1f)
        assertEquals(296f, start[0], 0.01f)
        assertEquals(196f, start[1], 0.01f)
        assertEquals(64f, start[2], 0.01f)
    }
}

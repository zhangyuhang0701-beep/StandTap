package app.standtap.engine

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ClickTargetsTest {
    private fun node(
        path: List<Int>,
        id: String?,
        box: TargetBox,
        className: String = "android.widget.Button",
        clickable: Boolean = true,
        enabled: Boolean = true,
        visible: Boolean = true,
        supportsClick: Boolean = true
    ): TargetNode = TargetNode(
        path = path,
        packageName = "com.example",
        viewId = id,
        className = className,
        box = box,
        clickable = clickable,
        enabled = enabled,
        visible = visible,
        supportsClick = supportsClick
    )

    @Test
    fun pickClimbsFromLabelToItsClickableButton() {
        val root = TargetBox(0, 0, 1080, 2000)
        val button = node(listOf(0), "btnA", TargetBox(100, 100, 300, 200))
        val label = node(
            listOf(0, 0), null, TargetBox(120, 120, 280, 180),
            className = "android.widget.TextView", clickable = false
        )
        val nodes = listOf(
            node(emptyList(), null, root, className = "android.widget.FrameLayout", clickable = false),
            button,
            label
        )
        assertEquals(button, ClickTargets.pick(nodes, 150, 150))
        assertNull(ClickTargets.pick(nodes, 700, 700))
    }

    @Test
    fun disabledButtonIsNotPicked() {
        val button = node(listOf(0), "btnA", TargetBox(100, 100, 300, 200), enabled = false)
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            button
        )
        assertNull(ClickTargets.pick(nodes, 150, 150))
    }

    @Test
    fun boundButtonSurvivesLabelChangeBecauseTextIsNotIdentity() {
        val button = node(listOf(0), "btnA", TargetBox(100, 100, 300, 200))
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            button
        )
        val target = ClickTargets.targetOf(button, 150, 150)
        val check = ClickTargets.check(nodes, target, 150, 150)
        assertTrue(check is TargetCheck.Ok)
    }

    @Test
    fun missingTargetIsReported() {
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            node(listOf(0), "other", TargetBox(100, 100, 300, 200))
        )
        val target = ClickTarget(
            packageName = "com.example",
            viewId = "gone",
            className = "android.widget.Button",
            path = listOf(0),
            box = TargetBox(100, 100, 300, 200),
            pointX = 150,
            pointY = 150
        )
        assertEquals(TargetFailure.MISSING, (ClickTargets.check(nodes, target, 150, 150) as TargetCheck.Failed).reason)
    }

    @Test
    fun duplicateCandidatesWithoutAStablePathAreAmbiguous() {
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            node(listOf(0), null, TargetBox(100, 100, 300, 200)),
            node(listOf(1), null, TargetBox(101, 101, 301, 201))
        )
        val target = ClickTarget(
            packageName = "com.example",
            viewId = null,
            className = "android.widget.Button",
            path = listOf(9),
            box = TargetBox(100, 100, 300, 200),
            pointX = 150,
            pointY = 150
        )
        assertEquals(TargetFailure.AMBIGUOUS, (ClickTargets.check(nodes, target, 150, 150) as TargetCheck.Failed).reason)
    }

    @Test
    fun movedTargetIsReportedAsPageChanged() {
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            node(listOf(0), "btnA", TargetBox(100, 500, 300, 600))
        )
        val target = ClickTarget(
            packageName = "com.example",
            viewId = "btnA",
            className = "android.widget.Button",
            path = listOf(0),
            box = TargetBox(100, 100, 300, 200),
            pointX = 150,
            pointY = 150
        )
        assertEquals(TargetFailure.PAGE_CHANGED, (ClickTargets.check(nodes, target, 150, 150) as TargetCheck.Failed).reason)
    }

    @Test
    fun controlThatStopsSupportingClickIsReported() {
        val button = node(listOf(0), "btnA", TargetBox(100, 100, 300, 200), supportsClick = false)
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            button
        )
        val target = ClickTargets.targetOf(button, 150, 150)
        assertEquals(TargetFailure.NOT_CLICKABLE, (ClickTargets.check(nodes, target, 150, 150) as TargetCheck.Failed).reason)
    }

    @Test
    fun uniquePathDisambiguatesRepeatedRowIds() {
        val first = node(listOf(0), "row", TargetBox(100, 100, 300, 200))
        val second = node(listOf(1), "row", TargetBox(100, 400, 300, 500))
        val nodes = listOf(
            node(emptyList(), null, TargetBox(0, 0, 1080, 2000), clickable = false),
            first,
            second
        )
        val target = ClickTargets.targetOf(first, 150, 150)
        assertTrue(ClickTargets.check(nodes, target, 150, 150) is TargetCheck.Ok)
    }
}

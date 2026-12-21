package app.standtap.overlay

import android.content.Context
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.view.MotionEvent
import android.view.View
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.ImageButton
import android.widget.TextView
import android.widget.Toast
import app.standtap.R
import app.standtap.a11y.BindResult
import app.standtap.a11y.ClickTargetBinder
import app.standtap.a11y.ResolveResult
import app.standtap.engine.ClickTarget
import app.standtap.engine.TargetFailure
import app.standtap.engine.TimeValues
import kotlin.math.hypot

class ClickDot(
    val id: String,
    var x: Float,
    var y: Float,
    var delayBefore: Double,
    val isMain: Boolean,
    var target: ClickTarget? = null
)

/**
 * Click mode: one small window per dot, per delay label, and for the panel.
 * Connector lines sit on a full-screen window that does not receive touches.
 * While running, dots/chips become non-touchable; only one small pause button
 * receives touches, so a finger dragging underneath is not interrupted.
 */
class ClickController(
    private val context: Context,
    private val host: WindowHost,
    private val binder: ClickTargetBinder,
    private val onLeave: () -> Unit,
    private val onChanged: () -> Unit,
    private val onTargetFailed: (Int, TargetFailure) -> Unit
) {
    var active = false
        private set
    var running = false
        private set

    private val handler = Handler(Looper.getMainLooper())
    private val pending = ArrayList<Runnable>()
    private var gen = 0
    private val density = context.resources.displayMetrics.density
    private val dotSize = dp(56)
    private val slop = dp(8).toFloat()

    private val dots = ArrayList<ClickDot>()
    private var interval = TimeValues.INTERVAL_DEFAULT
    private var countInfinite = true
    private var countCustom = TimeValues.COUNT_DEFAULT
    private var lastCustom = TimeValues.COUNT_DEFAULT
    private var rounds = 0
    private var panelOpen = false
    private var panelFocus = false
    private var deleteId: String? = null
    private var ignoreOutsideUntil = 0L
    private var nextId = 1

    private val dotViews = HashMap<String, DotView>()
    private val chips = HashMap<String, DelayChip>()
    private val lines = LineLayer(context)
    private val deleteMark = DeleteMark(context)
    private val pauseButton = TextView(context).apply {
        text = context.getString(R.string.notif_pause)
        setTextColor(0xFFFFFFFF.toInt())
        textSize = 14f
        gravity = android.view.Gravity.CENTER
        background = context.getDrawable(R.drawable.bg_delay)
        contentDescription = context.getString(R.string.cd_pause)
        isClickable = true
    }
    private val panel = android.view.LayoutInflater.from(context)
        .inflate(R.layout.overlay_click_panel, null)
    private val intervalInput: EditText = panel.findViewById(R.id.intervalInput)
    private val countInput: EditText = panel.findViewById(R.id.countInput)
    private val countInfiniteView: TextView = panel.findViewById(R.id.countInfinite)
    private val countCustomView: View = panel.findViewById(R.id.countCustom)
    private val intervalRow: View = panel.findViewById(R.id.intervalRow)
    private val countRow: View = panel.findViewById(R.id.countRow)
    private val extendButton: ImageButton = panel.findViewById(R.id.panelExtend)

    private var gestureId: String? = null
    private var gestureMode = MODE_NONE
    private var downX = 0f
    private var downY = 0f
    private var originX = 0f
    private var originY = 0f
    private var longRunnable: Runnable? = null
    private val flashToken = HashMap<String, Int>()

    init {
        intervalInput.filters = arrayOf(DigitsOnlyFilter(3))
        countInput.filters = arrayOf(DigitsOnlyFilter(4))
        intervalInput.setText(TimeValues.formatSeconds(interval))
        countInput.setText(countCustom.toString())
        intervalInput.imeOptions = EditorInfo.IME_ACTION_DONE
        countInput.imeOptions = EditorInfo.IME_ACTION_DONE
        panel.findViewById<View>(R.id.panelStart).onOverlayTap {
            noteControl()
            if (commitFields(true) && commitDelayEditors(true)) start()
        }
        panel.findViewById<View>(R.id.panelPause).onOverlayTap {
            noteControl()
            pause()
        }
        panel.findViewById<View>(R.id.panelClose).onOverlayTap {
            noteControl()
            onLeave()
        }
        pauseButton.onOverlayTap {
            noteControl()
            pause()
        }
        extendButton.onOverlayTap {
            noteControl()
            extend()
        }
        countInfiniteView.onOverlayTap {
            noteControl()
            countInfinite = true
            syncCountUi()
            placePanel()
        }
        countCustomView.onOverlayTap {
            noteControl()
            countInfinite = false
            countCustom = lastCustom
            syncCountUi()
            placePanel()
            focusPanel(true)
            countInput.requestFocus()
            showIme(countInput)
        }
        wireField(intervalInput) { commitInterval(false) }
        wireField(countInput) { commitCount() }
        panel.setOnTouchListener { _, event ->
            if (event.action == MotionEvent.ACTION_OUTSIDE) {
                if (SystemClock.uptimeMillis() >= ignoreOutsideUntil) closePanel()
                true
            } else {
                false
            }
        }
        deleteMark.onOverlayTap {
            noteControl()
            val id = deleteId ?: return@onOverlayTap
            val dot = dots.find { it.id == id } ?: return@onOverlayTap
            if (dot.isMain) onLeave() else deleteFrom(id)
        }
    }

    fun statusRes(): Int = if (running) R.string.notif_click_running else R.string.notif_click_paused

    fun enter() {
        if (active) return
        active = true
        running = false
        interval = TimeValues.INTERVAL_DEFAULT
        countInfinite = true
        rounds = 0
        panelOpen = false
        deleteId = null
        val screen = host.screen()
        dots.clear()
        dots.add(ClickDot("d0", screen.width() / 2f, screen.height() * 0.42f, 0.0, true))
        clamp(dots[0])
        intervalInput.setText(TimeValues.formatSeconds(interval))
        syncCountUi()
        syncAll()
        // MainActivity is still in front for a moment after entering this mode.
        // Bind again once the target app has regained the active window.
        after(400L) { if (active && !running) bindDot(dots[0], 0, quiet = true) }
        onChanged()
    }

    fun exit() {
        if (!active) return
        bump()
        running = false
        active = false
        panelOpen = false
        deleteId = null
        dots.clear()
        dotViews.clear()
        chips.clear()
        host.removePrefix("c:")
    }

    fun pause() {
        if (!active || !running) return
        bump()
        running = false
        hideDelete()
        paintSpecks()
        syncAll()
        onChanged()
    }

    fun emergency() {
        if (!active) return
        bump()
        running = false
        rounds = 0
        closePanel()
        hideDelete()
        paintSpecks()
        syncAll()
        onChanged()
    }

    private fun start() {
        if (!active) return
        bump()
        closePanel()
        val g = gen
        // Let the focusable panel leave before reading the active application window.
        after(START_SETTLE_MS) { beginRun(g) }
    }

    private fun beginRun(g: Int) {
        if (!active || g != gen) return
        // Retry dots that could not be bound at placement time (for example the
        // initial dot placed while TapChain was still in front). This still reads
        // the control under the dot; it never guesses or injects coordinates.
        for (i in dots.indices) {
            if (dots[i].target == null) bindDot(dots[i], i, quiet = true)
        }
        val failure = verifyTargets()
        if (failure != null) {
            markTargetFailure(failure.first, failure.second)
            return
        }
        running = true
        rounds = 0
        hideDelete()
        paintSpecks()
        syncAll()
        onChanged()
        runRound(g)
    }

    /** Verifies every bound control before any click is executed. */
    private fun verifyTargets(): Pair<Int, TargetFailure>? {
        for (i in dots.indices) {
            val dot = dots[i]
            val target = dot.target ?: return i to TargetFailure.UNBOUND
            when (val result = binder.resolve(target, dot.x.toInt(), dot.y.toInt())) {
                is ResolveResult.Failed -> return i to result.reason
                is ResolveResult.Ready -> Unit
            }
        }
        return null
    }

    private fun runRound(g: Int) {
        if (!alive(g)) return
        val t0 = SystemClock.uptimeMillis()
        fireAt(g, 0, t0)
    }

    private fun fireAt(g: Int, index: Int, t0: Long) {
        if (!alive(g)) return
        val dot = dots.getOrNull(index) ?: return
        flash(dot.id)
        var stepped = false
        fun step() {
            if (stepped || !alive(g)) return
            stepped = true
            if (index + 1 < dots.size) {
                val wait = (dots[index + 1].delayBefore * 1000.0).toLong()
                after(wait) { fireAt(g, index + 1, t0) }
            } else {
                rounds++
                val limit = if (countInfinite) Int.MAX_VALUE else countCustom
                if (rounds >= limit) {
                    pause()
                    return
                }
                val elapsed = SystemClock.uptimeMillis() - t0
                after((intervalMs() - elapsed).coerceAtLeast(0L)) { runRound(g) }
            }
        }
        val target = dot.target
        if (target == null) {
            markTargetFailure(index, TargetFailure.UNBOUND)
            return
        }
        val failure = binder.click(target, dot.x.toInt(), dot.y.toInt())
        if (failure != null) {
            markTargetFailure(index, failure)
            return
        }
        after(CLICK_SETTLE_MS) { step() }
    }

    private fun markTargetFailure(index: Int, reason: TargetFailure) {
        if (!active) return
        if (running) pause()
        else {
            hideDelete()
            paintSpecks()
            syncAll()
            onChanged()
        }
        dots.getOrNull(index)?.let { dot -> dotViews[dot.id]?.speck = DotView.Speck.WARN }
        onTargetFailed(index + 1, reason)
    }

    private fun flash(id: String) {
        val view = dotViews[id] ?: return
        view.speck = DotView.Speck.GREEN
        val token = (flashToken[id] ?: 0) + 1
        flashToken[id] = token
        val ms = TimeValues.flashHoldMs(
            interval,
            dots.drop(1).map { it.delayBefore },
            dots.size
        ).toLong()
        after(ms) {
            if (flashToken[id] != token) return@after
            view.speck = if (running) DotView.Speck.WHITE else DotView.Speck.RED
        }
    }

    private fun alive(g: Int) = active && running && g == gen

    private fun intervalMs() = (interval * 1000.0).toLong()

    private fun bump() {
        gen++
        pending.forEach { handler.removeCallbacks(it) }
        pending.clear()
        longRunnable?.let { handler.removeCallbacks(it) }
        longRunnable = null
    }

    private fun after(delay: Long, block: () -> Unit) {
        val runnable = Runnable { block() }
        pending.add(runnable)
        handler.postDelayed(runnable, delay.coerceAtLeast(0L))
    }

    private fun syncAll() {
        if (!active) return
        val screen = host.screen()
        val linesAreNew = dots.size > 1 && !host.contains("c:lines")
        if (dots.size > 1) {
            lines.segments = (1 until dots.size).map { i ->
                floatArrayOf(dots[i - 1].x, dots[i - 1].y, dots[i].x, dots[i].y)
            }
            host.upsert("c:lines", lines, 0, 0, screen.width(), screen.height(), touchable = false)
        } else {
            host.remove("c:lines")
        }
        val keep = dots.map { it.id }.toSet()
        dotViews.keys.filter { it !in keep }.toList().forEach {
            dotViews.remove(it)
            host.remove("c:dot:$it")
        }
        chips.keys.filter { it !in keep }.toList().forEach {
            chips.remove(it)
            host.remove("c:chip:$it")
        }
        for (dot in dots) {
            val view = dotViews.getOrPut(dot.id) {
                DotView(context).apply {
                    onPointer = { event -> onDotPointer(dot.id, event) }
                }
            }
            view.speck = when {
                running -> if (view.speck == DotView.Speck.GREEN) DotView.Speck.GREEN else DotView.Speck.WHITE
                dot.target == null -> DotView.Speck.WARN
                else -> DotView.Speck.RED
            }
            val left = (dot.x - dotSize / 2f).toInt()
            val top = (dot.y - dotSize / 2f).toInt()
            host.upsert(
                "c:dot:${dot.id}", view, left, top, dotSize, dotSize,
                touchable = !running, circleTouch = true
            )
        }
        for (i in 1 until dots.size) {
            val dot = dots[i]
            val chip = chips.getOrPut(dot.id) {
                DelayChip(context).apply {
                    label.onOverlayTap { beginDelayEdit(dot.id) }
                    editor.setOnEditorActionListener { v, action, _ ->
                        if (action == EditorInfo.IME_ACTION_DONE) {
                            if (commitDelay(dot.id, false)) hideIme(v)
                            true
                        } else false
                    }
                    editor.setOnFocusChangeListener { _, hasFocus ->
                        if (!hasFocus) commitDelay(dot.id, false)
                    }
                }
            }
            if (!chip.isEditing) {
                chip.showText(TimeValues.formatSeconds(dot.delayBefore))
            }
            val w = dp(if (chip.isEditing) 96 else 72)
            val h = dp(40)
            host.upsert(
                "c:chip:${dot.id}", chip,
                (midX(i) - w / 2f).toInt(),
                (midY(i) - h / 2f).toInt(),
                w, h,
                touchable = !running,
                focusable = !running && chip.editor.hasFocus()
            )
        }
        if (deleteId != null && !running) placeDelete() else host.remove("c:x")
        if (panelOpen && !running) placePanel() else host.remove("c:panel")
        if (running) placePauseButton() else host.remove("c:pause")
        if (linesAreNew) {
            for (dot in dots) host.bringToFront("c:dot:${dot.id}")
            for (i in 1 until dots.size) host.bringToFront("c:chip:${dots[i].id}")
            if (panelOpen) host.bringToFront("c:panel")
        }
    }

    private fun placePauseButton() {
        if (dots.isEmpty()) return
        val main = dots.firstOrNull { it.isMain } ?: dots[0]
        val screen = host.screen()
        val w = dp(64)
        val h = dp(38)
        var left = (main.x - w / 2f).toInt()
        var top = (main.y - dotSize / 2f - h - dp(10)).toInt()
        if (top < dp(8)) top = (main.y + dotSize / 2f + dp(10)).toInt()
        left = left.coerceIn(dp(8), (screen.width() - w - dp(8)).coerceAtLeast(dp(8)))
        top = top.coerceIn(dp(8), (screen.height() - h - dp(8)).coerceAtLeast(dp(8)))
        host.upsert("c:pause", pauseButton, left, top, w, h, touchable = true)
    }

    private fun paintSpecks() {
        for (dot in dots) {
            val view = dotViews[dot.id] ?: continue
            flashToken[dot.id] = (flashToken[dot.id] ?: 0) + 1
            view.speck = when {
                running -> DotView.Speck.WHITE
                dot.target == null -> DotView.Speck.WARN
                else -> DotView.Speck.RED
            }
        }
    }

    private fun bindDot(dot: ClickDot, index: Int, quiet: Boolean = false) {
        if (!active) return
        when (val result = binder.bindAt(dot.x.toInt(), dot.y.toInt())) {
            is BindResult.Bound -> dot.target = result.target
            is BindResult.Failed -> {
                dot.target = null
                if (!quiet) {
                    val message = if (result.reason == TargetFailure.PAGE_CHANGED) {
                        context.getString(R.string.target_bind_page, index + 1)
                    } else {
                        context.getString(R.string.target_bind_none, index + 1)
                    }
                    Toast.makeText(context, message, Toast.LENGTH_SHORT).show()
                }
            }
        }
        if (!running) {
            dotViews[dot.id]?.speck =
                if (dot.target == null) DotView.Speck.WARN else DotView.Speck.RED
        }
    }

    private fun onDotPointer(id: String, event: MotionEvent) {
        val dot = dots.find { it.id == id } ?: return
        val index = dots.indexOf(dot)
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                noteControl()
                gestureId = id
                gestureMode = MODE_PENDING
                downX = event.rawX
                downY = event.rawY
                originX = dot.x
                originY = dot.y
                longRunnable?.let { handler.removeCallbacks(it) }
                val hold = Runnable {
                    if (gestureMode == MODE_PENDING && gestureId == id) {
                        gestureMode = MODE_LONG
                        deleteId = id
                        placeDelete()
                    }
                }
                longRunnable = hold
                handler.postDelayed(hold, 500L)
            }
            MotionEvent.ACTION_MOVE -> {
                if (gestureId != id || gestureMode == MODE_NONE || gestureMode == MODE_LONG) return
                val dx = event.rawX - downX
                val dy = event.rawY - downY
                if (gestureMode == MODE_PENDING && hypot(dx, dy) > slop) {
                    longRunnable?.let { handler.removeCallbacks(it) }
                    gestureMode = MODE_DRAG
                    dot.target = null
                    closePanel()
                    hideDelete()
                }
                if (gestureMode == MODE_DRAG) {
                    dot.x = originX + dx
                    dot.y = originY + dy
                    clamp(dot)
                    syncAll()
                }
            }
            MotionEvent.ACTION_UP -> {
                longRunnable?.let { handler.removeCallbacks(it) }
                val mode = gestureMode
                gestureMode = MODE_NONE
                gestureId = null
                if (mode == MODE_DRAG) bindDot(dot, index)
                else if (mode == MODE_PENDING) onDotTap()
            }
            MotionEvent.ACTION_CANCEL -> {
                longRunnable?.let { handler.removeCallbacks(it) }
                val wasDragging = gestureMode == MODE_DRAG
                gestureMode = MODE_NONE
                gestureId = null
                if (wasDragging) bindDot(dot, index)
            }
        }
    }

    private fun onDotTap() {
        hideDelete()
        if (running) {
            pause()
            return
        }
        openPanel()
    }

    private fun openPanel() {
        panelOpen = true
        syncCountUi()
        intervalInput.setText(TimeValues.formatSeconds(interval))
        placePanel()
    }

    private fun closePanel() {
        if (!panelOpen) return
        commitFields(false)
        commitDelayEditors(false)
        panelOpen = false
        panelFocus = false
        hideIme(intervalInput)
        host.remove("c:panel")
    }

    private fun placePanel() {
        if (!panelOpen || dots.isEmpty()) return
        syncExtend()
        val screen = host.screen()
        val maxW = minOf(dp(260), (screen.width() * 0.82f).toInt())
        panel.measure(
            View.MeasureSpec.makeMeasureSpec(maxW, View.MeasureSpec.EXACTLY),
            View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED)
        )
        val pw = panel.measuredWidth.coerceAtLeast(dp(200))
        val ph = panel.measuredHeight.coerceAtLeast(dp(180))
        val main = dots.first { it.isMain }
        var left = (main.x + dotSize / 2f + dp(10)).toInt()
        var top = (main.y - ph / 2f).toInt()
        if (left + pw > screen.width() - 8) left = (main.x - dotSize / 2f - dp(10) - pw).toInt()
        if (left < 8) left = 8
        if (top < 8) top = 8
        if (top + ph > screen.height() - 8) top = (screen.height() - ph - 8).coerceAtLeast(8)
        val firstPanel = !host.contains("c:panel")
        host.upsert(
            "c:panel", panel, left, top, pw, ph,
            touchable = true, focusable = panelFocus, watchOutside = true
        )
        if (firstPanel) host.bringToFront("c:panel")
    }

    private fun placeDelete() {
        val dot = dots.find { it.id == deleteId } ?: return
        val size = dp(40)
        host.upsert(
            "c:x", deleteMark,
            (dot.x + dotSize / 2f - dp(22)).toInt(),
            (dot.y - dotSize / 2f - dp(10)).toInt(),
            size, size,
            touchable = true, circleTouch = true
        )
    }

    private fun hideDelete() {
        deleteId = null
        host.remove("c:x")
    }

    private fun extend() {
        if (dots.size >= TimeValues.MAX_DOTS) {
            flash(extendButton)
            return
        }
        val tail = dots.last()
        val screen = host.screen()
        val dot = ClickDot(
            "d${nextId++}",
            (tail.x + dp(72)).coerceAtMost(screen.width() - dp(40).toFloat()),
            (tail.y + dp(48)).coerceAtMost(screen.height() - dp(40).toFloat()),
            TimeValues.DELAY_DEFAULT,
            false
        )
        clamp(dot)
        dots.add(dot)
        hideDelete()
        syncAll()
        bindDot(dot, dots.lastIndex)
    }

    private fun deleteFrom(id: String) {
        val index = dots.indexOfFirst { it.id == id }
        if (index <= 0) return
        if (running) pause() else bump()
        while (dots.size > index) dots.removeAt(dots.lastIndex)
        hideDelete()
        closePanel()
        syncAll()
    }

    private fun beginDelayEdit(id: String) {
        noteControl()
        val chip = chips[id] ?: return
        val dot = dots.find { it.id == id } ?: return
        chip.showEditor()
        chip.editor.setText(TimeValues.formatSeconds(dot.delayBefore))
        focusChip(id, true)
        chip.editor.requestFocus()
        chip.editor.setSelection(chip.editor.text.length)
        showIme(chip.editor)
    }

    private fun commitDelay(id: String, forStart: Boolean): Boolean {
        val chip = chips[id] ?: return true
        val dot = dots.find { it.id == id } ?: return true
        if (!chip.isEditing) return true
        val parsed = TimeValues.parseDelay(chip.editor.text?.toString().orEmpty())
        if (parsed == null) {
            flash(chip)
            Toast.makeText(context, R.string.timeline_delay_error, Toast.LENGTH_SHORT).show()
            if (!forStart) {
                chip.showText(TimeValues.formatSeconds(dot.delayBefore))
                hideIme(chip.editor)
                focusChip(id, false)
                syncAll()
            }
            return false
        }
        dot.delayBefore = parsed
        chip.showText(TimeValues.formatSeconds(parsed))
        hideIme(chip.editor)
        focusChip(id, false)
        syncAll()
        return true
    }

    private fun commitDelayEditors(forStart: Boolean): Boolean {
        for (i in 1 until dots.size) {
            if (!commitDelay(dots[i].id, forStart)) return false
        }
        return true
    }

    private fun focusChip(id: String, focus: Boolean) {
        val chip = chips[id] ?: return
        val dotIndex = dots.indexOfFirst { it.id == id }
        if (dotIndex < 1) return
        val w = dp(if (focus) 96 else 72)
        val h = dp(40)
        host.upsert(
            "c:chip:$id", chip,
            (midX(dotIndex) - w / 2f).toInt(),
            (midY(dotIndex) - h / 2f).toInt(),
            w, h,
            touchable = !running, focusable = !running && focus
        )
    }

    private fun commitFields(forStart: Boolean): Boolean {
        val intervalOk = commitInterval(forStart)
        val countOk = commitCount()
        return intervalOk && countOk
    }

    private fun commitInterval(forStart: Boolean): Boolean {
        val raw = intervalInput.text?.toString().orEmpty()
        if (raw.isEmpty()) {
            flash(intervalRow)
            Toast.makeText(context, R.string.timeline_interval_error, Toast.LENGTH_SHORT).show()
            if (!forStart) intervalInput.setText(TimeValues.formatSeconds(interval))
            return false
        }
        val parsed = TimeValues.parseInterval(raw)
        if (parsed == null) {
            flash(intervalRow)
            Toast.makeText(context, R.string.timeline_interval_error, Toast.LENGTH_SHORT).show()
            if (!forStart) intervalInput.setText(TimeValues.formatSeconds(interval))
            return false
        }
        interval = parsed
        intervalInput.setText(TimeValues.formatSeconds(parsed))
        return true
    }

    private fun commitCount(): Boolean {
        if (countInfinite) return true
        val parsed = TimeValues.parseCount(countInput.text?.toString().orEmpty())
        if (parsed == null) {
            flash(countInput)
            countInput.setText(countCustom.toString())
            return false
        }
        countCustom = parsed
        lastCustom = parsed
        return true
    }

    private fun syncCountUi() {
        countInfiniteView.background = context.getDrawable(
            if (countInfinite) R.drawable.bg_seg_on else R.drawable.bg_field
        )
        countInfiniteView.setTextColor(if (countInfinite) 0xFF1C1C1E.toInt() else 0xFFFFFFFF.toInt())
        countCustomView.setBackgroundResource(if (countInfinite) R.drawable.bg_field else R.drawable.bg_seg_on)
        countInput.visibility = if (countInfinite) View.GONE else View.VISIBLE
        if (!countInfinite) countInput.setText(countCustom.toString())
        syncExtend()
    }

    private fun syncExtend() {
        val full = dots.size >= TimeValues.MAX_DOTS
        extendButton.isEnabled = !full
        extendButton.alpha = if (full) 0.35f else 1f
    }

    private fun wireField(field: EditText, commit: () -> Boolean) {
        field.setOnTouchListener { v, event ->
            if (event.action == MotionEvent.ACTION_DOWN) {
                noteControl()
                focusPanel(true)
                v.requestFocus()
                showIme(v)
            }
            false
        }
        field.setOnEditorActionListener { v, action, _ ->
            if (action == EditorInfo.IME_ACTION_DONE) {
                if (commit()) {
                    v.clearFocus()
                    hideIme(v)
                    focusPanel(false)
                }
                true
            } else false
        }
        field.setOnFocusChangeListener { _, hasFocus ->
            if (!hasFocus && panelOpen) commit()
        }
    }

    private fun focusPanel(focus: Boolean) {
        panelFocus = focus
        if (panelOpen) placePanel()
    }

    private fun showIme(view: View) {
        val imm = context.getSystemService(InputMethodManager::class.java)
        view.post { imm.showSoftInput(view, InputMethodManager.SHOW_IMPLICIT) }
    }

    private fun hideIme(view: View) {
        val imm = context.getSystemService(InputMethodManager::class.java)
        imm.hideSoftInputFromWindow(view.windowToken, 0)
    }

    private fun noteControl() {
        ignoreOutsideUntil = SystemClock.uptimeMillis() + 300L
    }

    private fun flash(view: View) {
        view.animate().cancel()
        view.scaleX = 1.06f
        view.scaleY = 1.06f
        view.animate().scaleX(1f).scaleY(1f).setDuration(280).start()
    }

    private fun clamp(dot: ClickDot) {
        val screen = host.screen()
        val half = dotSize / 2f + dp(4)
        dot.x = dot.x.coerceIn(half, screen.width() - half)
        dot.y = dot.y.coerceIn(half, screen.height() - half)
    }

    private fun midX(index: Int) = (dots[index - 1].x + dots[index].x) / 2f
    private fun midY(index: Int) = (dots[index - 1].y + dots[index].y) / 2f
    private fun dp(v: Int): Int = (v * density + 0.5f).toInt()

    companion object {
        private const val MODE_NONE = 0
        private const val MODE_PENDING = 1
        private const val MODE_DRAG = 2
        private const val MODE_LONG = 3
        private const val START_SETTLE_MS = 120L
        private const val CLICK_SETTLE_MS = 60L
    }
}

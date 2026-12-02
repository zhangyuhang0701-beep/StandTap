package app.standtap.overlay

import android.content.Context
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.util.Log
import android.view.MotionEvent
import android.view.View
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.ImageButton
import android.widget.TextView
import app.standtap.R
import app.standtap.engine.TimeValues
import kotlin.math.hypot

class ClickDot(
    val id: String,
    var x: Float,
    var y: Float,
    var delayBefore: Double,
    val isMain: Boolean
)

/**
 * Click mode: one small window per dot, per delay label, and for the panel.
 * Connector lines sit on a full-screen window that does not receive touches.
 */
class ClickController(
    private val context: Context,
    private val host: WindowHost,
    private val gestures: GesturePlayer,
    private val onLeave: () -> Unit,
    private val onChanged: () -> Unit,
    private val onBlocked: () -> Unit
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
        intervalInput.setText(TimeValues.formatSeconds(interval))
        countInput.setText(countCustom.toString())
        intervalInput.imeOptions = EditorInfo.IME_ACTION_DONE
        countInput.imeOptions = EditorInfo.IME_ACTION_DONE
        panel.findViewById<View>(R.id.panelStart).onOverlayTap {
            noteControl()
            if (commitFields()) start()
        }
        panel.findViewById<View>(R.id.panelPause).onOverlayTap {
            noteControl()
            pause()
        }
        panel.findViewById<View>(R.id.panelClose).onOverlayTap {
            noteControl()
            onLeave()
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
        wireField(intervalInput) { commitInterval() }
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
        onChanged()
    }

    private fun start() {
        if (!active) return
        bump()
        running = true
        rounds = 0
        closePanel()
        hideDelete()
        paintSpecks()
        onChanged()
        runRound(gen)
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
        var accepted = false
        val sent = gestures.tap(dot.x, dot.y) { if (accepted) step() }
        accepted = sent
        if (!sent) {
            Log.i(TAG, "click dispatch rejected")
            pause()
            onBlocked()
            return
        }
        after(GesturePlayer.TAP_MS + 500L) { step() }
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
            if (!running || view.speck == DotView.Speck.RED) {
                view.speck = if (running) DotView.Speck.WHITE else DotView.Speck.RED
            }
            val left = (dot.x - dotSize / 2f).toInt()
            val top = (dot.y - dotSize / 2f).toInt()
            host.upsert(
                "c:dot:${dot.id}", view, left, top, dotSize, dotSize,
                touchable = true, circleTouch = true
            )
        }
        for (i in 1 until dots.size) {
            val dot = dots[i]
            val chip = chips.getOrPut(dot.id) {
                DelayChip(context).apply {
                    label.onOverlayTap { beginDelayEdit(dot.id) }
                    editor.setOnEditorActionListener { v, action, _ ->
                        if (action == EditorInfo.IME_ACTION_DONE) {
                            commitDelay(dot.id)
                            hideIme(v)
                            true
                        } else false
                    }
                    editor.setOnFocusChangeListener { _, hasFocus ->
                        if (!hasFocus) commitDelay(dot.id)
                    }
                }
            }
            if (chip.editor.visibility != View.VISIBLE) {
                chip.showText(TimeValues.formatSeconds(dot.delayBefore))
            }
            val w = dp(if (chip.editor.visibility == View.VISIBLE) 88 else 72)
            val h = dp(40)
            host.upsert(
                "c:chip:${dot.id}", chip,
                (midX(i) - w / 2f).toInt(),
                (midY(i) - h / 2f).toInt(),
                w, h,
                touchable = true,
                focusable = chip.editor.hasFocus()
            )
        }
        if (deleteId != null) placeDelete() else host.remove("c:x")
        if (panelOpen) placePanel() else host.remove("c:panel")
        if (linesAreNew) {
            for (dot in dots) host.bringToFront("c:dot:${dot.id}")
            for (i in 1 until dots.size) host.bringToFront("c:chip:${dots[i].id}")
            if (panelOpen) host.bringToFront("c:panel")
        }
    }

    private fun paintSpecks() {
        for ((id, view) in dotViews) {
            flashToken[id] = (flashToken[id] ?: 0) + 1
            view.speck = if (running) DotView.Speck.WHITE else DotView.Speck.RED
        }
    }

    private fun onDotPointer(id: String, event: MotionEvent) {
        val dot = dots.find { it.id == id } ?: return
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
                if (mode == MODE_PENDING) onDotTap()
            }
            MotionEvent.ACTION_CANCEL -> {
                longRunnable?.let { handler.removeCallbacks(it) }
                gestureMode = MODE_NONE
                gestureId = null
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
        commitFields()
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
        chip.label.visibility = View.GONE
        chip.editor.visibility = View.VISIBLE
        chip.editor.setText(TimeValues.formatSeconds(dot.delayBefore))
        focusChip(id, true)
        chip.editor.requestFocus()
        chip.editor.setSelection(chip.editor.text.length)
        showIme(chip.editor)
    }

    private fun commitDelay(id: String) {
        val chip = chips[id] ?: return
        val dot = dots.find { it.id == id } ?: return
        if (chip.editor.visibility != View.VISIBLE) return
        val parsed = TimeValues.parseDelay(chip.editor.text?.toString().orEmpty())
        if (parsed == null) {
            flash(chip)
            chip.editor.setText(TimeValues.formatSeconds(dot.delayBefore))
        } else {
            dot.delayBefore = parsed
        }
        chip.showText(TimeValues.formatSeconds(dot.delayBefore))
        hideIme(chip.editor)
        focusChip(id, false)
        syncAll()
    }

    private fun focusChip(id: String, focus: Boolean) {
        val chip = chips[id] ?: return
        val dotIndex = dots.indexOfFirst { it.id == id }
        if (dotIndex < 1) return
        val w = dp(if (focus) 88 else 72)
        val h = dp(40)
        host.upsert(
            "c:chip:$id", chip,
            (midX(dotIndex) - w / 2f).toInt(),
            (midY(dotIndex) - h / 2f).toInt(),
            w, h,
            touchable = true, focusable = focus
        )
    }

    private fun commitFields(): Boolean {
        val intervalOk = commitInterval()
        val countOk = commitCount()
        return intervalOk && countOk
    }

    private fun commitInterval(): Boolean {
        val raw = intervalInput.text?.toString().orEmpty().trim().replace(',', '.').replace('，', '.')
        if (raw.isEmpty()) return true
        val parsed = TimeValues.parseInterval(raw)
        if (parsed == null) {
            flash(intervalRow)
            intervalInput.setText(TimeValues.formatSeconds(interval))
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
                commit()
                v.clearFocus()
                hideIme(v)
                focusPanel(false)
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
        private const val TAG = "StandTap"
        private const val MODE_NONE = 0
        private const val MODE_PENDING = 1
        private const val MODE_DRAG = 2
        private const val MODE_LONG = 3
    }
}

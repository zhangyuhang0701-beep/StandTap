package app.standtap.overlay

import android.content.Context
import android.graphics.Color
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.widget.ImageButton
import android.widget.LinearLayout
import app.standtap.R
import app.standtap.engine.Box
import app.standtap.engine.NormPoint
import app.standtap.engine.PlanPoint
import app.standtap.engine.Screen
import app.standtap.engine.SwipeMath
import app.standtap.engine.TimeValues
import kotlin.math.hypot

/**
 * Before a path exists, only the start control and the edge handles receive touches.
 * Once a path exists, or while recording or playing, the whole box holds touches.
 * Stopped or paused with a path: press-and-drag inside the box moves it, and can be repeated.
 * Move from the 2s menu allows one drag, then locks.
 */
class SwipeController(
    private val context: Context,
    private val host: WindowHost,
    private val gestures: GesturePlayer,
    private val onLeave: () -> Unit,
    private val onChanged: () -> Unit,
    private val onBlocked: () -> Unit
) {
    var active = false
        private set

    private val handler = Handler(Looper.getMainLooper())
    private val pending = ArrayList<Runnable>()
    private var gen = 0
    private val density = context.resources.displayMetrics.density
    private val slop = 14f * density
    private val edgePx = 28f * density
    private val cornerPx = 32f * density

    private var phase = SwipePhase.IDLE
    private var box = Box(0f, 0f, 1f, 1f)
    private var gesture: List<NormPoint> = emptyList()
    private val raw = ArrayList<NormPoint>()
    private var drawing = false
    private var interval = TimeValues.SWIPE_INTERVAL_DEFAULT
    private var countInfinite = true
    private var countCustom = TimeValues.COUNT_DEFAULT
    private var lastCustom = TimeValues.COUNT_DEFAULT
    private var rounds = 0
    private var moveArmed = false
    private var menuOpen = false
    private var hintOn = true
    private var fieldFocus = false

    private val boxView = SwipeBoxView(context)
    private val edges = listOf("n", "s", "e", "w", "nw", "ne", "sw", "se")
    private val edgeViews = HashMap<String, View>()
    private val startButton = ImageButton(context).apply {
        setImageResource(R.drawable.ic_play)
        background = context.getDrawable(R.drawable.bg_glass_round)
        contentDescription = context.getString(R.string.cd_start)
        scaleType = android.widget.ImageView.ScaleType.CENTER_INSIDE
        onOverlayTap { onMain() }
    }
    private val menu = buildMenu()

    private var dragKind = DRAG_NONE
    private var downRawX = 0f
    private var downRawY = 0f
    private var snapshot = Box(0f, 0f, 1f, 1f)
    private var edgeName = ""
    private var longRunnable: Runnable? = null

    init {
        boxView.onSurface = { event -> onBoxEvent(event) }
        boxView.onMain = { onMain() }
        boxView.onRerecord = { rerecord() }
        boxView.onClose = { onLeave() }
        boxView.onCommitFields = { commitFields() }
        boxView.countInfinite.onOverlayTap {
            countInfinite = true
            syncCountUi()
        }
        boxView.countCustom.onOverlayTap {
            countInfinite = false
            countCustom = lastCustom
            syncCountUi()
            focusFields(true)
            boxView.countInput.requestFocus()
            showIme(boxView.countInput)
        }
        boxView.intervalInput.setOnTouchListener { v, event ->
            if (event.action == MotionEvent.ACTION_DOWN) {
                focusFields(true)
                v.requestFocus()
                showIme(v)
            }
            false
        }
        boxView.countInput.setOnTouchListener { v, event ->
            if (event.action == MotionEvent.ACTION_DOWN) {
                focusFields(true)
                v.requestFocus()
                showIme(v)
            }
            false
        }
        for (name in edges) {
            edgeViews[name] = View(context).apply {
                importantForAccessibility = View.IMPORTANT_FOR_ACCESSIBILITY_NO
                setOnTouchListener { _, event ->
                    onEdgeEvent(name, event)
                    true
                }
            }
        }
    }

    fun statusRes(): Int = when (phase) {
        SwipePhase.RECORDING -> R.string.notif_swipe_recording
        SwipePhase.PLAYING -> R.string.notif_swipe_playing
        SwipePhase.READY -> R.string.notif_swipe_ready
        SwipePhase.IDLE -> R.string.notif_swipe_idle
    }

    fun enter() {
        if (active) return
        active = true
        phase = SwipePhase.IDLE
        gesture = emptyList()
        raw.clear()
        drawing = false
        interval = TimeValues.SWIPE_INTERVAL_DEFAULT
        countInfinite = true
        rounds = 0
        moveArmed = false
        menuOpen = false
        hintOn = true
        fieldFocus = false
        val screen = host.screen()
        box = SwipeMath.initialBox(Screen(screen.width().toFloat(), screen.height().toFloat()), density)
        boxView.intervalInput.setText(TimeValues.formatSeconds(interval))
        syncCountUi()
        layout()
        onChanged()
    }

    fun exit() {
        if (!active) return
        bump()
        drawing = false
        active = false
        phase = SwipePhase.IDLE
        gesture = emptyList()
        moveArmed = false
        menuOpen = false
        boxView.clearFinger()
        host.removePrefix("s:")
    }

    fun pause() {
        if (!active) return
        val wasRec = phase == SwipePhase.RECORDING
        val wasPlay = phase == SwipePhase.PLAYING
        drawing = false
        raw.clear()
        bump()
        boxView.clearFinger()
        moveArmed = false
        menuOpen = false
        if (wasRec || gesture.size < 2) {
            gesture = emptyList()
            phase = SwipePhase.IDLE
        } else {
            phase = SwipePhase.READY
        }
        layout()
        if (wasRec || wasPlay) onChanged()
    }

    fun emergency() {
        if (!active) return
        pause()
    }

    private fun onMain() {
        when (phase) {
            SwipePhase.IDLE -> armRecording()
            SwipePhase.READY -> startPlayback()
            SwipePhase.PLAYING -> pause()
            SwipePhase.RECORDING -> Unit
        }
    }

    private fun armRecording() {
        bump()
        hintOn = false
        gesture = emptyList()
        raw.clear()
        drawing = false
        phase = SwipePhase.RECORDING
        moveArmed = false
        menuOpen = false
        boxView.clearFinger()
        layout()
        onChanged()
    }

    private fun rerecord() {
        if (phase == SwipePhase.PLAYING || phase == SwipePhase.RECORDING) return
        bump()
        gesture = emptyList()
        phase = SwipePhase.IDLE
        hintOn = false
        menuOpen = false
        moveArmed = false
        boxView.clearFinger()
        layout()
        onChanged()
    }

    private fun startPlayback() {
        if (phase != SwipePhase.READY || gesture.size < 2) return
        if (!commitFields()) return
        bump()
        phase = SwipePhase.PLAYING
        rounds = 0
        moveArmed = false
        menuOpen = false
        fieldFocus = false
        layout()
        onChanged()
        playOnce(gen)
    }

    private fun playOnce(g: Int) {
        if (!playing(g)) return
        val screen = host.screen()
        val points = gesture.map { p ->
            PlanPoint(
                (box.x + p.nx * box.w).coerceIn(0f, (screen.width() - 1).toFloat()),
                (box.y + p.ny * box.h).coerceIn(0f, (screen.height() - 1).toFloat()),
                p.tMs
            )
        }
        boxView.basePoints = gesture
        boxView.animateAlong(gesture)
        var stepped = false
        fun step() {
            if (stepped || !playing(g)) return
            stepped = true
            boxView.clearFinger()
            boxView.basePoints = gesture
            rounds++
            val limit = if (countInfinite) Int.MAX_VALUE else countCustom
            if (rounds >= limit) {
                phase = SwipePhase.READY
                layout()
                onChanged()
                return
            }
            after((interval * 1000.0).toLong()) { playOnce(g) }
        }
        var accepted = false
        val sent = gestures.swipe(points) { if (accepted) step() }
        accepted = sent
        if (!sent) {
            android.util.Log.i("StandTap", "swipe dispatch rejected")
            pause()
            onBlocked()
            return
        }
        after(gesture.last().tMs.coerceAtLeast(20L) + 800L) { step() }
    }

    private fun playing(g: Int) = active && phase == SwipePhase.PLAYING && g == gen

    private fun layout() {
        if (!active) return
        val full = phase != SwipePhase.IDLE || moveArmed
        val screen = host.screen()
        box.x = box.x.coerceIn(0f, (screen.width() - box.w).coerceAtLeast(0f))
        box.y = box.y.coerceIn(0f, (screen.height() - box.h).coerceAtLeast(0f))
        boxView.phase = phase
        boxView.moveArmed = moveArmed
        boxView.showHint = hintOn && phase == SwipePhase.IDLE
        boxView.hintText = context.getString(R.string.swipe_hint)
        boxView.basePoints = if (phase == SwipePhase.RECORDING) emptyList() else gesture
        if (phase != SwipePhase.PLAYING && !drawing) boxView.livePoints = if (drawing) raw.toList() else emptyList()
        if (drawing) boxView.livePoints = raw.toList()
        boxView.showParams = phase == SwipePhase.READY && !moveArmed
        boxView.showMain = active && phase != SwipePhase.RECORDING && !moveArmed
        boxView.mainIsPause = phase == SwipePhase.PLAYING
        boxView.showRerecord = phase == SwipePhase.READY && !moveArmed
        boxView.showClose = phase == SwipePhase.PLAYING && !moveArmed
        boxView.sync()
        host.upsert(
            "s:box", boxView,
            box.x.toInt(), box.y.toInt(), box.w.toInt().coerceAtLeast(1), box.h.toInt().coerceAtLeast(1),
            touchable = full, focusable = full && fieldFocus
        )
        if (full) {
            hideSatellites()
        } else {
            placeSatellites()
        }
        if (menuOpen) placeMenu() else host.remove("s:menu")
    }

    private fun hideSatellites() {
        host.remove("s:start")
        for (name in edges) host.remove("s:edge:$name")
    }

    private fun placeSatellites() {
        placeEdge("n", (box.x + cornerPx).toInt(), box.y.toInt(), (box.w - cornerPx * 2).toInt(), edgePx.toInt())
        placeEdge("s", (box.x + cornerPx).toInt(), (box.y + box.h - edgePx).toInt(), (box.w - cornerPx * 2).toInt(), edgePx.toInt())
        placeEdge("w", box.x.toInt(), (box.y + cornerPx).toInt(), edgePx.toInt(), (box.h - cornerPx * 2).toInt())
        placeEdge("e", (box.x + box.w - edgePx).toInt(), (box.y + cornerPx).toInt(), edgePx.toInt(), (box.h - cornerPx * 2).toInt())
        val c = cornerPx.toInt()
        placeEdge("nw", box.x.toInt(), box.y.toInt(), c, c)
        placeEdge("ne", (box.x + box.w - c).toInt(), box.y.toInt(), c, c)
        placeEdge("sw", box.x.toInt(), (box.y + box.h - c).toInt(), c, c)
        placeEdge("se", (box.x + box.w - c).toInt(), (box.y + box.h - c).toInt(), c, c)
        val place = SwipeMath.startButtonRect(box.w, box.h, density)
        val size = place[2].toInt().coerceAtLeast(1)
        val firstStart = !host.contains("s:start")
        host.upsert(
            "s:start", startButton,
            (box.x + place[0]).toInt(),
            (box.y + place[1]).toInt(),
            size, size,
            touchable = true
        )
        if (firstStart) host.bringToFront("s:start")
    }

    private fun placeEdge(name: String, x: Int, y: Int, w: Int, h: Int) {
        val view = edgeViews[name] ?: return
        if (w < 1 || h < 1) {
            host.remove("s:edge:$name")
            return
        }
        host.upsert("s:edge:$name", view, x, y, w, h, touchable = true)
    }

    private fun onBoxEvent(event: MotionEvent) {
        if (!active) return
        if (menuOpen && event.actionMasked == MotionEvent.ACTION_DOWN) {
            menuOpen = false
            layout()
            return
        }
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> onSurfaceDown(event.x, event.y, event.rawX, event.rawY)
            MotionEvent.ACTION_MOVE -> onSurfaceMove(event.x, event.y, event.rawX, event.rawY)
            MotionEvent.ACTION_UP -> onSurfaceUp(event.x, event.y)
            MotionEvent.ACTION_CANCEL -> cancelDrag()
        }
    }

    private fun onSurfaceDown(x: Float, y: Float, rawX: Float, rawY: Float) {
        if (moveArmed) {
            beginMove(rawX, rawY, DRAG_ONCE)
            return
        }
        if (phase == SwipePhase.RECORDING) {
            beginStroke(x, y)
            return
        }
        val edge = SwipeMath.hitEdge(x, y, box.w, box.h, edgePx, cornerPx)
        if (edge != null) {
            beginEdge(edge, rawX, rawY)
            return
        }
        if (phase == SwipePhase.READY) beginMove(rawX, rawY, DRAG_FREE)
    }

    private fun onSurfaceMove(x: Float, y: Float, rawX: Float, rawY: Float) {
        when (dragKind) {
            DRAG_STROKE -> addPoint(x, y, false)
            DRAG_FREE, DRAG_ONCE -> dragBy(rawX, rawY)
            DRAG_EDGE -> resizeBy(rawX, rawY)
        }
    }

    private fun onSurfaceUp(x: Float, y: Float) {
        when (dragKind) {
            DRAG_STROKE -> {
                addPoint(x, y, true)
                finishStroke()
            }
            DRAG_ONCE -> {
                moveArmed = false
                dragKind = DRAG_NONE
                layout()
            }
            DRAG_FREE -> dragKind = DRAG_NONE
            DRAG_EDGE -> endEdge()
            else -> dragKind = DRAG_NONE
        }
    }

    private fun onEdgeEvent(name: String, event: MotionEvent) {
        if (!active || phase == SwipePhase.RECORDING || moveArmed) return
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                if (menuOpen) {
                    menuOpen = false
                    layout()
                    return
                }
                beginEdge(name, event.rawX, event.rawY)
            }
            MotionEvent.ACTION_MOVE -> if (dragKind == DRAG_EDGE) resizeBy(event.rawX, event.rawY)
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> if (dragKind == DRAG_EDGE) endEdge()
        }
    }

    private fun beginStroke(x: Float, y: Float) {
        if (drawing) return
        drawing = true
        dragKind = DRAG_STROKE
        raw.clear()
        addPoint(x, y, true)
        longRunnable?.let { handler.removeCallbacks(it) }
        val timeout = Runnable { if (drawing) finishStroke() }
        longRunnable = timeout
        handler.postDelayed(timeout, 10_000L)
    }

    private fun addPoint(x: Float, y: Float, force: Boolean) {
        val nx = (x / box.w).coerceIn(0f, 1f)
        val ny = (y / box.h).coerceIn(0f, 1f)
        val prev = raw.lastOrNull()
        if (!force && prev != null) {
            val dx = (nx - prev.nx) * box.w
            val dy = (ny - prev.ny) * box.h
            if (hypot(dx, dy) < 1.5f) return
        }
        val t = if (raw.isEmpty()) 0L else SystemClock.uptimeMillis() - strokeT0
        if (raw.isEmpty()) strokeT0 = SystemClock.uptimeMillis()
        raw.add(NormPoint(nx, ny, if (raw.isEmpty()) 0L else (SystemClock.uptimeMillis() - strokeT0)))
        boxView.livePoints = raw.toList()
        boxView.invalidate()
    }

    private var strokeT0 = 0L

    private fun finishStroke() {
        if (!drawing && dragKind != DRAG_STROKE) return
        drawing = false
        dragKind = DRAG_NONE
        longRunnable?.let { handler.removeCallbacks(it) }
        val samples = raw.toList()
        raw.clear()
        val length = pathPixels(samples)
        if (samples.size < 2 || length < 12f) {
            gesture = emptyList()
            phase = SwipePhase.IDLE
            boxView.livePoints = emptyList()
            flashBox()
        } else {
            val t0 = samples.first().tMs
            gesture = samples.map { it.copy(tMs = (it.tMs - t0).coerceAtLeast(0L)) }
            phase = SwipePhase.READY
            boxView.intervalInput.setText(TimeValues.formatSeconds(interval))
            syncCountUi()
        }
        layout()
        onChanged()
    }

    private fun pathPixels(points: List<NormPoint>): Float {
        var n = 0f
        for (i in 1 until points.size) {
            val dx = (points[i].nx - points[i - 1].nx) * box.w
            val dy = (points[i].ny - points[i - 1].ny) * box.h
            n += hypot(dx, dy)
        }
        return n
    }

    private fun beginEdge(name: String, rawX: Float, rawY: Float) {
        dragKind = DRAG_EDGE
        edgeName = name
        downRawX = rawX
        downRawY = rawY
        snapshot = box.copyBox()
        longRunnable?.let { handler.removeCallbacks(it) }
        val hold = Runnable {
            if (dragKind == DRAG_EDGE) {
                dragKind = DRAG_NONE
                openMenu(rawX, rawY)
            }
        }
        longRunnable = hold
        handler.postDelayed(hold, 2000L)
    }

    private fun resizeBy(rawX: Float, rawY: Float) {
        val dx = rawX - downRawX
        val dy = rawY - downRawY
        if (dragKind == DRAG_EDGE && hypot(dx, dy) > slop) {
            longRunnable?.let { handler.removeCallbacks(it) }
            if (phase == SwipePhase.PLAYING) {
                dragKind = DRAG_NONE
                return
            }
        }
        if (dragKind != DRAG_EDGE || phase == SwipePhase.PLAYING) return
        if (hypot(dx, dy) <= slop && longRunnable != null) return
        val screen = host.screen()
        box = SwipeMath.resizeBox(
            snapshot, edgeName, dx, dy,
            Screen(screen.width().toFloat(), screen.height().toFloat()),
            120f * density, 8f * density
        )
        layout()
    }

    private fun endEdge() {
        longRunnable?.let { handler.removeCallbacks(it) }
        dragKind = DRAG_NONE
    }

    private fun beginMove(rawX: Float, rawY: Float, kind: Int) {
        dragKind = kind
        downRawX = rawX
        downRawY = rawY
        snapshot = box.copyBox()
    }

    private fun dragBy(rawX: Float, rawY: Float) {
        val dx = rawX - downRawX
        val dy = rawY - downRawY
        if (hypot(dx, dy) < slop && dragKind == DRAG_FREE) return
        val screen = host.screen()
        box = SwipeMath.moveBox(snapshot, dx, dy, Screen(screen.width().toFloat(), screen.height().toFloat()), 8f * density)
        layout()
    }

    private fun cancelDrag() {
        longRunnable?.let { handler.removeCallbacks(it) }
        if (dragKind == DRAG_STROKE) finishStroke()
        dragKind = DRAG_NONE
    }

    private fun openMenu(rawX: Float, rawY: Float) {
        menuOpen = true
        menuX = rawX
        menuY = rawY
        layout()
    }

    private var menuX = 0f
    private var menuY = 0f

    private fun placeMenu() {
        menu.measure(
            View.MeasureSpec.makeMeasureSpec(dp(280), View.MeasureSpec.AT_MOST),
            View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED)
        )
        val mw = menu.measuredWidth.coerceAtLeast(dp(180))
        val mh = menu.measuredHeight.coerceAtLeast(dp(68))
        val screen = host.screen()
        var x = (menuX - mw / 2f).toInt()
        var y = (menuY - mh - dp(18)).toInt()
        if (y < 8) y = (menuY + dp(18)).toInt()
        x = x.coerceIn(8, (screen.width() - mw - 8).coerceAtLeast(8))
        y = y.coerceIn(8, (screen.height() - mh - 8).coerceAtLeast(8))
        host.upsert("s:menu", menu, x, y, mw, mh, touchable = true, watchOutside = true)
    }

    private fun buildMenu(): LinearLayout {
        val row = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            background = context.getDrawable(R.drawable.bg_panel)
            setPadding(dp(12), dp(12), dp(12), dp(12))
            setOnTouchListener { _, event ->
                if (event.action == MotionEvent.ACTION_OUTSIDE) {
                    menuOpen = false
                    host.remove("s:menu")
                    true
                } else false
            }
        }
        row.addView(menuButton(R.drawable.ic_undo, R.string.cd_cancel_mode) { onLeave() }, gap(0))
        row.addView(menuButton(R.drawable.ic_pause, R.string.cd_pause) {
            menuOpen = false
            pause()
        }, gap(dp(12)))
        row.addView(menuButton(R.drawable.ic_move, R.string.cd_move) {
            menuOpen = false
            moveArmed = true
            layout()
        }, gap(dp(12)))
        return row
    }

    private fun menuButton(icon: Int, cd: Int, click: () -> Unit): ImageButton {
        return ImageButton(context).apply {
            setImageResource(icon)
            contentDescription = context.getString(cd)
            background = context.getDrawable(R.drawable.bg_glass_round)
            onOverlayTap(click)
        }
    }

    private fun gap(start: Int): LinearLayout.LayoutParams {
        return LinearLayout.LayoutParams(dp(56), dp(56)).apply { marginStart = start }
    }

    private fun commitFields(): Boolean {
        val parsed = TimeValues.parseSwipeInterval(boxView.intervalInput.text?.toString().orEmpty())
        if (parsed == null) {
            flash(boxView.intervalInput)
            boxView.intervalInput.setText(TimeValues.formatSeconds(interval))
            return false
        }
        interval = parsed
        boxView.intervalInput.setText(TimeValues.formatSeconds(parsed))
        if (countInfinite) return true
        val count = TimeValues.parseCount(boxView.countInput.text?.toString().orEmpty())
        if (count == null) {
            flash(boxView.countInput)
            boxView.countInput.setText(countCustom.toString())
            return false
        }
        countCustom = count
        lastCustom = count
        return true
    }

    private fun syncCountUi() {
        boxView.countInfinite.setBackgroundResource(if (countInfinite) R.drawable.bg_seg_on else R.drawable.bg_field)
        boxView.countInfinite.setTextColor(if (countInfinite) 0xFF1C1C1E.toInt() else Color.WHITE)
        boxView.countCustom.setBackgroundResource(if (countInfinite) R.drawable.bg_field else R.drawable.bg_seg_on)
        boxView.countInput.visibility = if (countInfinite) View.GONE else View.VISIBLE
        if (!countInfinite && !boxView.countInput.hasFocus()) {
            boxView.countInput.setText(countCustom.toString())
        }
    }

    private fun focusFields(focus: Boolean) {
        fieldFocus = focus
        if (active) layout()
    }

    private fun showIme(view: View) {
        val imm = context.getSystemService(InputMethodManager::class.java)
        view.post { imm.showSoftInput(view, InputMethodManager.SHOW_IMPLICIT) }
    }

    private fun flash(view: View) {
        view.animate().cancel()
        view.scaleX = 1.06f
        view.scaleY = 1.06f
        view.animate().scaleX(1f).scaleY(1f).setDuration(280).start()
    }

    private fun flashBox() {
        boxView.animate().cancel()
        boxView.alpha = 0.55f
        boxView.animate().alpha(1f).setDuration(280).start()
    }

    private fun bump() {
        gen++
        pending.forEach { handler.removeCallbacks(it) }
        pending.clear()
        longRunnable?.let { handler.removeCallbacks(it) }
        longRunnable = null
        boxView.clearFinger()
    }

    private fun after(delay: Long, block: () -> Unit) {
        val runnable = Runnable { block() }
        pending.add(runnable)
        handler.postDelayed(runnable, delay.coerceAtLeast(0L))
    }

    private fun dp(v: Int) = (v * density + 0.5f).toInt()

    companion object {
        private const val DRAG_NONE = 0
        private const val DRAG_STROKE = 1
        private const val DRAG_FREE = 2
        private const val DRAG_ONCE = 3
        private const val DRAG_EDGE = 4
    }
}

package app.standtap.overlay

import android.animation.ValueAnimator
import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RectF
import android.util.TypedValue
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.inputmethod.EditorInfo
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import app.standtap.R
import app.standtap.engine.NormPoint
import app.standtap.engine.SwipeMath
import kotlin.math.min

enum class SwipePhase { IDLE, RECORDING, READY, PLAYING }

class SwipeBoxView(context: Context) : FrameLayout(context) {
    var phase = SwipePhase.IDLE
    var showHint = false
    var hintText = ""
    var basePoints: List<NormPoint> = emptyList()
    var livePoints: List<NormPoint> = emptyList()
    var moveArmed = false
    var showParams = false
    var showMain = false
    var mainIsPause = false
    var showRerecord = false
    var showClose = false

    var onSurface: ((MotionEvent) -> Unit)? = null
    var onMain: (() -> Unit)? = null
    var onRerecord: (() -> Unit)? = null
    var onClose: (() -> Unit)? = null
    var onCommitFields: (() -> Unit)? = null

    val intervalInput: EditText
    val countInput: EditText
    val countInfinite: TextView
    val countCustom: View
    private val params: LinearLayout
    private val mainButton: ImageButton
    private val rerecordButton: ImageButton
    private val closeButton: ImageButton
    private var finger: NormPoint? = null
    private var fingerAnim: ValueAnimator? = null

    private val fill = Paint(Paint.ANTI_ALIAS_FLAG)
    private val stroke = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
    }
    private val pathPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        style = Paint.Style.STROKE
        strokeCap = Paint.Cap.ROUND
        strokeJoin = Paint.Join.ROUND
    }
    private val hintBg = Paint(Paint.ANTI_ALIAS_FLAG)
    private val hintPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.WHITE
        textAlign = Paint.Align.CENTER
        textSize = 14f * resources.displayMetrics.density
        isFakeBoldText = true
    }
    private val fingerPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }
    private val density = resources.displayMetrics.density

    init {
        setWillNotDraw(false)
        setBackgroundColor(Color.TRANSPARENT)
        params = buildParams()
        addView(params, LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT))
        intervalInput = params.findViewWithTag("interval")
        countInput = params.findViewWithTag("count")
        countInfinite = params.findViewWithTag("inf")
        countCustom = params.findViewWithTag("custom")
        rerecordButton = glassButton(R.drawable.ic_undo, R.string.cd_rerecord) { onRerecord?.invoke() }
        mainButton = glassButton(R.drawable.ic_play, R.string.cd_start) { onMain?.invoke() }
        closeButton = glassButton(R.drawable.ic_close, R.string.cd_close) { onClose?.invoke() }
        addView(rerecordButton)
        addView(mainButton)
        addView(closeButton)
    }

    fun sync() {
        val pauseIcon = mainIsPause
        mainButton.setImageResource(if (pauseIcon) R.drawable.ic_pause else R.drawable.ic_play)
        mainButton.contentDescription = context.getString(if (pauseIcon) R.string.cd_pause else R.string.cd_start)
        params.visibility = if (showParams) VISIBLE else GONE
        mainButton.visibility = if (showMain) VISIBLE else GONE
        rerecordButton.visibility = if (showRerecord) VISIBLE else GONE
        closeButton.visibility = if (showClose) VISIBLE else GONE
        invalidate()
        requestLayout()
    }

    fun animateAlong(points: List<NormPoint>) {
        fingerAnim?.cancel()
        if (points.size < 2) return
        val dur = points.last().tMs.coerceAtLeast(16L)
        fingerAnim = ValueAnimator.ofFloat(0f, dur.toFloat()).apply {
            duration = dur
            addUpdateListener { animator ->
                val t = (animator.animatedValue as Float).toLong()
                finger = pointAt(points, t)
                livePoints = partial(points, t)
                invalidate()
            }
            start()
        }
    }

    fun clearFinger() {
        fingerAnim?.cancel()
        fingerAnim = null
        finger = null
        livePoints = emptyList()
        invalidate()
    }

    private var touchOnControl = false

    override fun onInterceptTouchEvent(ev: MotionEvent): Boolean {
        when (ev.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                touchOnControl = hitControl(ev.x, ev.y)
                return false
            }
            MotionEvent.ACTION_CANCEL -> {
                touchOnControl = false
                return false
            }
        }
        return !touchOnControl
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        onSurface?.invoke(event)
        return true
    }

    override fun onLayout(changed: Boolean, left: Int, top: Int, right: Int, bottom: Int) {
        val w = right - left
        val h = bottom - top
        val place = SwipeMath.startButtonRect(w.toFloat(), h.toFloat(), density)
        val insetLeft = place[0].toInt()
        val insetTop = place[1].toInt()
        val button = place[2].toInt().coerceAtLeast(1)
        val compact = w < dp(260) || h < dp(210)
        val small = if (compact) dp(44) else dp(52)
        val gap = dp(10)
        val edgeInset = if (compact) dp(8) else dp(16)
        params.measure(
            MeasureSpec.makeMeasureSpec((w - edgeInset * 2).coerceAtLeast(dp(40)), MeasureSpec.AT_MOST),
            MeasureSpec.makeMeasureSpec(h, MeasureSpec.AT_MOST)
        )
        params.layout(edgeInset, edgeInset, edgeInset + params.measuredWidth, edgeInset + params.measuredHeight)
        var x = insetLeft + button
        val y = insetTop + button
        if (closeButton.visibility == VISIBLE) {
            closeButton.measure(spec(button), spec(button))
            closeButton.layout(x - button, y - button, x, y)
            x -= button + gap
        }
        if (mainButton.visibility == VISIBLE) {
            mainButton.measure(spec(button), spec(button))
            mainButton.layout(x - button, y - button, x, y)
            x -= button + gap
        }
        if (rerecordButton.visibility == VISIBLE) {
            rerecordButton.measure(spec(small), spec(small))
            val topY = y - button + (button - small) / 2
            rerecordButton.layout(x - small, topY, x, topY + small)
        }
    }

    override fun onDraw(canvas: Canvas) {
        val rect = RectF(dp(1).toFloat(), dp(1).toFloat(), width - dp(1).toFloat(), height - dp(1).toFloat())
        val radius = dp(28).toFloat()
        fill.color = 0x14FFFFFF
        canvas.drawRoundRect(rect, radius, radius, fill)
        stroke.strokeWidth = dp(2).toFloat()
        stroke.color = when {
            moveArmed -> 0xD9FFFFFF.toInt()
            phase == SwipePhase.PLAYING -> 0xE65ADC8C.toInt()
            phase == SwipePhase.RECORDING -> 0xD9FFC478.toInt()
            else -> 0x6BFFFFFF
        }
        canvas.drawRoundRect(rect, radius, radius, stroke)
        val inner = RectF(rect.left + dp(6), rect.top + dp(6), rect.right - dp(6), rect.bottom - dp(6))
        stroke.strokeWidth = dp(8).toFloat()
        stroke.color = when (phase) {
            SwipePhase.PLAYING -> 0x4840AA5A
            SwipePhase.RECORDING -> 0x38FFA028
            else -> 0x1AFFFFFF
        }
        canvas.drawRoundRect(inner, radius, radius, stroke)
        drawPath(canvas, basePoints, 0x6BFFFFFF, dp(3).toFloat())
        drawPath(canvas, livePoints, Color.WHITE, dp(3.5f).toInt().toFloat())
        finger?.let {
            canvas.drawCircle(it.nx * width, it.ny * height, dp(11).toFloat(), fingerPaint)
        }
        if (showHint && hintText.isNotEmpty() && phase == SwipePhase.IDLE) {
            val y = height * 0.22f
            val pad = dp(12).toFloat()
            val textW = hintPaint.measureText(hintText).coerceAtMost(width - pad * 4)
            hintBg.color = 0x8C12141A.toInt()
            val box = RectF(
                (width - textW) / 2f - pad,
                y - hintPaint.textSize,
                (width + textW) / 2f + pad,
                y + dp(8)
            )
            canvas.drawRoundRect(box, dp(12).toFloat(), dp(12).toFloat(), hintBg)
            canvas.drawText(hintText, width / 2f, y, hintPaint)
        }
    }

    private fun drawPath(canvas: Canvas, points: List<NormPoint>, color: Int, widthPx: Float) {
        if (points.size < 2) return
        pathPaint.color = color
        pathPaint.strokeWidth = widthPx
        for (i in 1 until points.size) {
            val a = points[i - 1]
            val b = points[i]
            canvas.drawLine(a.nx * width, a.ny * height, b.nx * width, b.ny * height, pathPaint)
        }
    }

    private fun hitControl(x: Float, y: Float): Boolean {
        for (child in listOf(params, mainButton, rerecordButton, closeButton)) {
            if (child.visibility != VISIBLE) continue
            if (x >= child.left && x <= child.right && y >= child.top && y <= child.bottom) return true
        }
        return false
    }

    private fun buildParams(): LinearLayout {
        val root = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(Color.TRANSPARENT)
        }
        val intervalRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            background = context.getDrawable(R.drawable.bg_seg)
            setPadding(dp(8), dp(8), dp(8), dp(8))
        }
        intervalRow.addView(ImageView(context).apply {
            setImageResource(R.drawable.ic_interval)
            contentDescription = context.getString(R.string.cd_interval)
        }, dp(28), dp(28))
        intervalRow.addView(EditText(context).apply {
            tag = "interval"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 18f)
            gravity = Gravity.CENTER
            background = context.getDrawable(R.drawable.bg_field)
            inputType = android.text.InputType.TYPE_CLASS_NUMBER or android.text.InputType.TYPE_NUMBER_FLAG_DECIMAL
            imeOptions = EditorInfo.IME_ACTION_DONE
            importantForAutofill = IMPORTANT_FOR_AUTOFILL_NO
            setOnEditorActionListener { _, action, _ ->
                if (action == EditorInfo.IME_ACTION_DONE) {
                    onCommitFields?.invoke()
                    clearFocus()
                    true
                } else false
            }
        }, LinearLayout.LayoutParams(dp(76), dp(44)).apply { marginStart = dp(8) })
        root.addView(intervalRow, LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT))

        val countRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            background = context.getDrawable(R.drawable.bg_seg)
            setPadding(dp(8), dp(8), dp(8), dp(8))
        }
        countRow.addView(ImageView(context).apply {
            setImageResource(R.drawable.ic_count)
            contentDescription = context.getString(R.string.cd_count)
        }, dp(28), dp(28))
        countRow.addView(TextView(context).apply {
            tag = "inf"
            text = "∞"
            gravity = Gravity.CENTER
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 20f)
            setTextColor(0xFF1C1C1E.toInt())
            background = context.getDrawable(R.drawable.bg_seg_on)
            contentDescription = context.getString(R.string.cd_unlimited)
        }, LinearLayout.LayoutParams(dp(64), dp(44)).apply { marginStart = dp(8) })
        countRow.addView(FrameLayout(context).apply {
            tag = "custom"
            background = context.getDrawable(R.drawable.bg_field)
            contentDescription = context.getString(R.string.cd_custom)
            addView(ImageView(context).apply {
                setImageResource(R.drawable.ic_empty_box)
                importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO
            }, FrameLayout.LayoutParams(dp(22), dp(16), Gravity.CENTER))
        }, LinearLayout.LayoutParams(dp(64), dp(44)).apply { marginStart = dp(6) })
        val countWrap = LinearLayout.LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT)
        countWrap.topMargin = dp(8)
        root.addView(countRow, countWrap)
        root.addView(EditText(context).apply {
            tag = "count"
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 18f)
            gravity = Gravity.END or Gravity.CENTER_VERTICAL
            background = context.getDrawable(R.drawable.bg_field)
            inputType = android.text.InputType.TYPE_CLASS_NUMBER
            imeOptions = EditorInfo.IME_ACTION_DONE
            importantForAutofill = IMPORTANT_FOR_AUTOFILL_NO
            setPadding(dp(12), 0, dp(12), 0)
            visibility = GONE
            setOnEditorActionListener { _, action, _ ->
                if (action == EditorInfo.IME_ACTION_DONE) {
                    onCommitFields?.invoke()
                    clearFocus()
                    true
                } else false
            }
        }, LinearLayout.LayoutParams(dp(160), dp(44)).apply { topMargin = dp(8) })
        return root
    }

    private fun glassButton(icon: Int, cd: Int, click: () -> Unit): ImageButton {
        return ImageButton(context).apply {
            setImageResource(icon)
            contentDescription = context.getString(cd)
            background = context.getDrawable(R.drawable.bg_glass_round)
            scaleType = ImageView.ScaleType.CENTER_INSIDE
            setPadding(dp(16), dp(16), dp(16), dp(16))
            onOverlayTap(click)
        }
    }

    private fun spec(px: Int) = MeasureSpec.makeMeasureSpec(px, MeasureSpec.EXACTLY)
    private fun dp(v: Int) = (v * density + 0.5f).toInt()
    private fun dp(v: Float) = (v * density + 0.5f).toInt()

    companion object {
        fun pointAt(points: List<NormPoint>, t: Long): NormPoint {
            if (points.isEmpty()) return NormPoint(0f, 0f, 0L)
            if (t <= points.first().tMs) return points.first()
            for (i in 1 until points.size) {
                if (t <= points[i].tMs) {
                    val a = points[i - 1]
                    val b = points[i]
                    val span = (b.tMs - a.tMs).coerceAtLeast(1L)
                    val u = (t - a.tMs).toFloat() / span.toFloat()
                    return NormPoint(
                        a.nx + (b.nx - a.nx) * u,
                        a.ny + (b.ny - a.ny) * u,
                        t
                    )
                }
            }
            return points.last()
        }

        fun partial(points: List<NormPoint>, t: Long): List<NormPoint> {
            val out = ArrayList<NormPoint>()
            for (p in points) {
                if (p.tMs <= t) out.add(p) else break
            }
            val tip = pointAt(points, t)
            val last = out.lastOrNull()
            if (last == null || kotlin.math.abs(last.nx - tip.nx) > 0.0001f || kotlin.math.abs(last.ny - tip.ny) > 0.0001f) {
                out.add(tip)
            }
            return out
        }
    }
}

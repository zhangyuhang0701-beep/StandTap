package app.standtap.overlay

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.RadialGradient
import android.graphics.Shader
import android.util.TypedValue
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.widget.FrameLayout
import android.widget.LinearLayout
import android.widget.TextView
import app.standtap.R
import kotlin.math.min

class DotView(context: Context) : View(context) {
    enum class Speck { RED, WHITE, GREEN, WARN }

    var speck = Speck.RED
        set(value) {
            field = value
            invalidate()
        }

    var onPointer: ((MotionEvent) -> Unit)? = null

    private val fill = Paint(Paint.ANTI_ALIAS_FLAG)
    private val speckPaint = Paint(Paint.ANTI_ALIAS_FLAG)
    private val density = resources.displayMetrics.density

    init {
        contentDescription = context.getString(R.string.cd_dot)
    }

    override fun onDraw(canvas: Canvas) {
        val r = min(width, height) / 2f
        if (r <= 0f) return
        fill.shader = RadialGradient(
            r, r, r,
            intArrayOf(0x85FFFFFF.toInt(), 0x57FFFFFF, 0x29FFFFFF, 0x14FFFFFF),
            floatArrayOf(0f, 0.42f, 0.78f, 1f),
            Shader.TileMode.CLAMP
        )
        canvas.drawCircle(r, r, r, fill)
        speckPaint.color = when (speck) {
            Speck.RED -> 0xFFE14B54.toInt()
            Speck.WHITE -> Color.WHITE
            Speck.GREEN -> 0xFF22B15A.toInt()
            Speck.WARN -> 0xFFFF9F0A.toInt()
        }
        canvas.drawCircle(r, r, 3f * density, speckPaint)
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        onPointer?.invoke(event)
        return true
    }
}

class LineLayer(context: Context) : View(context) {
    var segments: List<FloatArray> = emptyList()
        set(value) {
            field = value
            invalidate()
        }

    private val paint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = 0x73E6E6F0
        strokeWidth = 2f * resources.displayMetrics.density
        strokeCap = Paint.Cap.ROUND
    }

    init {
        importantForAccessibility = IMPORTANT_FOR_ACCESSIBILITY_NO
        setWillNotDraw(false)
    }

    override fun onDraw(canvas: Canvas) {
        for (seg in segments) {
            if (seg.size < 4) continue
            canvas.drawLine(seg[0], seg[1], seg[2], seg[3], paint)
        }
    }
}

class DelayChip(context: Context) : FrameLayout(context) {
    val label: TextView
    val editor: android.widget.EditText
    private val unit: TextView
    private val editRow: LinearLayout

    val isEditing: Boolean get() = editRow.visibility == VISIBLE

    init {
        background = context.getDrawable(R.drawable.bg_delay)
        label = TextView(context).apply {
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
            gravity = Gravity.CENTER
            setPadding(dp(10), dp(6), dp(10), dp(6))
        }
        editor = android.widget.EditText(context).apply {
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
            gravity = Gravity.CENTER
            background = null
            inputType = android.text.InputType.TYPE_CLASS_NUMBER
            filters = arrayOf(DigitsOnlyFilter(4))
            imeOptions = android.view.inputmethod.EditorInfo.IME_ACTION_DONE
            importantForAutofill = IMPORTANT_FOR_AUTOFILL_NO
            minWidth = 0
            setPadding(0, 0, 0, 0)
        }
        unit = TextView(context).apply {
            text = context.getString(R.string.unit_seconds)
            setTextColor(Color.WHITE)
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
            gravity = Gravity.CENTER
        }
        editRow = LinearLayout(context).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER
            visibility = GONE
        }
        editRow.addView(editor, LinearLayout.LayoutParams(0, dp(40), 1f))
        editRow.addView(unit, LinearLayout.LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.MATCH_PARENT).apply {
            marginStart = dp(1)
            marginEnd = dp(4)
        })

        addView(label, LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT, Gravity.CENTER))
        addView(editRow, LayoutParams(dp(78), dp(40), Gravity.CENTER))
    }

    fun showText(text: String) {
        editRow.visibility = GONE
        label.visibility = VISIBLE
        label.text = text
    }

    fun showEditor() {
        label.visibility = GONE
        editRow.visibility = VISIBLE
    }

    private fun dp(v: Int): Int = (v * resources.displayMetrics.density + 0.5f).toInt()
}

class DeleteMark(context: Context) : View(context) {
    private val disc = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }
    private val cross = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = 0xFF222222.toInt()
        strokeWidth = 2f * resources.displayMetrics.density
        strokeCap = Paint.Cap.ROUND
    }

    init {
        contentDescription = context.getString(R.string.cd_delete)
    }

    override fun onDraw(canvas: Canvas) {
        val cx = width / 2f
        val cy = height / 2f
        val r = 9f * resources.displayMetrics.density
        canvas.drawCircle(cx, cy, r, disc)
        val d = 4f * resources.displayMetrics.density
        canvas.drawLine(cx - d, cy - d, cx + d, cy + d, cross)
        canvas.drawLine(cx + d, cy - d, cx - d, cy + d, cross)
    }
}

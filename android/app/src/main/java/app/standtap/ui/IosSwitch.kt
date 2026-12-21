package app.standtap.ui

import android.content.Context
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.util.AttributeSet
import android.view.MotionEvent
import android.view.View
import app.standtap.R

class IosSwitch @JvmOverloads constructor(
    context: Context,
    attrs: AttributeSet? = null,
    defStyle: Int = 0
) : View(context, attrs, defStyle) {

    var checked: Boolean = true
        set(value) {
            field = value
            invalidate()
        }

    var onChanged: ((Boolean) -> Unit)? = null

    private val track = Paint(Paint.ANTI_ALIAS_FLAG)
    private val knob = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.WHITE }
    private val density = resources.displayMetrics.density

    override fun onMeasure(widthMeasureSpec: Int, heightMeasureSpec: Int) {
        setMeasuredDimension((51f * density).toInt(), (31f * density).toInt())
    }

    override fun onDraw(canvas: Canvas) {
        val h = height.toFloat()
        val r = h / 2f
        track.color = if (checked) context.getColor(R.color.switch_on) else 0xFFE5E5EA.toInt()
        canvas.drawRoundRect(0f, 0f, width.toFloat(), h, r, r, track)
        val knobR = r - 2f * density
        val cx = if (checked) width - 2f * density - knobR else 2f * density + knobR
        knob.setShadowLayer(2f * density, 0f, 1f, 0x40000000)
        canvas.drawCircle(cx, h / 2f, knobR, knob)
    }

    override fun onTouchEvent(event: MotionEvent): Boolean {
        if (event.action == MotionEvent.ACTION_UP) {
            checked = !checked
            onChanged?.invoke(checked)
        }
        return true
    }
}

package app.standtap.overlay

import android.util.Log
import android.view.MotionEvent
import android.view.View
import kotlin.math.hypot

/**
 * Overlay windows often never turn a touch into a click, especially on Xiaomi.
 * Handle the finger directly so Start still runs.
 */
fun View.onOverlayTap(action: () -> Unit) {
    isClickable = true
    var downX = 0f
    var downY = 0f
    var fired = false
    setOnTouchListener { v, event ->
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                fired = false
                downX = event.x
                downY = event.y
                v.isPressed = true
                true
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                v.isPressed = false
                val slop = 48f * resources.displayMetrics.density
                val near = hypot(event.x - downX, event.y - downY) <= slop
                val inside = event.x >= -slop && event.y >= -slop &&
                    event.x <= v.width + slop && event.y <= v.height + slop
                if (!fired && near && inside) {
                    fired = true
                    Log.i(TAG, "overlay tap ${v.contentDescription}")
                    action()
                }
                true
            }
            else -> true
        }
    }
}

private const val TAG = "StandTap"

package app.standtap.overlay

import android.content.Context
import android.graphics.Path
import android.graphics.PixelFormat
import android.graphics.Rect
import android.graphics.Region
import android.os.Build
import android.util.Log
import android.view.Gravity
import android.view.View
import android.view.WindowManager
import kotlin.math.min

/**
 * Accessibility overlays only. Touchable windows stay the size of a control,
 * or the size of the swipe box once that box must hold touches.
 * A full-screen layer, when used for connector lines, is never touchable.
 */
class WindowHost(context: Context) {
    private val wm = context.getSystemService(Context.WINDOW_SERVICE) as WindowManager
    private val held = LinkedHashMap<String, Held>()

    private class Held(
        val view: View,
        val params: WindowManager.LayoutParams,
        var touchable: Boolean,
        var focusable: Boolean,
        var watchOutside: Boolean
    )

    fun screen(): Rect {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            wm.currentWindowMetrics.bounds
        } else {
            val point = android.graphics.Point()
            @Suppress("DEPRECATION")
            wm.defaultDisplay.getRealSize(point)
            Rect(0, 0, point.x, point.y)
        }
    }

    fun upsert(
        key: String,
        view: View,
        x: Int,
        y: Int,
        w: Int,
        h: Int,
        touchable: Boolean,
        focusable: Boolean = false,
        watchOutside: Boolean = false,
        circleTouch: Boolean = false
    ) {
        val width = w.coerceAtLeast(1)
        val height = h.coerceAtLeast(1)
        val existing = held[key]
        if (existing == null || existing.view !== view) {
            if (existing != null) remove(key)
            val params = baseParams(width, height, touchable, focusable, watchOutside).apply {
                this.x = x
                this.y = y
            }
            try {
                wm.addView(view, params)
                held[key] = Held(view, params, touchable, focusable, watchOutside)
                if (circleTouch) attachCircle(view)
            } catch (t: Throwable) {
                Log.e(TAG, "addView $key failed", t)
            }
            return
        }
        val params = existing.params
        val flagsChanged = existing.touchable != touchable ||
            existing.focusable != focusable ||
            existing.watchOutside != watchOutside
        if (flagsChanged) {
            params.flags = flags(touchable, focusable, watchOutside)
            existing.touchable = touchable
            existing.focusable = focusable
            existing.watchOutside = watchOutside
        }
        if (flagsChanged || params.x != x || params.y != y || params.width != width || params.height != height) {
            params.x = x
            params.y = y
            params.width = width
            params.height = height
            try {
                wm.updateViewLayout(view, params)
            } catch (t: Throwable) {
                Log.e(TAG, "update $key failed", t)
            }
        }
    }

    fun contains(key: String): Boolean = held.containsKey(key)

    /** Re-add so this control stays above a not-touchable layer. Not for use mid-gesture. */
    fun bringToFront(key: String) {
        val item = held[key] ?: return
        try {
            wm.removeView(item.view)
            wm.addView(item.view, item.params)
        } catch (t: Throwable) {
            Log.e(TAG, "bringToFront $key failed", t)
        }
    }

    fun remove(key: String) {
        val item = held.remove(key) ?: return
        try {
            wm.removeView(item.view)
        } catch (_: Throwable) {
        }
    }

    fun removePrefix(prefix: String) {
        held.keys.filter { it.startsWith(prefix) }.toList().forEach { remove(it) }
    }

    fun removeAll() {
        held.keys.toList().forEach { remove(it) }
    }

    private fun attachCircle(view: View) {
        if (Build.VERSION.SDK_INT < 33) return
        view.addOnLayoutChangeListener { v, left, top, right, bottom, _, _, _, _ ->
            applyCircle(v, right - left, bottom - top)
        }
    }

    private fun applyCircle(view: View, w: Int, h: Int) {
        if (Build.VERSION.SDK_INT < 33 || w <= 0 || h <= 0) return
        val surface = view.rootSurfaceControl ?: return
        val clip = Region(0, 0, w, h)
        val path = Path().apply {
            addCircle(w / 2f, h / 2f, min(w, h) / 2f, Path.Direction.CW)
        }
        val region = Region()
        region.setPath(path, clip)
        surface.setTouchableRegion(region)
    }

    private fun baseParams(
        w: Int,
        h: Int,
        touchable: Boolean,
        focusable: Boolean,
        watchOutside: Boolean
    ): WindowManager.LayoutParams {
        return WindowManager.LayoutParams(
            w,
            h,
            WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY,
            flags(touchable, focusable, watchOutside),
            PixelFormat.TRANSLUCENT
        ).apply {
            gravity = Gravity.TOP or Gravity.START
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                layoutInDisplayCutoutMode =
                    WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            }
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                fitInsetsTypes = 0
                setFitInsetsIgnoringVisibility(true)
            }
            softInputMode = WindowManager.LayoutParams.SOFT_INPUT_ADJUST_PAN
        }
    }

    private fun flags(touchable: Boolean, focusable: Boolean, watchOutside: Boolean): Int {
        var flags = WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN or
            WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS or
            WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED
        if (!focusable) flags = flags or WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
        if (touchable) {
            // Focusable windows are touch-modal unless this is set. Outside taps must pass through.
            flags = flags or WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL
        } else {
            flags = flags or WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE
        }
        if (watchOutside) flags = flags or WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH
        return flags
    }

    companion object {
        private const val TAG = "StandTap"
    }
}

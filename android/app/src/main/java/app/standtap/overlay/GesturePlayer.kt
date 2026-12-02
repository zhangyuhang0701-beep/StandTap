package app.standtap.overlay

import android.accessibilityservice.AccessibilityService
import android.accessibilityservice.GestureDescription
import android.graphics.Path
import android.os.Handler
import android.os.Looper
import android.util.Log
import app.standtap.engine.PlanPoint
import app.standtap.engine.planGesture

class GesturePlayer(private val service: AccessibilityService) {
    private val handler = Handler(Looper.getMainLooper())

    fun tap(x: Float, y: Float, onFinished: (Boolean) -> Unit): Boolean {
        if (x < 0f || y < 0f) {
            onFinished(false)
            return false
        }
        val path = Path().apply { moveTo(x, y) }
        val stroke = GestureDescription.StrokeDescription(path, 0, TAP_MS)
        val gesture = GestureDescription.Builder().addStroke(stroke).build()
        return dispatch(gesture, onFinished)
    }

    fun swipe(points: List<PlanPoint>, onFinished: (Boolean) -> Unit): Boolean {
        if (points.size < 2) {
            onFinished(false)
            return false
        }
        val planned = planGesture(
            points,
            GestureDescription.getMaxStrokeCount(),
            GestureDescription.getMaxGestureDuration()
        )
        if (planned.isEmpty()) {
            onFinished(false)
            return false
        }
        return try {
            val builder = GestureDescription.Builder()
            var previous: GestureDescription.StrokeDescription? = null
            for (piece in planned) {
                val path = Path()
                val first = piece.points.first()
                path.moveTo(first.x, first.y)
                if (piece.points.size == 1) {
                    path.lineTo(first.x + 1f, first.y)
                } else {
                    for (i in 1 until piece.points.size) {
                        path.lineTo(piece.points[i].x, piece.points[i].y)
                    }
                }
                val stroke = if (previous == null) {
                    GestureDescription.StrokeDescription(
                        path, piece.startMs, piece.durationMs, piece.willContinue
                    )
                } else {
                    previous.continueStroke(
                        path, piece.startMs, piece.durationMs, piece.willContinue
                    )
                }
                builder.addStroke(stroke)
                previous = stroke
            }
            dispatch(builder.build(), onFinished)
        } catch (t: Throwable) {
            Log.e(TAG, "could not build swipe", t)
            onFinished(false)
            false
        }
    }

    private fun dispatch(gesture: GestureDescription, onFinished: (Boolean) -> Unit): Boolean {
        var finished = false
        fun once(ok: Boolean) {
            if (finished) return
            finished = true
            onFinished(ok)
        }
        val callback = object : AccessibilityService.GestureResultCallback() {
            override fun onCompleted(gestureDescription: GestureDescription?) = once(true)
            override fun onCancelled(gestureDescription: GestureDescription?) = once(false)
        }
        val sent = try {
            service.dispatchGesture(gesture, callback, handler)
        } catch (t: Throwable) {
            Log.e(TAG, "dispatchGesture threw", t)
            false
        }
        if (!sent) once(false)
        return sent
    }

    companion object {
        const val TAP_MS = 40L
        private const val TAG = "StandTap"
    }
}

package app.standtap.a11y

import android.accessibilityservice.AccessibilityService
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.Build
import android.view.accessibility.AccessibilityEvent
import app.standtap.overlay.StopNotification

class StandTapAccessibilityService : AccessibilityService() {
    lateinit var session: SessionController
        private set

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            if (!::session.isInitialized) return
            when (intent.action) {
                StopNotification.ACTION_PAUSE -> session.pause()
                StopNotification.ACTION_CLOSE -> session.close()
                StopNotification.ACTION_EMERGENCY -> session.emergency()
            }
        }
    }

    override fun onCreate() {
        super.onCreate()
        val filter = IntentFilter().apply {
            addAction(StopNotification.ACTION_PAUSE)
            addAction(StopNotification.ACTION_CLOSE)
            addAction(StopNotification.ACTION_EMERGENCY)
        }
        if (Build.VERSION.SDK_INT >= 33) {
            registerReceiver(receiver, filter, RECEIVER_NOT_EXPORTED)
        } else {
            registerReceiver(receiver, filter)
        }
    }

    override fun onServiceConnected() {
        super.onServiceConnected()
        if (::session.isInitialized) session.shutdown()
        session = SessionController(this)
        instance = this
    }

    override fun onUnbind(intent: Intent?): Boolean {
        if (::session.isInitialized) session.shutdown()
        if (instance === this) instance = null
        return super.onUnbind(intent)
    }

    override fun onDestroy() {
        if (::session.isInitialized) session.shutdown()
        if (instance === this) instance = null
        try {
            unregisterReceiver(receiver)
        } catch (_: Throwable) {
        }
        super.onDestroy()
    }

    override fun onAccessibilityEvent(event: AccessibilityEvent?) {
        // Events are ignored. Window content is read only on demand to bind or
        // re-check the clickable control under a dot; no text is stored.
    }

    override fun onInterrupt() = Unit

    companion object {
        @Volatile
        var instance: StandTapAccessibilityService? = null
    }
}

package app.standtap.a11y

import android.app.Notification
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.util.Log
import androidx.core.app.NotificationManagerCompat
import app.standtap.overlay.ClickController
import app.standtap.overlay.GesturePlayer
import app.standtap.overlay.RestrictionNotice
import app.standtap.overlay.StopNotification
import app.standtap.overlay.SwipeController
import app.standtap.overlay.WindowHost
import app.standtap.ui.MainActivity

class SessionController(private val service: StandTapAccessibilityService) {
    enum class Mode { NONE, CLICK, SWIPE }

    var mode = Mode.NONE
        private set

    private val host = WindowHost(service)
    private val gestures = GesturePlayer(service)
    private val binder = ClickTargetBinder(service)
    private val notice = RestrictionNotice(service, host)
    private val click = ClickController(
        service, host, binder,
        onLeave = { close() },
        onChanged = { refreshNotif() },
        onTargetFailed = { dotNumber, reason -> notice.showTargetFailure(dotNumber, reason) }
    )
    private val swipe = SwipeController(
        service, host, gestures,
        onLeave = { close() },
        onChanged = { refreshNotif() },
        onBlocked = { notice.show() }
    )

    fun enterClick() {
        if (mode == Mode.CLICK && click.active) return
        swipe.exit()
        mode = Mode.CLICK
        click.enter()
        refreshNotif()
    }

    fun enterSwipe() {
        if (mode == Mode.SWIPE && swipe.active) return
        click.exit()
        mode = Mode.SWIPE
        swipe.enter()
        refreshNotif()
    }

    fun pause() {
        when (mode) {
            Mode.CLICK -> click.pause()
            Mode.SWIPE -> swipe.pause()
            Mode.NONE -> Unit
        }
        refreshNotif()
    }

    /** Stops dispatch immediately. Does not send another gesture to cancel one already in flight. */
    fun emergency() {
        when (mode) {
            Mode.CLICK -> click.emergency()
            Mode.SWIPE -> swipe.emergency()
            Mode.NONE -> return
        }
        Log.i(TAG, "emergency stop")
        refreshNotif()
    }

    fun close() {
        click.exit()
        swipe.exit()
        notice.dismiss()
        mode = Mode.NONE
        stopNotif()
        val home = Intent(service, MainActivity::class.java)
            .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP)
        try {
            service.startActivity(home)
        } catch (t: Throwable) {
            Log.e(TAG, "could not open home", t)
        }
    }

    fun shutdown() {
        click.exit()
        swipe.exit()
        notice.dismiss()
        mode = Mode.NONE
        host.removeAll()
        stopNotif()
    }

    private fun refreshNotif() {
        if (mode == Mode.NONE) return
        val text = when (mode) {
            Mode.CLICK -> service.getString(click.statusRes())
            Mode.SWIPE -> service.getString(swipe.statusRes())
            Mode.NONE -> return
        }
        val notification = StopNotification.build(service, text)
        showForeground(notification)
    }

    private fun showForeground(notification: Notification) {
        try {
            if (Build.VERSION.SDK_INT >= 34) {
                service.startForeground(
                    StopNotification.ID,
                    notification,
                    ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE
                )
            } else {
                service.startForeground(StopNotification.ID, notification)
            }
        } catch (t: Throwable) {
            Log.e(TAG, "foreground notification failed", t)
            try {
                NotificationManagerCompat.from(service).notify(StopNotification.ID, notification)
            } catch (inner: Throwable) {
                Log.e(TAG, "notification failed", inner)
            }
        }
    }

    private fun stopNotif() {
        try {
            service.stopForeground(Service.STOP_FOREGROUND_REMOVE)
        } catch (_: Throwable) {
        }
    }

    companion object {
        private const val TAG = "StandTap"
    }
}

package app.standtap.overlay

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import androidx.core.app.NotificationCompat
import app.standtap.R
import app.standtap.ui.MainActivity

object StopNotification {
    const val ID = 1001
    const val ACTION_PAUSE = "app.standtap.PAUSE"
    const val ACTION_CLOSE = "app.standtap.CLOSE"
    const val ACTION_EMERGENCY = "app.standtap.EMERGENCY"
    private const val CHANNEL = "standtap.controls"

    fun build(context: Context, status: String): Notification {
        val manager = context.getSystemService(NotificationManager::class.java)
        if (Build.VERSION.SDK_INT >= 26 && manager.getNotificationChannel(CHANNEL) == null) {
            val channel = NotificationChannel(
                CHANNEL,
                context.getString(R.string.notif_channel),
                NotificationManager.IMPORTANCE_HIGH
            )
            channel.description = context.getString(R.string.notif_channel_desc)
            channel.setSound(null, null)
            channel.enableVibration(false)
            manager.createNotificationChannel(channel)
        }
        val open = PendingIntent.getActivity(
            context, 0,
            Intent(context, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP),
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        return NotificationCompat.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_stat)
            .setContentTitle(context.getString(R.string.app_name))
            .setContentText(status)
            .setContentIntent(open)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setSilent(true)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .addAction(R.drawable.ic_stop, context.getString(R.string.notif_emergency), pending(context, ACTION_EMERGENCY, 1))
            .addAction(R.drawable.ic_pause, context.getString(R.string.notif_pause), pending(context, ACTION_PAUSE, 2))
            .addAction(R.drawable.ic_close, context.getString(R.string.notif_close), pending(context, ACTION_CLOSE, 3))
            .build()
    }

    private fun pending(context: Context, action: String, request: Int): PendingIntent {
        val intent = Intent(action).setPackage(context.packageName)
        return PendingIntent.getBroadcast(
            context, request, intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
    }
}

package app.standtap.a11y

import android.content.ComponentName
import android.content.Context
import android.provider.Settings

object A11yStatus {
    fun enabled(context: Context): Boolean {
        val expected = ComponentName(context, StandTapAccessibilityService::class.java).flattenToString()
        val setting = Settings.Secure.getString(
            context.contentResolver,
            Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES
        ) ?: return false
        return setting.split(':').any { it.equals(expected, ignoreCase = true) }
    }
}

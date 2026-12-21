package app.standtap

import android.content.Context

class UserPrefs(context: Context) {
    private val sp = context.applicationContext.getSharedPreferences("standtap", Context.MODE_PRIVATE)

    var instructions: Boolean
        get() = sp.getBoolean("instructions", true)
        set(value) {
            sp.edit().putBoolean("instructions", value).apply()
        }

    /** system, zh, or en. */
    var langMode: String
        get() = sp.getString("lang", "system") ?: "system"
        set(value) {
            sp.edit().putString("lang", value).apply()
        }

    var disclosureAccepted: Boolean
        get() = sp.getBoolean("disclosure", false)
        set(value) {
            sp.edit().putBoolean("disclosure", value).apply()
        }
}

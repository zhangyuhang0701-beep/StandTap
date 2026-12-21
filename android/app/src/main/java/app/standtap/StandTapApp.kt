package app.standtap

import android.app.Application

class StandTapApp : Application() {
    override fun onCreate() {
        super.onCreate()
        LocaleHelper.apply(this)
    }
}

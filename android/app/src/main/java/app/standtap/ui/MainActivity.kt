package app.standtap.ui

import android.Manifest
import android.content.ClipData
import android.content.ClipboardManager
import android.content.Intent
import android.content.pm.PackageManager
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.drawable.ColorDrawable
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.Settings
import android.view.View
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import app.standtap.BuildConfig
import app.standtap.LocaleHelper
import app.standtap.R
import app.standtap.UserPrefs
import app.standtap.a11y.A11yStatus
import app.standtap.a11y.StandTapAccessibilityService
import androidx.core.app.NotificationManagerCompat

class MainActivity : AppCompatActivity() {
    private lateinit var prefs: UserPrefs
    private lateinit var homeScroll: View
    private lateinit var settings: View
    private lateinit var onboarding: View
    private lateinit var guideClick: LinearLayout
    private lateinit var guideSwipe: LinearLayout

    private val notifPermission = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { refreshBanner() }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        prefs = UserPrefs(this)
        setContentView(R.layout.activity_main)
        if (Build.VERSION.SDK_INT >= 27) {
            window.navigationBarColor = getColor(R.color.home_bg)
        }
        homeScroll = findViewById(R.id.homeScroll)
        settings = findViewById(R.id.settings)
        onboarding = findViewById(R.id.onboarding)
        guideClick = findViewById(R.id.guideClick)
        guideSwipe = findViewById(R.id.guideSwipe)
        findViewById<TextView>(R.id.versionValue).text = BuildConfig.VERSION_NAME

        findViewById<View>(R.id.openSettings).setOnClickListener { showSettings() }
        findViewById<View>(R.id.settingsBack).setOnClickListener { showHome() }
        findViewById<View>(R.id.enterClick).setOnClickListener { enterMode(click = true) }
        findViewById<View>(R.id.enterSwipe).setOnClickListener { enterMode(click = false) }
        findViewById<View>(R.id.homeBanner).setOnClickListener { showOnboarding() }
        findViewById<View>(R.id.discloseAccept).setOnClickListener {
            prefs.disclosureAccepted = true
            openAccessibilitySettings()
            showHome()
        }
        findViewById<View>(R.id.discloseNotif).setOnClickListener { askNotifications() }
        findViewById<View>(R.id.discloseLater).setOnClickListener { showHome() }
        findViewById<View>(R.id.permA11y).setOnClickListener {
            if (prefs.disclosureAccepted) openAccessibilitySettings() else showOnboarding()
        }
        findViewById<View>(R.id.permNotif).setOnClickListener { openNotificationSettings() }
        findViewById<View>(R.id.permOverlay).setOnClickListener { explainOverlay() }
        findViewById<View>(R.id.openFeedback).setOnClickListener { showFeedback() }
        findViewById<View>(R.id.doShare).setOnClickListener { shareBlurb() }
        findViewById<View>(R.id.langSystem).setOnClickListener { setLang("system") }
        findViewById<View>(R.id.langZh).setOnClickListener { setLang("zh") }
        findViewById<View>(R.id.langEn).setOnClickListener { setLang("en") }

        val toggle = findViewById<IosSwitch>(R.id.instructionsSwitch)
        toggle.checked = prefs.instructions
        toggle.onChanged = { on ->
            prefs.instructions = on
            fillGuides()
        }

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                when {
                    settings.visibility == View.VISIBLE -> showHome()
                    onboarding.visibility == View.VISIBLE -> showHome()
                    else -> {
                        isEnabled = false
                        onBackPressedDispatcher.onBackPressed()
                    }
                }
            }
        })

        if (!prefs.disclosureAccepted) showOnboarding() else showHome()
    }

    override fun onResume() {
        super.onResume()
        refreshBanner()
        refreshPermissionRows()
        findViewById<View>(R.id.xiaomiCard).visibility =
            if (SystemPages.isXiaomi() && homeScroll.visibility == View.VISIBLE) View.VISIBLE else View.GONE
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (prefs.disclosureAccepted) showHome()
    }

    private fun showHome() {
        homeScroll.visibility = View.VISIBLE
        settings.visibility = View.GONE
        onboarding.visibility = View.GONE
        findViewById<View>(R.id.xiaomiCard).visibility =
            if (SystemPages.isXiaomi()) View.VISIBLE else View.GONE
        fillGuides()
        refreshBanner()
    }

    private fun showSettings() {
        homeScroll.visibility = View.GONE
        onboarding.visibility = View.GONE
        settings.visibility = View.VISIBLE
        refreshPermissionRows()
        syncLangMarks()
        findViewById<IosSwitch>(R.id.instructionsSwitch).checked = prefs.instructions
    }

    private fun showOnboarding() {
        homeScroll.visibility = View.GONE
        settings.visibility = View.GONE
        onboarding.visibility = View.VISIBLE
    }

    private fun enterMode(click: Boolean) {
        if (!prefs.disclosureAccepted) {
            showOnboarding()
            return
        }
        if (!A11yStatus.enabled(this)) {
            AlertDialog.Builder(this)
                .setTitle(R.string.need_a11y_title)
                .setMessage(R.string.need_a11y_body)
                .setPositiveButton(R.string.disclose_accept) { _, _ -> openAccessibilitySettings() }
                .setNegativeButton(R.string.cancel, null)
                .show()
            return
        }
        val service = StandTapAccessibilityService.instance
        if (service == null) {
            toast(getString(R.string.a11y_not_connected))
            openAccessibilitySettings()
            return
        }
        askNotifications()
        if (click) service.session.enterClick() else service.session.enterSwipe()
        moveTaskToBack(true)
    }

    private fun fillGuides() {
        val show = prefs.instructions
        guideClick.visibility = if (show) View.VISIBLE else View.GONE
        guideSwipe.visibility = if (show) View.VISIBLE else View.GONE
        if (!show) return
        bindGuide(
            guideClick,
            R.array.guide_click,
            intArrayOf(
                R.drawable.ic_play, R.drawable.ic_pause, R.drawable.ic_close, R.drawable.ic_holdx,
                R.drawable.ic_drag, R.drawable.ic_interval, R.drawable.ic_count, R.drawable.ic_extend,
                R.drawable.ic_delay, R.drawable.ic_tapdot, R.drawable.ic_tapdot, R.drawable.ic_stop
            ),
            booleanArrayOf(true, true, true, false, false, true, true, true, false, false, false, false),
            booleanArrayOf(false, false, false, false, false, false, false, false, false, false, false, true)
        )
        bindGuide(
            guideSwipe,
            R.array.guide_swipe,
            intArrayOf(
                R.drawable.ic_box, R.drawable.ic_play, R.drawable.ic_undo, R.drawable.ic_pause,
                R.drawable.ic_drag, R.drawable.ic_swipe_gap, R.drawable.ic_count, R.drawable.ic_holdmenu,
                R.drawable.ic_stop
            ),
            booleanArrayOf(false, true, true, true, false, false, true, false, false),
            booleanArrayOf(false, false, false, false, false, false, false, false, true)
        )
    }

    private fun bindGuide(
        host: LinearLayout,
        texts: Int,
        icons: IntArray,
        tint: BooleanArray,
        danger: BooleanArray
    ) {
        host.removeAllViews()
        val lines = resources.getStringArray(texts)
        val count = minOf(lines.size, icons.size)
        for (i in 0 until count) {
            val row = layoutInflater.inflate(R.layout.item_guide, host, false)
            val icon = row.findViewById<ImageView>(R.id.guideIcon)
            val well = row.findViewById<View>(R.id.guideIconWell)
            icon.setImageResource(icons[i])
            if (tint[i]) icon.imageTintList = ColorStateList.valueOf(0xFF1C1C1E.toInt())
            if (danger[i]) {
                well.setBackgroundColor(getColor(R.color.danger))
                icon.imageTintList = ColorStateList.valueOf(Color.WHITE)
            }
            row.findViewById<TextView>(R.id.guideText).text = lines[i]
            host.addView(row)
        }
    }

    private fun refreshBanner() {
        val banner = findViewById<View>(R.id.homeBanner)
        val needs = prefs.disclosureAccepted && !A11yStatus.enabled(this)
        banner.visibility = if (needs && homeScroll.visibility == View.VISIBLE) View.VISIBLE else View.GONE
    }

    private fun refreshPermissionRows() {
        val a11y = findViewById<TextView>(R.id.permA11yState)
        val notif = findViewById<TextView>(R.id.permNotifState)
        a11y.text = getString(if (A11yStatus.enabled(this)) R.string.perm_on else R.string.perm_off)
        val notifOn = NotificationManagerCompat.from(this).areNotificationsEnabled()
        notif.text = getString(if (notifOn) R.string.perm_on else R.string.perm_off)
    }

    private fun syncLangMarks() {
        val mode = prefs.langMode
        findViewById<View>(R.id.langSystemMark).visibility = if (mode == "system") View.VISIBLE else View.INVISIBLE
        findViewById<View>(R.id.langZhMark).visibility = if (mode == "zh") View.VISIBLE else View.INVISIBLE
        findViewById<View>(R.id.langEnMark).visibility = if (mode == "en") View.VISIBLE else View.INVISIBLE
    }

    private fun setLang(mode: String) {
        prefs.langMode = mode
        LocaleHelper.apply(this)
    }

    private fun explainOverlay() {
        AlertDialog.Builder(this)
            .setMessage(R.string.overlay_explain)
            .setPositiveButton(R.string.overlay_open_a11y) { _, _ ->
                if (prefs.disclosureAccepted) openAccessibilitySettings() else showOnboarding()
            }
            .setNegativeButton(R.string.cancel, null)
            .show()
    }

    private fun showFeedback() {
        val view = layoutInflater.inflate(R.layout.dialog_feedback, null)
        val dialog = AlertDialog.Builder(this).setView(view).create()
        dialog.window?.setBackgroundDrawable(ColorDrawable(Color.TRANSPARENT))
        view.findViewById<View>(R.id.feedbackCancel).setOnClickListener { dialog.dismiss() }
        view.findViewById<View>(R.id.feedbackSend).setOnClickListener {
            // Accepted locally. Nothing is sent and no destination is stored.
            dialog.dismiss()
            toast(getString(R.string.feedback_noted))
        }
        dialog.show()
    }

    private fun shareBlurb() {
        val text = getString(R.string.share_text)
        val clipboard = getSystemService(ClipboardManager::class.java)
        clipboard.setPrimaryClip(ClipData.newPlainText(getString(R.string.app_name), text))
        toast(getString(R.string.copied))
    }

    private fun openAccessibilitySettings() {
        startActivity(Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS))
    }

    private fun openNotificationSettings() {
        askNotifications()
        val intent = Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS)
            .putExtra(Settings.EXTRA_APP_PACKAGE, packageName)
        try {
            startActivity(intent)
        } catch (_: Throwable) {
            startActivity(Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName")))
        }
    }

    private fun askNotifications() {
        if (Build.VERSION.SDK_INT < 33) return
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED) {
            return
        }
        notifPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
    }

    private fun toast(text: String) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show()
    }
}

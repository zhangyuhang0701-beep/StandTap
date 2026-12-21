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
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import app.standtap.BuildConfig
import app.standtap.LocaleHelper
import app.standtap.R
import app.standtap.UserPrefs
import app.standtap.a11y.A11yStatus
import app.standtap.a11y.StandTapAccessibilityService

class MainActivity : AppCompatActivity() {
    private lateinit var prefs: UserPrefs
    private lateinit var homeScroll: View
    private lateinit var settings: View
    private lateinit var onboarding: View
    private lateinit var guideClick: LinearLayout
    private lateinit var guideSwipe: LinearLayout
    private lateinit var modeBoard: LinearLayout
    private lateinit var modeBoardHost: FrameLayout
    private lateinit var clickColumn: LinearLayout
    private lateinit var swipeColumn: LinearLayout

    /** User tapped「暂不开启」this process; do not re-prompt until they enter a mode. */
    private var homeGuideDeferred = false

    /** User agreed to sequential settings; advance on each resume. */
    private var guidingSettings = false
    private var openedA11y = false
    private var openedNotif = false
    private var openedRestricted = false
    private var openedBattery = false
    private var openedAutostart = false
    private var stepDialog: AlertDialog? = null

    private val notifPermission = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) {
        refreshBanner()
        if (guidingSettings) advanceGuide()
    }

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
        modeBoard = findViewById(R.id.modeBoard)
        modeBoardHost = findViewById(R.id.modeBoardHost)
        clickColumn = findViewById(R.id.clickColumn)
        swipeColumn = findViewById(R.id.swipeColumn)
        findViewById<TextView>(R.id.versionValue).text = BuildConfig.VERSION_NAME

        findViewById<View>(R.id.openSettings).setOnClickListener { showSettings() }
        findViewById<View>(R.id.settingsBack).setOnClickListener { showHome() }
        findViewById<View>(R.id.enterClick).setOnClickListener { enterMode(click = true) }
        findViewById<View>(R.id.enterSwipe).setOnClickListener { enterMode(click = false) }
        findViewById<View>(R.id.homeBanner).setOnClickListener { showPermissionExplain() }
        findViewById<View>(R.id.discloseAccept).setOnClickListener { startPermissionGuide() }
        findViewById<View>(R.id.discloseLater).setOnClickListener { deferPermissionGuide() }
        findViewById<View>(R.id.permA11y).setOnClickListener {
            if (prefs.disclosureAccepted || A11yStatus.enabled(this)) {
                SystemPages.tryStart(this, SystemPages.accessibility())
            } else {
                showPermissionExplain()
            }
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
            applyHomeLayout()
        }

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                when {
                    settings.visibility == View.VISIBLE -> showHome()
                    onboarding.visibility == View.VISIBLE -> deferPermissionGuide()
                    else -> {
                        isEnabled = false
                        onBackPressedDispatcher.onBackPressed()
                    }
                }
            }
        })

        showHome()
        if (!coreReady() && !homeGuideDeferred) {
            showPermissionExplain()
        }
    }

    override fun onResume() {
        super.onResume()
        refreshBanner()
        refreshPermissionRows()
        findViewById<View>(R.id.xiaomiCard).visibility =
            if (SystemPages.isXiaomi() && homeScroll.visibility == View.VISIBLE) View.VISIBLE else View.GONE
        if (guidingSettings) {
            advanceGuide()
        } else if (coreReady() && onboarding.visibility == View.VISIBLE) {
            showHome()
            toast(getString(R.string.guide_ready))
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        if (onboarding.visibility != View.VISIBLE) showHome()
    }

    private fun showHome() {
        homeScroll.visibility = View.VISIBLE
        settings.visibility = View.GONE
        onboarding.visibility = View.GONE
        findViewById<View>(R.id.xiaomiCard).visibility =
            if (SystemPages.isXiaomi()) View.VISIBLE else View.GONE
        applyHomeLayout()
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

    private fun showPermissionExplain() {
        homeScroll.visibility = View.GONE
        settings.visibility = View.GONE
        onboarding.visibility = View.VISIBLE
    }

    private fun deferPermissionGuide() {
        homeGuideDeferred = true
        guidingSettings = false
        stepDialog?.dismiss()
        stepDialog = null
        showHome()
    }

    private fun startPermissionGuide() {
        prefs.disclosureAccepted = true
        homeGuideDeferred = false
        guidingSettings = true
        openedA11y = false
        openedNotif = false
        openedRestricted = false
        openedBattery = false
        openedAutostart = false
        showHome()
        advanceGuide()
    }

    private fun coreReady(): Boolean {
        return A11yStatus.enabled(this) && notificationsReady()
    }

    private fun notificationsReady(): Boolean {
        if (!NotificationManagerCompat.from(this).areNotificationsEnabled()) return false
        if (Build.VERSION.SDK_INT < 33) return true
        return ContextCompat.checkSelfPermission(
            this,
            Manifest.permission.POST_NOTIFICATIONS
        ) == PackageManager.PERMISSION_GRANTED
    }

    private fun advanceGuide() {
        if (!guidingSettings) return
        if (settings.visibility == View.VISIBLE) return

        if (!A11yStatus.enabled(this)) {
            if (!openedA11y) {
                openedA11y = true
                explainThenOpen(R.string.guide_step_a11y) {
                    SystemPages.tryStart(this, SystemPages.accessibility())
                }
            } else {
                // Opened once; user came back without enabling. Stay on home, do not loop.
                guidingSettings = false
                showHome()
            }
            return
        }

        if (!notificationsReady()) {
            if (!openedNotif) {
                openedNotif = true
                explainThenOpen(R.string.guide_step_notif) {
                    askNotifications()
                    if (!SystemPages.tryStart(this, SystemPages.notifications(this))) {
                        openNotificationSettings()
                    }
                }
            } else {
                guidingSettings = false
                showHome()
            }
            return
        }

        if (SystemPages.isXiaomi()) {
            if (!openedRestricted) {
                openedRestricted = true
                explainThenOpen(R.string.guide_step_restricted) {
                    SystemPages.tryStart(this, SystemPages.appDetails(this))
                }
                return
            }
            if (!openedBattery) {
                openedBattery = true
                explainThenOpen(R.string.guide_step_battery) {
                    SystemPages.tryStart(this, SystemPages.battery())
                }
                return
            }
            if (!openedAutostart) {
                openedAutostart = true
                val autostart = SystemPages.xiaomiAutostart(this)
                if (autostart != null) {
                    explainThenOpen(R.string.guide_step_autostart) {
                        SystemPages.tryStart(this, autostart)
                    }
                    return
                }
            }
        }

        guidingSettings = false
        stepDialog?.dismiss()
        stepDialog = null
        showHome()
        toast(getString(R.string.guide_ready))
    }

    private fun explainThenOpen(messageRes: Int, open: () -> Unit) {
        stepDialog?.dismiss()
        stepDialog = AlertDialog.Builder(this)
            .setMessage(messageRes)
            .setPositiveButton(R.string.guide_continue) { _, _ -> open() }
            .setNegativeButton(R.string.disclose_later) { _, _ -> deferPermissionGuide() }
            .setCancelable(false)
            .show()
    }

    private fun enterMode(click: Boolean) {
        if (!A11yStatus.enabled(this) || StandTapAccessibilityService.instance == null) {
            homeGuideDeferred = false
            showPermissionExplain()
            return
        }
        if (!notificationsReady()) {
            homeGuideDeferred = false
            showPermissionExplain()
            return
        }
        val service = StandTapAccessibilityService.instance ?: return
        if (click) service.session.enterClick() else service.session.enterSwipe()
        moveTaskToBack(true)
    }

    private fun applyHomeLayout() {
        val show = prefs.instructions
        guideClick.visibility = if (show) View.VISIBLE else View.GONE
        guideSwipe.visibility = if (show) View.VISIBLE else View.GONE

        val boardLp = modeBoard.layoutParams as FrameLayout.LayoutParams
        if (show) {
            modeBoard.orientation = LinearLayout.HORIZONTAL
            modeBoardHost.setPadding(
                modeBoardHost.paddingLeft,
                0,
                modeBoardHost.paddingRight,
                0
            )
            boardLp.gravity = Gravity.TOP or Gravity.CENTER_HORIZONTAL
            applyColumnSideBySide(clickColumn, endMargin = true)
            applyColumnSideBySide(swipeColumn, endMargin = false)
        } else {
            modeBoard.orientation = LinearLayout.VERTICAL
            val gap = (12 * resources.displayMetrics.density).toInt()
            modeBoardHost.setPadding(
                modeBoardHost.paddingLeft,
                gap,
                modeBoardHost.paddingRight,
                gap
            )
            boardLp.gravity = Gravity.CENTER
            applyColumnStacked(clickColumn, bottomGap = true)
            applyColumnStacked(swipeColumn, bottomGap = false)
        }
        modeBoard.layoutParams = boardLp

        if (show) {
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
        } else {
            guideClick.removeAllViews()
            guideSwipe.removeAllViews()
        }
    }

    private fun applyColumnSideBySide(column: LinearLayout, endMargin: Boolean) {
        val density = resources.displayMetrics.density
        val gap = (7 * density).toInt()
        val lp = LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
        if (endMargin) lp.marginEnd = gap else lp.marginStart = gap
        lp.topMargin = 0
        lp.bottomMargin = 0
        column.layoutParams = lp
    }

    private fun applyColumnStacked(column: LinearLayout, bottomGap: Boolean) {
        val density = resources.displayMetrics.density
        val gap = (14 * density).toInt()
        val lp = LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT,
            ViewGroup.LayoutParams.WRAP_CONTENT
        )
        lp.marginStart = 0
        lp.marginEnd = 0
        lp.topMargin = 0
        lp.bottomMargin = if (bottomGap) gap else 0
        column.layoutParams = lp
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
        val needs = !A11yStatus.enabled(this)
        banner.visibility = if (needs && homeScroll.visibility == View.VISIBLE) View.VISIBLE else View.GONE
    }

    private fun refreshPermissionRows() {
        val a11y = findViewById<TextView>(R.id.permA11yState)
        val notif = findViewById<TextView>(R.id.permNotifState)
        a11y.text = getString(if (A11yStatus.enabled(this)) R.string.perm_on else R.string.perm_off)
        notif.text = getString(if (notificationsReady()) R.string.perm_on else R.string.perm_off)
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
                if (prefs.disclosureAccepted || A11yStatus.enabled(this)) {
                    SystemPages.tryStart(this, SystemPages.accessibility())
                } else {
                    showPermissionExplain()
                }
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

    private fun openNotificationSettings() {
        askNotifications()
        if (!SystemPages.tryStart(this, SystemPages.notifications(this))) {
            startActivity(
                Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName"))
            )
        }
    }

    private fun askNotifications() {
        if (Build.VERSION.SDK_INT < 33) return
        if (ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) ==
            PackageManager.PERMISSION_GRANTED
        ) {
            return
        }
        notifPermission.launch(Manifest.permission.POST_NOTIFICATIONS)
    }

    private fun toast(text: String) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show()
    }
}

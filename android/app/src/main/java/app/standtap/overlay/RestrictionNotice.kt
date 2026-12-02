package app.standtap.overlay

import android.content.Context
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.widget.LinearLayout
import android.widget.TextView
import app.standtap.R
import app.standtap.ui.SystemPages
import kotlin.math.min

/** Shown over other apps when the system refuses to send the tap or swipe. */
class RestrictionNotice(
    private val context: Context,
    private val host: WindowHost
) {
    private var shown = false

    fun show() {
        if (shown) return
        shown = true
        val card = build()
        val screen = host.screen()
        val maxW = min(dp(340), screen.width() - dp(24)).coerceAtLeast(dp(200))
        card.measure(
            View.MeasureSpec.makeMeasureSpec(maxW, View.MeasureSpec.EXACTLY),
            View.MeasureSpec.makeMeasureSpec(0, View.MeasureSpec.UNSPECIFIED)
        )
        val width = card.measuredWidth.coerceAtLeast(dp(200))
        val height = card.measuredHeight.coerceAtLeast(dp(80))
        host.upsert(
            KEY, card,
            (screen.width() - width) / 2,
            dp(72),
            width, height,
            touchable = true
        )
        host.bringToFront(KEY)
    }

    fun dismiss() {
        shown = false
        host.remove(KEY)
    }

    private fun build(): LinearLayout {
        val card = LinearLayout(context).apply {
            orientation = LinearLayout.VERTICAL
            background = context.getDrawable(R.drawable.bg_dialog)
            setPadding(dp(16), dp(14), dp(16), dp(12))
        }
        card.addView(TextView(context).apply {
            text = context.getString(R.string.blocked_title)
            setTextColor(0xFF1C1C1E.toInt())
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 17f)
            paint.isFakeBoldText = true
        })
        card.addView(TextView(context).apply {
            text = context.getString(R.string.blocked_body)
            setTextColor(0xFF3A3A3C.toInt())
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
            setPadding(0, dp(8), 0, dp(12))
        })
        val row = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }
        row.addView(button(context.getString(R.string.open_app_info)) {
            SystemPages.tryStart(context, SystemPages.appDetails(context))
        })
        row.addView(button(context.getString(R.string.open_a11y)) {
            SystemPages.tryStart(context, SystemPages.accessibility())
        })
        row.addView(button(context.getString(R.string.open_battery)) {
            SystemPages.tryStart(context, SystemPages.battery())
        })
        val autostart = SystemPages.xiaomiAutostart(context)
        if (autostart != null) {
            row.addView(button(context.getString(R.string.open_autostart)) {
                SystemPages.tryStart(context, autostart)
            })
        }
        row.addView(button(context.getString(R.string.notice_dismiss)) { dismiss() })
        card.addView(row)
        return card
    }

    private fun button(label: String, action: () -> Unit): TextView {
        return TextView(context).apply {
            text = label
            setTextColor(0xFF1C1C1E.toInt())
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 16f)
            gravity = Gravity.CENTER_VERTICAL
            minHeight = dp(44)
            onOverlayTap(action)
        }
    }

    private fun dp(v: Int) = (v * context.resources.displayMetrics.density + 0.5f).toInt()

    companion object {
        private const val KEY = "n:notice"
    }
}

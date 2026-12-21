package app.standtap.a11y

import android.accessibilityservice.AccessibilityService
import android.graphics.Rect
import android.util.Log
import android.view.accessibility.AccessibilityNodeInfo
import android.view.accessibility.AccessibilityWindowInfo
import app.standtap.engine.ClickTarget
import app.standtap.engine.ClickTargets
import app.standtap.engine.TargetBox
import app.standtap.engine.TargetCheck
import app.standtap.engine.TargetFailure
import app.standtap.engine.TargetNode

sealed class BindResult {
    data class Bound(val target: ClickTarget) : BindResult()
    data class Failed(val reason: TargetFailure) : BindResult()
}

sealed class ResolveResult {
    data class Ready(val node: AccessibilityNodeInfo) : ResolveResult()
    data class Failed(val reason: TargetFailure) : ResolveResult()
}

/**
 * Binds a dot to the clickable accessibility node under it and invokes that
 * node with ACTION_CLICK. This class deliberately has no GestureDescription
 * fallback: coordinate touch injection is never used for click mode.
 */
class ClickTargetBinder(private val service: AccessibilityService) {
    private class Snapshot(
        val nodes: List<TargetNode>,
        val byPath: Map<List<Int>, AccessibilityNodeInfo>
    )

    fun bindAt(x: Int, y: Int): BindResult {
        val snapshot = snapshot() ?: return BindResult.Failed(TargetFailure.PAGE_CHANGED)
        val node = ClickTargets.pick(snapshot.nodes, x, y)
            ?: return BindResult.Failed(TargetFailure.NOT_CLICKABLE)
        return BindResult.Bound(ClickTargets.targetOf(node, x, y))
    }

    fun resolve(target: ClickTarget, x: Int, y: Int): ResolveResult {
        val snapshot = snapshot() ?: return ResolveResult.Failed(TargetFailure.PAGE_CHANGED)
        return when (val check = ClickTargets.check(snapshot.nodes, target, x, y)) {
            is TargetCheck.Ok -> {
                val node = snapshot.byPath[check.node.path]
                if (node == null) ResolveResult.Failed(TargetFailure.MISSING)
                else ResolveResult.Ready(node)
            }
            is TargetCheck.Failed -> ResolveResult.Failed(check.reason)
        }
    }

    /** Returns null only when ACTION_CLICK was accepted. */
    fun click(target: ClickTarget, x: Int, y: Int): TargetFailure? {
        val resolved = resolve(target, x, y)
        if (resolved is ResolveResult.Failed) return resolved.reason
        val node = (resolved as ResolveResult.Ready).node
        val actions = try { node.actionList } catch (_: Throwable) { null }
        if (actions == null || actions.none { it.id == AccessibilityNodeInfo.ACTION_CLICK }) {
            return TargetFailure.NOT_CLICKABLE
        }
        val fresh = try { node.refresh() } catch (_: Throwable) { false }
        if (!fresh) return TargetFailure.MISSING
        val accepted = try {
            node.performAction(AccessibilityNodeInfo.ACTION_CLICK)
        } catch (t: Throwable) {
            Log.e(TAG, "ACTION_CLICK threw", t)
            false
        }
        return if (accepted) null else TargetFailure.REJECTED
    }

    private fun snapshot(): Snapshot? {
        val root = activeAppRoot() ?: return null
        val rootPackage = root.packageName?.toString()
        val nodes = ArrayList<TargetNode>(256)
        val byPath = HashMap<List<Int>, AccessibilityNodeInfo>(256)
        collect(root, emptyList(), rootPackage, 0, nodes, byPath)
        if (nodes.isEmpty()) return null
        return Snapshot(nodes, byPath)
    }

    /**
     * The active application window, not TapChain's accessibility overlay.
     * windows requires flagRetrieveInteractiveWindows in the service config.
     */
    private fun activeAppRoot(): AccessibilityNodeInfo? {
        val ownPackage = service.packageName
        val windows = try { service.windows } catch (_: Throwable) { null }
        val apps = windows?.filter { it.type == AccessibilityWindowInfo.TYPE_APPLICATION }.orEmpty()
        val window = apps.firstOrNull { it.isFocused }
            ?: apps.firstOrNull { it.isActive }
            ?: apps.firstOrNull()
        val root = try { window?.root } catch (_: Throwable) { null }
            ?: service.rootInActiveWindow
            ?: return null
        val pkg = root.packageName?.toString()
        if (pkg == ownPackage) return null
        return root
    }

    private fun collect(
        node: AccessibilityNodeInfo,
        path: List<Int>,
        rootPackage: String?,
        depth: Int,
        out: MutableList<TargetNode>,
        byPath: MutableMap<List<Int>, AccessibilityNodeInfo>
    ) {
        if (depth > MAX_DEPTH || out.size >= MAX_NODES) return
        val rect = Rect()
        try { node.getBoundsInScreen(rect) } catch (_: Throwable) { return }
        val box = TargetBox(rect.left, rect.top, rect.right, rect.bottom)
        val actions = try { node.actionList } catch (_: Throwable) { null }
        val supportsClick = actions?.any { it.id == AccessibilityNodeInfo.ACTION_CLICK } == true
        val snapshot = TargetNode(
            path = path,
            packageName = (node.packageName?.toString() ?: rootPackage),
            viewId = node.viewIdResourceName,
            className = node.className?.toString(),
            box = box,
            clickable = node.isClickable,
            enabled = node.isEnabled,
            visible = node.isVisibleToUser,
            supportsClick = supportsClick
        )
        out.add(snapshot)
        byPath[path] = node

        val count = try { node.childCount } catch (_: Throwable) { 0 }
        for (i in 0 until count) {
            if (out.size >= MAX_NODES) return
            val child = try { node.getChild(i) } catch (_: Throwable) { null } ?: continue
            collect(child, path + i, rootPackage, depth + 1, out, byPath)
        }
    }

    companion object {
        private const val TAG = "StandTap"
        private const val MAX_NODES = 5000
        private const val MAX_DEPTH = 60
    }
}

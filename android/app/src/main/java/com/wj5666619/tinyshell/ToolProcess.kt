package com.wj5666619.tinyshell

import android.app.ActivityManager
import android.content.Context
import android.os.Process

/**
 * The tool page runs in a dedicated `:tool` process so each card can own a
 * separate WebView data directory. The home process only needs to know whether
 * that process is alive, and to stop it before switching to another card.
 */
object ToolProcess {
    private const val PROCESS_SUFFIX = ":tool"

    fun isRunning(context: Context): Boolean {
        val manager = context.getSystemService(ActivityManager::class.java) ?: return false
        val processName = context.packageName + PROCESS_SUFFIX
        return manager.runningAppProcesses.orEmpty().any { it.processName == processName }
    }

    /**
     * Both processes share the app UID, so the home process is allowed to stop
     * the tool process. This is deliberately synchronous: the next activity
     * must start in a fresh process to get a fresh WebView data directory.
     */
    fun stop(context: Context) {
        if (!isRunning(context)) return
        val manager = context.getSystemService(ActivityManager::class.java) ?: return
        val processName = context.packageName + PROCESS_SUFFIX
        manager.runningAppProcesses.orEmpty()
            .firstOrNull { it.processName == processName }
            ?.let { Process.killProcess(it.pid) }
    }
}

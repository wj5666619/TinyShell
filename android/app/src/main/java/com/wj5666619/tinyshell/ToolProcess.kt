package com.wj5666619.tinyshell

import android.app.ActivityManager
import android.content.Context
import android.os.Process
import android.os.SystemClock

/**
 * The Android client keeps up to three tool pages alive. Each page runs in a
 * fixed `:toolN` process, because Android only allows one WebView data
 * directory suffix per process. A slot can be reused for another tool only
 * after its process has exited.
 */
object ToolProcess {
    private val SUFFIXES = arrayOf(":tool0", ":tool1", ":tool2")

    fun suffix(slot: Int): String = SUFFIXES[slot.coerceIn(0, SUFFIXES.lastIndex)]

    fun isRunning(context: Context, slot: Int): Boolean = pid(context, slot) != null

    fun stopSlot(context: Context, slot: Int) {
        val pid = pid(context, slot) ?: return
        Process.killProcess(pid)
        // Start the replacement activity only after Android has reaped the old
        // process; otherwise it may reuse the old WebView data directory.
        val deadline = SystemClock.uptimeMillis() + 1500
        while (SystemClock.uptimeMillis() < deadline && isRunning(context, slot)) {
            SystemClock.sleep(50)
        }
    }

    fun stopAll(context: Context) {
        for (slot in SUFFIXES.indices) stopSlot(context, slot)
    }

    private fun pid(context: Context, slot: Int): Int? {
        val manager = context.getSystemService(ActivityManager::class.java) ?: return null
        val processName = context.packageName + suffix(slot)
        return manager.runningAppProcesses.orEmpty()
            .firstOrNull { it.processName == processName }
            ?.pid
    }
}

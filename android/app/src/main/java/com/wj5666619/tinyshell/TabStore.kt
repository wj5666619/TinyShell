package com.wj5666619.tinyshell

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.RandomAccessFile
import java.util.concurrent.atomic.AtomicLong

/**
 * A tool page that is currently open. Android can only initialise one WebView
 * data directory per process, so each open tab owns a fixed process slot and
 * therefore its own cookie jar.
 */
data class OpenTab(
    val id: String,
    val name: String,
    val target: String,
    val partition: String,
    val slot: Int,
    val lastActive: Long
) {
    fun toJson(): JSONObject = JSONObject().apply {
        put("id", id)
        put("name", name)
        put("target", target)
        put("partition", partition)
        put("slot", slot)
        put("lastActive", lastActive)
    }

    companion object {
        fun fromJson(json: JSONObject): OpenTab = OpenTab(
            id = json.optString("id"),
            name = json.optString("name"),
            target = json.optString("target"),
            partition = json.optString("partition"),
            slot = json.optInt("slot", 0).coerceIn(0, TabStore.MAX_TABS - 1),
            lastActive = json.optLong("lastActive", 0L)
        )
    }
}

object TabStore {
    const val MAX_TABS = 3

    private const val FILE_NAME = "open-tabs.json"
    private const val LOCK_NAME = "open-tabs.lock"

    // Used only for ordering writes inside one process. Cross-process writes
    // are serialised with the lock file below.
    private val sequence = AtomicLong(0)

    fun load(context: Context): MutableList<OpenTab> = withLock(context) {
        loadUnlocked(context)
    }

    fun upsert(context: Context, tab: OpenTab): MutableList<OpenTab> = withLock(context) {
        val tabs = loadUnlocked(context)
        tabs.removeAll { it.id == tab.id || (it.slot == tab.slot && it.id != tab.id) }
        tabs.add(tab)
        tabs.sortBy { it.slot }
        saveUnlocked(context, tabs)
        tabs
    }

    fun touch(context: Context, id: String, now: Long): MutableList<OpenTab> = withLock(context) {
        val tabs = loadUnlocked(context)
        // Data class properties are vals, so rebuild the one item that changed.
        val updated = tabs.map { if (it.id == id) it.copy(lastActive = now) else it }
        saveUnlocked(context, updated.toMutableList())
        updated.toMutableList()
    }

    fun remove(context: Context, id: String): MutableList<OpenTab> = withLock(context) {
        val tabs = loadUnlocked(context).filterNot { it.id == id }.toMutableList()
        saveUnlocked(context, tabs)
        tabs
    }

    fun clear(context: Context) = withLock(context) {
        saveUnlocked(context, mutableListOf())
    }

    fun nextActive(): Long = System.currentTimeMillis() * 1000 + (sequence.incrementAndGet() % 1000)

    private fun loadUnlocked(context: Context): MutableList<OpenTab> {
        val file = file(context)
        if (!file.exists()) return mutableListOf()
        val text = runCatching { file.readText() }.getOrNull().orEmpty()
        if (text.isBlank()) return mutableListOf()
        val array = runCatching { JSONArray(text) }.getOrNull() ?: return mutableListOf()
        val tabs = mutableListOf<OpenTab>()
        for (index in 0 until array.length()) {
            val item = array.optJSONObject(index) ?: continue
            val tab = runCatching { OpenTab.fromJson(item) }.getOrNull() ?: continue
            if (tab.id.isNotBlank() && tab.target.isNotBlank()) tabs.add(tab)
        }
        // Defensive: never keep two tabs in one process slot or more than MAX.
        val seenSlots = mutableSetOf<Int>()
        return tabs
            .sortedByDescending { it.lastActive }
            .filter { seenSlots.add(it.slot) }
            .take(MAX_TABS)
            .sortedBy { it.slot }
            .toMutableList()
    }

    private fun saveUnlocked(context: Context, tabs: List<OpenTab>) {
        val file = file(context)
        val temp = File(context.filesDir, "$FILE_NAME.tmp")
        val array = JSONArray()
        tabs.forEach { array.put(it.toJson()) }
        temp.writeText(array.toString())
        if (file.exists()) file.delete()
        if (!temp.renameTo(file)) {
            temp.copyTo(file, overwrite = true)
            temp.delete()
        }
    }

    private fun file(context: Context) = File(context.filesDir, FILE_NAME)

    private fun <T> withLock(context: Context, block: () -> T): T {
        val lockFile = File(context.filesDir, LOCK_NAME)
        return RandomAccessFile(lockFile, "rw").use { file ->
            file.channel.use { channel ->
                val lock = channel.lock()
                try {
                    block()
                } finally {
                    lock.release()
                }
            }
        }
    }
}

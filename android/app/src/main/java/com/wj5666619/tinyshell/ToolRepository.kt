package com.wj5666619.tinyshell

import android.content.Context
import android.util.Log
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.time.Duration
import java.time.Instant

class ToolRepository(private val context: Context) {
    private val file = File(context.filesDir, "tools.json")
    private val tombstoneDays = 30L

    fun load(): List<Tool> {
        if (!file.exists()) {
            val seeded = parse(readAssets())
            save(seeded)
            return seeded
        }

        val raw = runCatching { file.readText(Charsets.UTF_8) }.getOrNull()
        if (raw != null) {
            val parsed = runCatching { parse(raw) }.getOrNull()
            if (parsed != null) {
                val normalized = normalize(withBundledIcons(parsed))
                if (normalized != parsed) save(normalized)
                return normalized
            }
            // Never replace unreadable user data with the bundled list. Keep
            // a copy for manual recovery, then show the bundled cards.
            runCatching { file.copyTo(File(context.filesDir, "tools.json.corrupt"), overwrite = true) }
            Log.w("TinyShell", "parse tools failed; damaged file kept as tools.json.corrupt")
        }
        return normalize(parse(readAssets()))
    }

    fun save(tools: List<Tool>) {
        val tmp = File(context.filesDir, "tools.json.tmp")
        val payload = JSONObject().put("tools", JSONArray().also { arr ->
            tools.forEach { arr.put(it.toJson()) }
        }).toString(2)
        FileOutputStream(tmp).use { out ->
            out.write(payload.toByteArray(Charsets.UTF_8))
            out.fd.sync()
        }
        if (!tmp.renameTo(file)) {
            file.writeText(payload, Charsets.UTF_8)
            tmp.delete()
        }
    }

    /** Snapshot before a sync overwrites the local library. */
    fun backup(): File? {
        if (!file.exists()) return null
        val target = File(context.filesDir, "tools.json.bak")
        return runCatching {
            file.copyTo(target, overwrite = true)
            target
        }.getOrNull()
    }

    private fun readAssets(): String =
        context.assets.open("tools.json").bufferedReader(Charsets.UTF_8).use { it.readText() }

    /** Old local libraries have no icon field; fill it from the bundled catalog by id. */
    private fun withBundledIcons(tools: List<Tool>): List<Tool> {
        val bundled = runCatching { parse(readAssets()) }.getOrNull() ?: return tools
        val icons = bundled.mapNotNull { tool ->
            tool.icon.takeIf { it.isNotBlank() }?.let { tool.id to it }
        }.toMap()
        if (icons.isEmpty()) return tools
        return tools.map { tool ->
            if (tool.icon.isBlank()) icons[tool.id]?.let { tool.copy(icon = it) } ?: tool else tool
        }
    }

    fun active(tools: List<Tool>): List<Tool> =
        tools.filter { !it.deleted && it.target.isNotBlank() }

    fun add(tools: MutableList<Tool>, tool: Tool): Tool {
        val withTime = tool.copy(
            id = tool.id.ifBlank { java.util.UUID.randomUUID().toString() },
            updatedAt = Tool.now(),
            deleted = false
        )
        tools.add(withTime)
        save(tools)
        return withTime
    }

    fun update(tools: MutableList<Tool>, tool: Tool) {
        val index = tools.indexOfFirst { it.id == tool.id }
        if (index < 0) return
        tools[index] = tool.copy(updatedAt = Tool.now(), deleted = false)
        save(tools)
    }

    fun delete(tools: MutableList<Tool>, id: String) {
        val index = tools.indexOfFirst { it.id == id }
        if (index < 0) return
        tools[index] = tools[index].copy(deleted = true, updatedAt = Tool.now())
        save(tools)
    }

    private fun parse(raw: String): List<Tool> {
        return try {
            val root = JSONObject(raw)
            val arr = root.optJSONArray("tools") ?: JSONArray()
            buildList {
                for (i in 0 until arr.length()) {
                    val item = arr.optJSONObject(i) ?: continue
                    add(Tool.fromJson(item))
                }
            }
        } catch (e: Exception) {
            Log.w("TinyShell", "parse tools failed", e)
            throw e
        }
    }

    private fun normalize(tools: List<Tool>): List<Tool> {
        val now = Instant.now()
        val kept = tools.filter { tool ->
            if (!tool.deleted) true
            else {
                val at = runCatching { Instant.parse(tool.updatedAt) }.getOrDefault(now)
                Duration.between(at, now).toDays() <= tombstoneDays
            }
        }
        return kept.map { tool ->
            if (tool.updatedAt.isBlank()) tool.copy(updatedAt = Tool.now()) else tool
        }
    }
}

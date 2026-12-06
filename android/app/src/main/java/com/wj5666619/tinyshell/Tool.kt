package com.wj5666619.tinyshell

import org.json.JSONObject
import java.time.Instant

/**
 * A card in the Android shell. Local pages use [path] relative to
 * `assets/webapp/`; online pages use [url].
 */
data class Tool(
    var id: String,
    var name: String,
    var description: String = "",
    var icon: String = "",
    var url: String = "",
    var path: String = "",
    var color: String = "#4F9BFF",
    var partition: String = "",
    var updatedAt: String = "",
    var deleted: Boolean = false,
    /**
     * Unknown fields from the shared tools.json (badge, devTools, zoom,
     * inject, ...). Android only renders [icon] itself, but keeping the rest
     * intact prevents an Android sync from stripping Windows-only settings.
     */
    var extra: String = "{}"
) {
    val isOnline: Boolean get() = url.startsWith("https://") || url.startsWith("http://")
    val isLocal: Boolean get() = path.isNotBlank()

    val target: String
        get() = when {
            isOnline -> url
            isLocal -> "file:///android_asset/webapp/${path.trimStart('/')}"
            else -> ""
        }

    val subtitle: String
        get() = when {
            isOnline -> url
            isLocal -> "内置页面 · $path"
            else -> "未配置地址"
        }

    fun contentEquals(other: Tool): Boolean =
        name == other.name &&
            description == other.description &&
            icon == other.icon &&
            url == other.url &&
            path == other.path &&
            color == other.color

    fun toJson(): JSONObject = JSONObject().apply {
        // Start from the preserved foreign fields, then overwrite the fields
        // this Android client owns.
        runCatching { JSONObject(extra) }.getOrNull()?.let { preserved ->
            for (key in preserved.keys()) put(key, preserved.opt(key))
        }
        put("id", id)
        put("name", name)
        put("description", description)
        if (icon.isNotBlank()) put("icon", icon) else remove("icon")
        put("color", color)
        put("partition", partition.ifBlank { id })
        put("updatedAt", updatedAt)
        put("deleted", deleted)
        if (url.isNotBlank()) put("url", url)
        if (path.isNotBlank()) put("path", path)
        if (url.isBlank()) remove("url")
        if (path.isBlank()) remove("path")
    }

    companion object {
        private val knownFields = setOf(
            "id", "name", "description", "icon", "url", "path", "color",
            "partition", "updatedAt", "deleted"
        )

        fun fromJson(json: JSONObject): Tool {
            val extra = JSONObject()
            for (key in json.keys()) {
                if (key !in knownFields) extra.put(key, json.opt(key))
            }
            return Tool(
                id = json.optString("id").ifBlank { java.util.UUID.randomUUID().toString() },
                name = json.optString("name").trim().take(40).ifBlank { "未命名工具" },
                description = json.optString("description").trim().take(160),
                icon = json.optString("icon").trim(),
                url = json.optString("url").trim(),
                path = json.optString("path").trim(),
                color = normalizeColor(json.optString("color")),
                partition = json.optString("partition").trim(),
                updatedAt = json.optString("updatedAt").ifBlank { now() },
                deleted = json.optBoolean("deleted", false),
                extra = if (extra.length() == 0) "{}" else extra.toString()
            )
        }

        fun now(): String = Instant.now().toString()

        fun normalizeColor(value: String): String =
            if (Regex("#[0-9a-fA-F]{6}").matches(value)) value.uppercase() else "#4F9BFF"
    }
}

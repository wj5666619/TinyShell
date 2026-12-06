package com.wj5666619.tinyshell

import android.content.Context
import android.util.Log
import org.json.JSONArray
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.time.Duration
import java.time.Instant
import java.util.Base64

data class SyncConfig(
    var url: String = "",
    var user: String = "",
    var deviceId: String = "",
    var lastSyncAt: String = ""
)

data class SyncResult(
    val added: Int,
    val updated: Int,
    val deleted: Int,
    val message: String
)

/**
 * WebDAV sync mirroring the Windows schema: one JSON file, ETag/If-Match,
 * id-based merge, tombstones retained for 30 days. Android keeps the password
 * in Keystore-backed [SecretStore], never in sync-config.json.
 */
class SyncManager(context: Context, private val repo: ToolRepository) {
    private val configFile = File(context.filesDir, "sync-config.json")
    private val stateFile = File(context.filesDir, "sync-state.json")
    private val secret = SecretStore(context)
    private val tombstoneDays = 30L

    fun loadConfig(): SyncConfig {
        if (!configFile.exists()) return SyncConfig(deviceId = newDeviceId())
        return runCatching {
            val json = JSONObject(configFile.readText(Charsets.UTF_8))
            SyncConfig(
                url = json.optString("url"),
                user = json.optString("user"),
                deviceId = json.optString("deviceId").ifBlank { newDeviceId() },
                lastSyncAt = json.optString("lastSyncAt")
            )
        }.getOrElse { SyncConfig(deviceId = newDeviceId()) }
    }

    fun saveConfig(url: String, user: String, password: String) {
        val normalized = url.trim()
        require(normalized.startsWith("https://") || normalized.startsWith("http://")) {
            "同步地址必须是 http:// 或 https://"
        }
        val current = loadConfig()
        val config = current.copy(
            url = normalized,
            user = user.trim(),
            deviceId = current.deviceId.ifBlank { newDeviceId() }
        )
        configFile.writeText(JSONObject().apply {
            put("url", config.url)
            put("user", config.user)
            put("deviceId", config.deviceId)
            put("lastSyncAt", config.lastSyncAt)
        }.toString(2), Charsets.UTF_8)
        if (password.isNotBlank()) secret.save(password)
    }

    fun hasPassword(): Boolean = secret.hasSecret()

    fun sync(): SyncResult {
        val config = loadConfig()
        if (config.url.isBlank()) throw IllegalStateException("还没有配置 WebDAV 地址")
        val password = secret.load() ?: ""
        if (password.isBlank()) throw IllegalStateException("还没有保存 WebDAV 密码")

        var etag: String? = null
        repeat(3) { attempt ->
            val remote = fetchRemote(config, password, etag)
            etag = remote.second
            val remotePackage = remote.first
            val local = repo.load()
            val state = loadState()
            val firstSync = state.tools.isEmpty()
            val merged = merge(local, remotePackage?.tools ?: emptyList(), state, firstSync)
            val packageJson = buildPackage(merged)
            val put = request(
                url = config.url,
                method = "PUT",
                user = config.user,
                password = password,
                body = packageJson,
                ifMatch = etag
            )
            when {
                put.code == 412 -> {
                    Log.i("TinyShell", "sync ETag changed, retry ${attempt + 1}")
                }
                put.code in 200..299 -> {
                    repo.backup()
                    repo.save(merged)
                    saveState(buildState(merged))
                    config.lastSyncAt = Tool.now()
                    saveConfigTimestamp(config)
                    val activeLocal = local.filter { !it.deleted }
                    val activeMerged = merged.filter { !it.deleted }
                    val added = activeMerged.count { it.id !in activeLocal.map { t -> t.id } }
                    val updated = activeMerged.count { candidate ->
                        val before = activeLocal.firstOrNull { it.id == candidate.id }
                        before != null && !before.contentEquals(candidate)
                    }
                    val deleted = activeLocal.count { it.id !in activeMerged.map { t -> t.id } }
                    return SyncResult(added, updated, deleted, "同步完成：新增 $added，更新 $updated，删除 $deleted")
                }
                put.code == 401 -> throw IllegalStateException("WebDAV 认证失败，请检查用户名和密码")
                else -> throw IllegalStateException("同步失败：HTTP ${put.code}")
            }
        }
        throw IllegalStateException("WebDAV 文件正在被其他设备修改，已重试 3 次，请稍后再试")
    }

    private fun fetchRemote(config: SyncConfig, password: String, etag: String?): Pair<RemotePackage?, String?> {
        val get = request(config.url, "GET", config.user, password, null, null)
        if (get.code == 404) return Pair(null, null)
        if (get.code == 401) throw IllegalStateException("WebDAV 认证失败，请检查用户名和密码")
        if (get.code !in 200..299) throw IllegalStateException("读取同步文件失败：HTTP ${get.code}")
        val parsed = RemotePackage.fromJson(JSONObject(get.body))
        return Pair(parsed, get.etag)
    }

    private fun merge(
        local: List<Tool>,
        remote: List<Tool>,
        state: RemotePackage,
        firstSync: Boolean
    ): List<Tool> {
        val localMap = local.associateBy { it.id }
        val remoteMap = remote.associateBy { it.id }
        val selected = LinkedHashMap<String, Tool>()
        for (localTool in localMap.values) {
            val remoteTool = remoteMap[localTool.id]
            val remoteWins = remoteTool != null && (firstSync || timestamp(remoteTool.updatedAt) >= timestamp(localTool.updatedAt))
            selected[localTool.id] = if (remoteWins) remoteTool!! else localTool
        }
        for (remoteTool in remoteMap.values) {
            selected.putIfAbsent(remoteTool.id, remoteTool)
        }
        val now = Instant.now()
        return selected.values.filter { tool ->
            if (!tool.deleted) true
            else Duration.between(timestamp(tool.updatedAt), now).toDays() <= tombstoneDays
        }
    }

    private fun buildPackage(tools: List<Tool>): String {
        val config = loadConfig()
        val arr = JSONArray()
        tools.forEach { arr.put(it.toJson()) }
        return JSONObject().apply {
            put("schema", 2)
            put("deviceId", config.deviceId)
            put("updatedAt", Tool.now())
            put("tools", arr)
        }.toString(2)
    }

    private fun buildState(tools: List<Tool>): RemotePackage =
        RemotePackage("2", loadConfig().deviceId, Tool.now(), tools)

    private fun loadState(): RemotePackage {
        if (!stateFile.exists()) return RemotePackage("2", loadConfig().deviceId, "", emptyList())
        return runCatching {
            RemotePackage.fromJson(JSONObject(stateFile.readText(Charsets.UTF_8)))
        }.getOrElse { RemotePackage("2", loadConfig().deviceId, "", emptyList()) }
    }

    private fun saveState(state: RemotePackage) {
        val arr = JSONArray()
        state.tools.forEach { arr.put(it.toJson()) }
        stateFile.writeText(JSONObject().apply {
            put("schema", 2)
            put("deviceId", state.deviceId)
            put("updatedAt", Tool.now())
            put("tools", arr)
        }.toString(2), Charsets.UTF_8)
    }

    private fun saveConfigTimestamp(config: SyncConfig) {
        configFile.writeText(JSONObject().apply {
            put("url", config.url)
            put("user", config.user)
            put("deviceId", config.deviceId)
            put("lastSyncAt", config.lastSyncAt)
        }.toString(2), Charsets.UTF_8)
    }

    private fun request(
        url: String,
        method: String,
        user: String,
        password: String,
        body: String?,
        ifMatch: String?
    ): HttpResponse {
        val conn = URL(url).openConnection() as HttpURLConnection
        try {
            conn.requestMethod = method
            conn.connectTimeout = 15000
            conn.readTimeout = 20000
            conn.instanceFollowRedirects = true
            conn.setRequestProperty("Accept", "application/json")
            conn.setRequestProperty("User-Agent", "TinyShell-Android/0.6")
            if (user.isNotBlank() || password.isNotBlank()) {
                val token = Base64.getEncoder()
                    .encodeToString("$user:$password".toByteArray(Charsets.UTF_8))
                conn.setRequestProperty("Authorization", "Basic $token")
            }
            if (ifMatch != null) conn.setRequestProperty("If-Match", ifMatch)
            if (body != null) {
                conn.doOutput = true
                conn.setRequestProperty("Content-Type", "application/json; charset=utf-8")
                val bytes = body.toByteArray(Charsets.UTF_8)
                conn.setFixedLengthStreamingMode(bytes.size)
                conn.outputStream.use { it.write(bytes) }
            }
            val code = conn.responseCode
            val text = (if (code in 200..299) conn.inputStream else conn.errorStream)
                ?.bufferedReader(Charsets.UTF_8)?.use { it.readText() } ?: ""
            return HttpResponse(code, text, conn.getHeaderField("ETag"))
        } finally {
            conn.disconnect()
        }
    }

    private fun timestamp(value: String): Instant =
        runCatching { Instant.parse(value) }.getOrDefault(Instant.EPOCH)

    private fun newDeviceId(): String = java.util.UUID.randomUUID().toString().replace("-", "")

    private data class HttpResponse(val code: Int, val body: String, val etag: String?)

    private data class RemotePackage(
        val schema: String,
        val deviceId: String,
        val updatedAt: String,
        val tools: List<Tool>
    ) {
        companion object {
            fun fromJson(json: JSONObject): RemotePackage {
                val arr = json.optJSONArray("tools") ?: JSONArray()
                val tools = buildList {
                    for (i in 0 until arr.length()) {
                        arr.optJSONObject(i)?.let { add(Tool.fromJson(it)) }
                    }
                }
                return RemotePackage(
                    schema = json.optString("schema"),
                    deviceId = json.optString("deviceId"),
                    updatedAt = json.optString("updatedAt"),
                    tools = tools
                )
            }
        }
    }
}

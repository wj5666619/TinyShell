package com.wj5666619.tinyshell

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import android.util.Log
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.io.IOException
import java.net.ConnectException
import java.net.HttpURLConnection
import java.net.SocketTimeoutException
import java.net.URL
import java.net.UnknownHostException
import java.security.MessageDigest
import java.util.Locale
import java.util.concurrent.TimeUnit

data class UpdateInfo(
    val version: String,
    val url: String,
    val sha256: String,
    val size: Long,
    val notes: String,
    val downloadUrls: List<String> = listOf(url)
)

class UpdateCheckException(val attempts: List<String>) : Exception(
    if (attempts.isEmpty()) {
        "更新检查失败：没有可用的更新地址"
    } else {
        "更新检查失败，已尝试以下地址：\n\n" + attempts.joinToString("\n")
    }
)

/**
 * Reads the cross-platform latest.json, using platforms.android-arm64 when
 * present. Older manifests without platforms fall back to the top-level fields.
 * The APK is downloaded to a private cache and checked against the manifest
 * SHA-256 and size before it is handed to the system installer.
 *
 * Since 0.6.5 the manifest address list is tried in order. A failed or stale
 * source no longer stops the check; only when every source fails does it
 * surface the per-address reasons.
 */
class UpdateManager(private val context: Context) {

    fun check(): UpdateInfo? {
        val attempts = mutableListOf<String>()
        val sources = updateSources()
        if (sources.isEmpty()) throw UpdateCheckException(emptyList())
        var sawManifest = false

        for (raw in sources) {
            val url = raw.trim()
            if (url.isEmpty()) continue
            try {
                val info = checkOne(url)
                if (info == null) {
                    sawManifest = true
                    Log.w(TAG, "update source has no android entry: $url")
                    continue
                }
                sawManifest = true
                if (compareVersions(info.version, BuildConfig.VERSION_NAME) > 0) {
                    Log.i(TAG, "update check source ok: $url -> ${info.version}")
                    return info
                }
                Log.i(TAG, "update source is current or older: $url -> ${info.version}")
            } catch (error: Exception) {
                val reason = "${displayUrl(url)}：${friendly(error)}"
                attempts.add(reason)
                Log.w(TAG, "update check source failed: $url: ${error.javaClass.simpleName}: ${error.message}")
            }
        }

        if (!sawManifest && attempts.isNotEmpty()) throw UpdateCheckException(attempts)
        return null
    }

    private fun updateSources(): List<String> =
        BuildConfig.UPDATE_URLS.split('|')
            .map { it.trim() }
            .filter { it.isNotEmpty() }
            .distinct()

    private fun checkOne(url: String): UpdateInfo? {
        val connection = URL(url).openConnection() as HttpURLConnection
        try {
            connection.requestMethod = "GET"
            connection.connectTimeout = TimeUnit.SECONDS.toMillis(15).toInt()
            connection.readTimeout = TimeUnit.SECONDS.toMillis(20).toInt()
            connection.instanceFollowRedirects = true
            connection.setRequestProperty("Accept", "application/json")
            connection.setRequestProperty("User-Agent", "TinyShell-Android/${BuildConfig.VERSION_NAME}")
            val code = connection.responseCode
            if (code !in 200..299) throw IllegalStateException("更新清单 HTTP $code")
            val text = connection.inputStream.bufferedReader(Charsets.UTF_8).use { it.readText() }
            val root = JSONObject(text)
            val platforms = root.optJSONObject("platforms")
            val platform = platforms?.optJSONObject("android-arm64")
            if (platforms != null && platform == null) return null
            val source = platform ?: root

            val version = source.optString("version").trim()
            val apkUrl = source.optString("url").trim()
            val sha = source.optString("sha256").trim().lowercase(Locale.ROOT)
            val size = source.optLong("size", 0L)
            val notes = source.optString("notes").ifBlank { root.optString("notes") }

            if (version.isBlank() || apkUrl.isBlank()) {
                throw IllegalStateException("清单缺少 version 或 url")
            }
            if (!apkUrl.startsWith("https://")) throw IllegalStateException("更新地址必须是 https")
            if (!SHA256.matches(sha)) throw IllegalStateException("更新清单 SHA-256 格式不正确")
            if (size <= 0L) throw IllegalStateException("更新清单文件大小无效")

            val mirrors = mutableListOf<String>()
            val array = source.optJSONArray("downloadUrls")
            if (array != null) {
                for (i in 0 until array.length()) {
                    val raw = array.optString(i).trim()
                    if (raw.isEmpty()) continue
                    if (!raw.startsWith("https://")) {
                        throw IllegalStateException("下载地址必须是 https：$raw")
                    }
                    if (raw !in mirrors) mirrors.add(raw)
                }
            }
            if (mirrors.isEmpty()) mirrors.add(apkUrl)
            return UpdateInfo(version, apkUrl, sha, size, notes, mirrors)
        } finally {
            connection.disconnect()
        }
    }

    private fun displayUrl(url: String): String {
        val uri = runCatching { Uri.parse(url) }.getOrNull() ?: return url
        val host = uri.host ?: return url
        return if (uri.port == -1) "$host${uri.path}" else "$host:${uri.port}${uri.path}"
    }

    private fun friendly(error: Throwable): String = when (error) {
        is SocketTimeoutException -> "请求超时"
        is UnknownHostException -> "域名解析失败"
        is ConnectException -> "无法连接"
        is IOException -> "网络错误：${error.message ?: error.javaClass.simpleName}"
        else -> error.message ?: error.javaClass.simpleName
    }

    fun download(info: UpdateInfo): File {
        val dir = File(context.cacheDir, "updates").apply { mkdirs() }
        val target = File(dir, "TinyShell-${info.version}.apk")
        if (target.exists() && target.length() == info.size && sha256(target) == info.sha256) {
            return target
        }
        val part = File(dir, "TinyShell-${info.version}.part")
        val attempts = mutableListOf<String>()
        for (raw in info.downloadUrls) {
            val url = raw.trim()
            if (url.isEmpty()) continue
            try {
                downloadOne(url, info, target, part)
                if (attempts.isNotEmpty()) Log.i(TAG, "download succeeded after ${attempts.size} failures: $url")
                return target
            } catch (error: Exception) {
                val reason = "${displayUrl(url)}：${friendly(error)}"
                attempts.add(reason)
                Log.w(TAG, "download source failed: $url: ${error.javaClass.simpleName}: ${error.message}")
                part.delete()
            }
        }
        throw IllegalStateException(
            if (attempts.isEmpty()) {
                "更新包下载失败：没有可用的下载地址"
            } else {
                "更新包下载失败，已尝试以下地址：\n\n" + attempts.joinToString("\n")
            }
        )
    }

    private fun downloadOne(url: String, info: UpdateInfo, target: File, part: File) {
        if (part.exists()) part.delete()
        val connection = URL(url).openConnection() as HttpURLConnection
        try {
            connection.requestMethod = "GET"
            connection.connectTimeout = TimeUnit.SECONDS.toMillis(20).toInt()
            connection.readTimeout = TimeUnit.SECONDS.toMillis(60).toInt()
            connection.instanceFollowRedirects = true
            connection.setRequestProperty("User-Agent", "TinyShell-Android/${BuildConfig.VERSION_NAME}")
            val code = connection.responseCode
            if (code !in 200..299) throw IllegalStateException("下载 APK 失败：HTTP $code")
            connection.inputStream.use { input ->
                part.outputStream().use { output -> input.copyTo(output) }
            }
        } finally {
            connection.disconnect()
        }

        val actualSize = part.length()
        if (actualSize != info.size) {
            part.delete()
            throw IllegalStateException("APK 大小不一致：$actualSize / ${info.size}")
        }
        val actual = sha256(part)
        if (actual != info.sha256) {
            part.delete()
            throw IllegalStateException("APK SHA-256 不一致，已删除下载文件")
        }
        if (!part.renameTo(target)) {
            target.delete()
            if (!part.renameTo(target)) throw IllegalStateException("无法保存更新文件")
        }
    }

    /**
     * Opens the system installer. Android 8+ requires the user to allow
     * "install unknown apps"; if not granted, the settings page is opened and
     * the caller can retry after returning.
     */
    fun install(file: File) {
        if (!context.packageManager.canRequestPackageInstalls()) {
            context.startActivity(
                Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:${context.packageName}"))
                    .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            )
            throw IllegalStateException("请先允许「小壳」安装未知应用，返回后再点一次安装")
        }
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.files", file)
        context.startActivity(
            Intent(Intent.ACTION_VIEW)
                .setDataAndType(uri, "application/vnd.android.package-archive")
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
        )
    }

    private fun sha256(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { input ->
            val buffer = ByteArray(8192)
            while (true) {
                val read = input.read(buffer)
                if (read <= 0) break
                digest.update(buffer, 0, read)
            }
        }
        return digest.digest().joinToString("") {
            (it.toInt() and 0xff).toString(16).padStart(2, '0')
        }
    }

    private fun compareVersions(a: String, b: String): Int {
        val left = a.substringBefore('-').split('.').map { it.toIntOrNull() ?: 0 }
        val right = b.substringBefore('-').split('.').map { it.toIntOrNull() ?: 0 }
        for (i in 0 until maxOf(left.size, right.size)) {
            val x = left.getOrElse(i) { 0 }
            val y = right.getOrElse(i) { 0 }
            if (x != y) return x.compareTo(y)
        }
        return 0
    }

    companion object {
        private const val TAG = "TinyShellUpdate"
        private val SHA256 = Regex("[a-f0-9]{64}")
    }
}

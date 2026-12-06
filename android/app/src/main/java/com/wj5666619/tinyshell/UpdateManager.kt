package com.wj5666619.tinyshell

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.provider.Settings
import androidx.core.content.FileProvider
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import java.util.Locale
import java.util.concurrent.TimeUnit

data class UpdateInfo(
    val version: String,
    val url: String,
    val sha256: String,
    val size: Long,
    val notes: String
)

/**
 * Reads the cross-platform latest.json, using platforms.android-arm64 when
 * present. Older manifests without platforms fall back to the top-level fields.
 * The APK is downloaded to a private cache and checked against the manifest
 * SHA-256 and size before it is handed to the system installer.
 */
class UpdateManager(private val context: Context) {

    fun check(): UpdateInfo? {
        val connection = URL(BuildConfig.UPDATE_URL).openConnection() as HttpURLConnection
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
            val url = source.optString("url").trim()
            val sha = source.optString("sha256").trim().lowercase(Locale.ROOT)
            val size = source.optLong("size", 0L)
            val notes = source.optString("notes").ifBlank { root.optString("notes") }

            if (version.isBlank() || url.isBlank()) return null
            if (!url.startsWith("https://")) throw IllegalStateException("更新地址必须是 https")
            if (!SHA256.matches(sha)) throw IllegalStateException("更新清单 SHA-256 格式不正确")
            if (size <= 0L) throw IllegalStateException("更新清单文件大小无效")
            if (compareVersions(version, BuildConfig.VERSION_NAME) <= 0) return null
            return UpdateInfo(version, url, sha, size, notes)
        } finally {
            connection.disconnect()
        }
    }

    fun download(info: UpdateInfo): File {
        val dir = File(context.cacheDir, "updates").apply { mkdirs() }
        val target = File(dir, "TinyShell-${info.version}.apk")
        if (target.exists() && target.length() == info.size && sha256(target) == info.sha256) {
            return target
        }
        val part = File(dir, "TinyShell-${info.version}.part")
        if (part.exists()) part.delete()

        val connection = URL(info.url).openConnection() as HttpURLConnection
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
        return target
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
        private val SHA256 = Regex("[a-f0-9]{64}")
    }
}

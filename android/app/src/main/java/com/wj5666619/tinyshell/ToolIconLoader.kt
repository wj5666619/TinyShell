package com.wj5666619.tinyshell

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.util.Base64
import android.util.LruCache
import java.io.File
import java.net.HttpURLConnection
import java.net.URI
import java.net.URL
import java.security.MessageDigest
import java.util.Collections
import java.util.concurrent.Executors

/**
 * Loads a tool icon without adding an image library.
 *
 * Sources, in order:
 * 1. the card's own `icon` field (http(s), data URL or relative asset);
 * 2. for an online card without a usable icon, the site's apple-touch-icon,
 *    favicon.png and favicon.ico;
 * 3. Google's favicon service as a last resort (returns PNG, which
 *    BitmapFactory can decode; many /favicon.ico files are ICO and cannot).
 *
 * Successful images are kept in a small memory cache and on disk, so the
 * workbench does not refetch six icons every time it redraws.
 */
object ToolIconLoader {
    private val executor = Executors.newFixedThreadPool(3)
    private val main = Handler(Looper.getMainLooper())
    private val failed: MutableSet<String> = Collections.synchronizedSet(mutableSetOf())

    private val memory = object : LruCache<String, Bitmap>(12 * 1024 * 1024) {
        override fun sizeOf(key: String, value: Bitmap): Int = value.byteCount
    }

    fun load(context: Context, tool: Tool, onDone: (Bitmap?) -> Unit) {
        val sources = sources(tool)
        if (sources.isEmpty()) {
            onDone(null)
            return
        }

        val key = sources.first()
        memory.get(key)?.let {
            onDone(it)
            return
        }
        if (failed.contains(key)) {
            onDone(null)
            return
        }

        val app = context.applicationContext
        executor.execute {
            var result: Bitmap? = null
            var resultSource = key
            val candidates = sources(tool)
            for (source in candidates) {
                if (failed.contains(source)) continue
                val bitmap = readBitmap(app, source)
                if (bitmap != null) {
                    result = bitmap
                    resultSource = source
                    break
                }
                failed.add(source)
            }

            // Many sites put their PNG icon at a non-standard path, or only
            // expose an ICO at /favicon.ico. Read the page's <link rel="icon">
            // before giving up on the monogram.
            if (result == null && tool.isOnline) {
                val discovered = discoverIcons(tool.url)
                for (source in discovered) {
                    if (failed.contains(source)) continue
                    val bitmap = readBitmap(app, source)
                    if (bitmap != null) {
                        result = bitmap
                        resultSource = source
                        break
                    }
                    failed.add(source)
                }
            }

            // Last resort: Google's service returns a decodable PNG even for
            // sites that only publish an ICO. It is optional and may be
            // unreachable; the caller falls back to the monogram.
            if (result == null && tool.isOnline) {
                val host = runCatching { Uri.parse(tool.url).host }.getOrNull()
                val google = host?.let { "https://www.google.com/s2/favicons?domain=$it&sz=64" }
                if (!google.isNullOrBlank() && !failed.contains(google)) {
                    val bitmap = readBitmap(app, google)
                    if (bitmap != null) {
                        result = bitmap
                        resultSource = google
                    } else {
                        failed.add(google)
                    }
                }
            }

            if (result != null) {
                memory.put(key, result)
                if (resultSource != key) memory.put(resultSource, result)
            }
            main.post { onDone(result) }
        }
    }

    private fun sources(tool: Tool): List<String> {
        val result = mutableListOf<String>()
        val icon = tool.icon.trim()
        if (icon.isSupportedIcon()) result.add(icon)

        if (tool.isOnline) {
            val uri = runCatching { Uri.parse(tool.url) }.getOrNull()
            val authority = uri?.authority
            if (!authority.isNullOrBlank()) {
                // apple-touch-icon is usually a square PNG; favicon.ico is
                // frequently an ICO, which BitmapFactory cannot decode.
                result.add("https://$authority/apple-touch-icon.png")
                result.add("https://$authority/favicon.ico")
                if (tool.url.startsWith("http://")) {
                    result.add("http://$authority/apple-touch-icon.png")
                    result.add("http://$authority/favicon.ico")
                }
            }
        }
        return result.distinct()
    }

    private fun String.isSupportedIcon(): Boolean {
        if (isBlank()) return false
        if (startsWith("http://") || startsWith("https://")) return true
        if (startsWith("data:image/")) return true
        if (startsWith("file:///android_asset/")) return true
        if (startsWith("/") || Regex("^[A-Za-z]:\\\\").containsMatchIn(this)) return false
        return contains(".") && !contains("://")
    }

    private fun discoverIcons(pageUrl: String): List<String> {
        val html = downloadText(pageUrl) ?: return emptyList()
        val base = runCatching { URI(pageUrl) }.getOrNull() ?: return emptyList()
        val apple = mutableListOf<String>()
        val other = mutableListOf<String>()

        Regex("""(?is)<link\b[^>]*>""").findAll(html).forEach { match ->
            val tag = match.value
            val rel = attr(tag, "rel")?.lowercase().orEmpty()
            val href = attr(tag, "href").orEmpty()
            if (rel.isBlank() || href.isBlank() || !rel.contains("icon")) return@forEach
            if (href.startsWith("data:", ignoreCase = true)) return@forEach
            val absolute = runCatching { base.resolve(href).toString() }.getOrNull()
                ?: return@forEach
            if (rel.contains("apple-touch")) apple.add(absolute) else other.add(absolute)
        }
        return (apple + other).distinct().take(6)
    }

    private fun attr(tag: String, name: String): String? =
        Regex("""(?i)\b$name\s*=\s*["']([^"']+)["']""")
            .find(tag)
            ?.groupValues
            ?.getOrNull(1)
            ?.trim()

    private fun downloadText(source: String): String? {
        val conn = URL(source).openConnection() as HttpURLConnection
        return try {
            conn.connectTimeout = 3500
            conn.readTimeout = 5000
            conn.instanceFollowRedirects = true
            conn.setRequestProperty(
                "User-Agent",
                "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 " +
                    "(KHTML, like Gecko) Chrome/124.0 Mobile Safari/537.36 TinyShell/0.6"
            )
            conn.setRequestProperty("Accept", "text/html,application/xhtml+xml")
            if (conn.responseCode !in 200..299) return null
            conn.inputStream.use { input ->
                val out = java.io.ByteArrayOutputStream()
                val buffer = ByteArray(8192)
                var total = 0
                while (true) {
                    val read = input.read(buffer)
                    if (read <= 0) break
                    total += read
                    if (total > 512 * 1024) break
                    out.write(buffer, 0, read)
                }
                out.toByteArray().toString(Charsets.UTF_8)
            }
        } finally {
            conn.disconnect()
        }
    }

    private fun readBitmap(context: Context, source: String): Bitmap? {
        return runCatching {
            when {
                source.startsWith("data:image/") -> decodeDataUrl(source)
                source.startsWith("http://") || source.startsWith("https://") -> {
                    val disk = diskFile(context, source)
                    disk.takeIf { it.isFile }?.let { file ->
                        decodeBytes(file.readBytes())?.let { return@runCatching it }
                    }
                    val bytes = download(source) ?: return@runCatching null
                    val bitmap = decodeBytes(bytes) ?: return@runCatching null
                    runCatching {
                        disk.parentFile?.mkdirs()
                        disk.writeBytes(bytes)
                    }
                    bitmap
                }
                source.startsWith("file:///android_asset/") -> {
                    val path = source.removePrefix("file:///android_asset/").trimStart('/')
                    context.assets.open(path).use { decodeBytes(it.readBytes()) }
                }
                else -> {
                    val path = "webapp/${source.trimStart('/')}"
                    context.assets.open(path).use { decodeBytes(it.readBytes()) }
                }
            }
        }.getOrNull()
    }

    private fun decodeDataUrl(source: String): Bitmap? {
        val comma = source.indexOf(',')
        if (comma < 0) return null
        val meta = source.substring(0, comma)
        if (!meta.contains(";base64", ignoreCase = true)) return null
        val bytes = runCatching { Base64.decode(source.substring(comma + 1), Base64.DEFAULT) }.getOrNull()
        return bytes?.let { decodeBytes(it) }
    }

    private fun download(source: String): ByteArray? {
        val conn = URL(source).openConnection() as HttpURLConnection
        return try {
            conn.connectTimeout = 3500
            conn.readTimeout = 5000
            conn.instanceFollowRedirects = true
            conn.setRequestProperty(
                "User-Agent",
                "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 " +
                    "(KHTML, like Gecko) Chrome/124.0 Mobile Safari/537.36 TinyShell/0.6"
            )
            conn.setRequestProperty("Accept", "image/*,*/*;q=0.8")
            if (conn.responseCode !in 200..299) return null
            conn.inputStream.use { input ->
                val out = java.io.ByteArrayOutputStream()
                val buffer = ByteArray(8192)
                var total = 0
                while (true) {
                    val read = input.read(buffer)
                    if (read <= 0) break
                    total += read
                    if (total > 1024 * 1024) break
                    out.write(buffer, 0, read)
                }
                out.toByteArray()
            }
        } finally {
            conn.disconnect()
        }
    }

    private fun decodeBytes(bytes: ByteArray): Bitmap? {
        val bounds = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeByteArray(bytes, 0, bytes.size, bounds)
        if (bounds.outWidth <= 0 || bounds.outHeight <= 0) return null

        var sample = 1
        while (bounds.outWidth / sample > 144 || bounds.outHeight / sample > 144) {
            sample *= 2
        }
        val options = BitmapFactory.Options().apply {
            inSampleSize = sample
            inPreferredConfig = Bitmap.Config.ARGB_8888
        }
        return BitmapFactory.decodeByteArray(bytes, 0, bytes.size, options)
    }

    private fun diskFile(context: Context, key: String): File {
        val digest = MessageDigest.getInstance("SHA-256")
            .digest(key.toByteArray(Charsets.UTF_8))
            .joinToString("") { "%02x".format(it.toInt() and 0xff) }
        return File(File(context.filesDir, "icon-cache"), digest)
    }
}


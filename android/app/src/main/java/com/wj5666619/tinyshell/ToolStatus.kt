package com.wj5666619.tinyshell

import android.os.Handler
import android.os.Looper
import java.net.HttpURLConnection
import java.net.URL
import java.util.concurrent.Executors

/** 在线工具的一次连通性探测结果。 */
data class ToolStatus(
    val state: String,
    val code: Int = 0,
    val ms: Long = 0,
    val error: String = ""
) {
    val isOk: Boolean get() = state == "ok"
}

/**
 * Android 版的 checkTools：HEAD 优先，403/405/501 回退 GET，10 秒超时。
 * 结果通过主线程回调，避免 Adapter 在后台线程刷新。
 */
object ToolStatusChecker {
    private const val TIMEOUT_MS = 10_000
    private val main = Handler(Looper.getMainLooper())

    fun check(tools: List<Tool>, onResult: (String, ToolStatus) -> Unit) {
        val online = tools.filter { it.isOnline }
        if (online.isEmpty()) return
        val pool = Executors.newFixedThreadPool(4)
        for (tool in online) {
            pool.execute {
                val status = probe(tool.url)
                main.post { onResult(tool.id, status) }
            }
        }
        pool.shutdown()
    }

    private fun probe(raw: String): ToolStatus {
        val started = System.currentTimeMillis()
        var conn: HttpURLConnection? = null
        try {
            var url = URL(raw)
            var redirects = 0
            while (redirects++ < 5) {
                conn = (url.openConnection() as HttpURLConnection).apply {
                    requestMethod = "HEAD"
                    instanceFollowRedirects = false
                    connectTimeout = TIMEOUT_MS
                    readTimeout = TIMEOUT_MS
                    setRequestProperty("User-Agent", "TinyShellAndroid/0.9.0")
                }
                val code = conn.responseCode
                if (code in 300..399) {
                    val location = conn.getHeaderField("Location").orEmpty()
                    if (location.isBlank()) break
                    url = URL(url, location)
                    conn.disconnect()
                    continue
                }
                if (code == 403 || code == 405 || code == 501) {
                    conn.disconnect()
                    conn = (url.openConnection() as HttpURLConnection).apply {
                        requestMethod = "GET"
                        instanceFollowRedirects = true
                        connectTimeout = TIMEOUT_MS
                        readTimeout = TIMEOUT_MS
                        setRequestProperty("User-Agent", "TinyShellAndroid/0.9.0")
                    }
                }
                val finalCode = conn.responseCode
                val state = when {
                    finalCode == 401 || finalCode == 403 -> "auth"
                    finalCode in 200..399 -> "ok"
                    else -> "down"
                }
                return ToolStatus(state, finalCode, System.currentTimeMillis() - started)
            }
            return ToolStatus("down", 0, System.currentTimeMillis() - started, "重定向过多")
        } catch (e: Exception) {
            return ToolStatus("down", 0, System.currentTimeMillis() - started, e.message.orEmpty())
        } finally {
            runCatching { conn?.disconnect() }
        }
    }
}

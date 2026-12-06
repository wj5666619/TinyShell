package com.wj5666619.tinyshell

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.Process
import android.view.View
import android.webkit.CookieManager
import android.webkit.DownloadListener
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.ProgressBar
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity

/**
 * One tool = one process + one WebView data directory. Android's cookie store
 * is process-global, so this is the only reliable way to keep per-tool logins
 * apart without shipping a custom Chromium. The home activity stays in the
 * main process and never creates a WebView.
 */
class ToolActivity : AppCompatActivity() {
    companion object {
        /**
         * Static inside the `:tool` process. It survives an activity recreation
         * (rotation is handled by configChanges, but low-memory recreation
         * still happens) and prevents calling setDataDirectorySuffix twice.
         */
        private var initializedPartition: String? = null
    }

    private lateinit var webView: WebView
    private lateinit var progress: ProgressBar
    private lateinit var errorPanel: View
    private lateinit var errorMessage: TextView
    private lateinit var toolTitle: TextView
    private lateinit var target: String
    private lateinit var toolName: String

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val partition = intent.getStringExtra("tool_partition").orEmpty().ifBlank {
            intent.getStringExtra("tool_id").orEmpty().ifBlank { "default" }
        }
        val current = initializedPartition
        if (current != null && current != partition) {
            // The home process should have stopped this process before
            // launching another card. Do not share a cookie jar silently.
            Toast.makeText(this, "工具进程正在切换，请返回首页后重试", Toast.LENGTH_LONG).show()
            finish()
            return
        }
        if (current == null) {
            try {
                // Must run before the first WebView in this process.
                WebView.setDataDirectorySuffix("ts_" + Integer.toHexString(partition.hashCode()))
                initializedPartition = partition
            } catch (e: IllegalStateException) {
                Toast.makeText(this, "工具进程正在切换，请返回首页后重试", Toast.LENGTH_LONG).show()
                finish()
                return
            }
        }
        setContentView(R.layout.activity_tool)

        target = intent.getStringExtra("tool_target").orEmpty()
        toolName = intent.getStringExtra("tool_name").orEmpty().ifBlank { "工具" }
        if (target.isBlank()) {
            Toast.makeText(this, "这张卡还没有地址", Toast.LENGTH_SHORT).show()
            finish()
            return
        }

        webView = findViewById(R.id.webView)
        progress = findViewById(R.id.progress)
        errorPanel = findViewById(R.id.errorPanel)
        errorMessage = findViewById(R.id.errorMessage)
        toolTitle = findViewById(R.id.toolTitle)
        toolTitle.text = toolName

        findViewById<View>(R.id.btnBack).setOnClickListener { onBackPressed() }
        findViewById<View>(R.id.btnReload).setOnClickListener { load() }
        findViewById<View>(R.id.btnExternal).setOnClickListener { openExternal(webView.url ?: target) }
        findViewById<View>(R.id.btnRetry).setOnClickListener {
            errorPanel.visibility = View.GONE
            load()
        }

        configureWebView()
        load()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        val partition = intent.getStringExtra("tool_partition").orEmpty().ifBlank {
            intent.getStringExtra("tool_id").orEmpty().ifBlank { "default" }
        }
        if (initializedPartition != null && initializedPartition != partition) {
            // A different tool arrived in a process that already owns another
            // WebView profile. Close this process so the next tap starts clean.
            finish()
            return
        }
        val nextTarget = intent.getStringExtra("tool_target").orEmpty()
        if (nextTarget.isBlank() || nextTarget == target) return
        target = nextTarget
        toolName = intent.getStringExtra("tool_name").orEmpty().ifBlank { toolName }
        toolTitle.text = toolName
        load()
    }

    private fun configureWebView() {
        val settings = webView.settings
        settings.javaScriptEnabled = true
        settings.domStorageEnabled = true
        settings.databaseEnabled = true
        settings.allowFileAccess = true
        settings.allowContentAccess = false
        settings.mixedContentMode = WebSettings.MIXED_CONTENT_NEVER_ALLOW
        settings.mediaPlaybackRequiresUserGesture = true
        settings.setSupportMultipleWindows(false)
        settings.javaScriptCanOpenWindowsAutomatically = false
        settings.builtInZoomControls = true
        settings.displayZoomControls = false
        settings.userAgentString = settings.userAgentString + " TinyShellAndroid/0.6"

        CookieManager.getInstance().setAcceptCookie(true)
        CookieManager.getInstance().setAcceptThirdPartyCookies(webView, true)

        webView.webViewClient = object : WebViewClient() {
            override fun shouldOverrideUrlLoading(view: WebView?, request: WebResourceRequest?): Boolean {
                val url = request?.url?.toString().orEmpty()
                if (url.startsWith("http://") || url.startsWith("https://") ||
                    url.startsWith("file:///android_asset/")
                ) {
                    return false
                }
                if (url.isNotBlank()) openExternal(url)
                return true
            }

            override fun onPageStarted(view: WebView?, url: String?, favicon: android.graphics.Bitmap?) {
                progress.visibility = View.VISIBLE
                errorPanel.visibility = View.GONE
            }

            override fun onPageFinished(view: WebView?, url: String?) {
                progress.visibility = View.GONE
            }

            override fun onReceivedError(
                view: WebView?,
                request: WebResourceRequest?,
                error: WebResourceError?
            ) {
                if (request?.isForMainFrame != true) return
                progress.visibility = View.GONE
                errorMessage.text = error?.description?.toString().orEmpty().ifBlank { "网络或页面不可用" }
                errorPanel.visibility = View.VISIBLE
            }
        }

        webView.webChromeClient = object : WebChromeClient() {
            override fun onProgressChanged(view: WebView?, newProgress: Int) {
                progress.progress = newProgress
                if (newProgress >= 100) progress.visibility = View.GONE else progress.visibility = View.VISIBLE
            }
        }

        webView.setDownloadListener(DownloadListener { url, _, _, _, _ ->
            if (url.startsWith("http://") || url.startsWith("https://")) {
                openExternal(url)
                Toast.makeText(this, "已交给浏览器下载", Toast.LENGTH_SHORT).show()
            } else {
                Toast.makeText(this, "这个下载链接不能直接打开", Toast.LENGTH_SHORT).show()
            }
        })
    }

    private fun load() {
        if (target.isBlank()) return
        errorPanel.visibility = View.GONE
        webView.loadUrl(target).also { progress.visibility = View.VISIBLE }
    }

    private fun openExternal(url: String) {
        if (!url.startsWith("http://") && !url.startsWith("https://")) {
            Toast.makeText(this, "只有网页地址可以用浏览器打开", Toast.LENGTH_SHORT).show()
            return
        }
        runCatching {
            startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(url)))
        }.onFailure {
            Toast.makeText(this, "没有可用的浏览器", Toast.LENGTH_SHORT).show()
        }
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        if (this::webView.isInitialized && webView.canGoBack()) {
            webView.goBack()
        } else {
            super.onBackPressed()
        }
    }

    override fun onPause() {
        if (this::webView.isInitialized) webView.onPause()
        super.onPause()
    }

    override fun onResume() {
        super.onResume()
        if (this::webView.isInitialized) webView.onResume()
    }

    override fun onDestroy() {
        if (this::webView.isInitialized) {
            webView.destroy()
        }
        super.onDestroy()
        if (isFinishing) {
            // Release the process so the next tool gets a fresh WebView data
            // directory and its own cookie jar.
            initializedPartition = null
            Process.killProcess(Process.myPid())
        }
    }
}

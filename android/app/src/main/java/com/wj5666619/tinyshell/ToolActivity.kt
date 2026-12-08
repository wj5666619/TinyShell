package com.wj5666619.tinyshell

import android.content.Intent
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Bundle
import android.view.Gravity
import android.view.View
import android.webkit.CookieManager
import android.webkit.DownloadListener
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebSettings
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AppCompatActivity

/**
 * One tool page = one process slot = one WebView data directory. Android's
 * cookie store is process-global, so slots are the only reliable way to keep
 * per-tool logins apart without shipping a custom Chromium. Slot 0 is this
 * class; slots 1 and 2 are ToolActivity1/ToolActivity2, pinned in the manifest.
 */
open class ToolActivity : AppCompatActivity() {
    companion object {
        private var initializedPartition: String? = null

        fun activityClass(slot: Int): Class<out ToolActivity> = when (slot) {
            1 -> ToolActivity1::class.java
            2 -> ToolActivity2::class.java
            else -> ToolActivity::class.java
        }
    }

    open val slot: Int get() = 0

    private lateinit var webView: WebView
    private lateinit var progress: ProgressBar
    private lateinit var errorPanel: View
    private lateinit var errorMessage: TextView
    private lateinit var toolTitle: TextView
    private lateinit var tabStrip: LinearLayout
    private lateinit var btnReader: TextView
    private lateinit var target: String
    private lateinit var toolName: String
    private var toolId: String = ""
    private var readerOn = false

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val partition = intent.getStringExtra("tool_partition").orEmpty().ifBlank {
            intent.getStringExtra("tool_id").orEmpty().ifBlank { "default" }
        }
        val current = initializedPartition
        if (current != null && current != partition) {
            // The home process should have stopped this slot before launching
            // another card. Do not share a cookie jar silently.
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
        toolId = intent.getStringExtra("tool_id").orEmpty()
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
        tabStrip = findViewById(R.id.toolTabs)
        btnReader = findViewById(R.id.btnReader)
        toolTitle.text = toolName
        updateReaderButton()

        findViewById<View>(R.id.btnBack).setOnClickListener { goHome() }
        findViewById<View>(R.id.btnReload).setOnClickListener { load() }
        btnReader.setOnClickListener { toggleReader() }
        findViewById<View>(R.id.btnExternal).setOnClickListener { openExternal(webView.url ?: target) }
        findViewById<View>(R.id.btnRetry).setOnClickListener {
            errorPanel.visibility = View.GONE
            load()
        }

        rememberThisTab()
        renderTabs()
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
        val nextId = intent.getStringExtra("tool_id").orEmpty()
        val nextTarget = intent.getStringExtra("tool_target").orEmpty()
        if (nextTarget.isBlank() || nextTarget == target) return
        toolId = nextId
        target = nextTarget
        toolName = intent.getStringExtra("tool_name").orEmpty().ifBlank { toolName }
        toolTitle.text = toolName
        readerOn = false
        updateReaderButton()
        rememberThisTab()
        renderTabs()
        load()
    }

    override fun onResume() {
        super.onResume()
        if (this::webView.isInitialized) {
            webView.onResume()
            renderTabs()
        }
    }

    private fun rememberThisTab() {
        if (toolId.isBlank()) return
        val partition = intent.getStringExtra("tool_partition").orEmpty().ifBlank {
            toolId.ifBlank { "default" }
        }
        TabStore.upsert(
            this,
            OpenTab(
                id = toolId,
                name = toolName,
                target = target,
                partition = partition,
                slot = slot,
                lastActive = TabStore.nextActive()
            )
        )
    }

    private fun renderTabs() {
        if (!this::tabStrip.isInitialized) return
        tabStrip.removeAllViews()
        val tabs = TabStore.load(this)
        for (tab in tabs) {
            val chip = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(dp(12), 0, dp(6), 0)
                background = GradientDrawable().apply {
                    cornerRadius = dp(16).toFloat()
                    setColor(if (tab.slot == slot) Color.parseColor("#2DD4BF") else Color.parseColor("#16202A"))
                }
            }
            val label = TextView(this).apply {
                text = if (tab.target.isBlank()) tab.name else tab.name
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
                maxWidth = dp(150)
                textSize = 12f
                setTextColor(if (tab.slot == slot) Color.parseColor("#04211E") else Color.parseColor("#C9D4DF"))
                setPadding(dp(4), dp(8), dp(6), dp(8))
                setOnClickListener {
                    if (tab.slot != slot) openSlot(tab)
                }
            }
            val close = TextView(this).apply {
                text = "×"
                textSize = 15f
                gravity = Gravity.CENTER
                setTextColor(if (tab.slot == slot) Color.parseColor("#04211E") else Color.parseColor("#8B98A5"))
                setPadding(dp(4), dp(4), dp(4), dp(4))
                setOnClickListener { closeTab(tab) }
            }
            chip.addView(label)
            chip.addView(close, LinearLayout.LayoutParams(dp(26), dp(30)))
            val params = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.WRAP_CONTENT,
                dp(32)
            ).apply { marginEnd = dp(6) }
            tabStrip.addView(chip, params)
        }
    }

    private fun openSlot(tab: OpenTab) {
        startActivity(
            Intent(this, activityClass(tab.slot))
                .putExtra("tool_id", tab.id)
                .putExtra("tool_name", tab.name)
                .putExtra("tool_target", tab.target)
                .putExtra("tool_partition", tab.partition)
                .putExtra("tool_slot", tab.slot)
        )
        TabStore.touch(this, tab.id, TabStore.nextActive())
    }

    private fun closeTab(tab: OpenTab) {
        TabStore.remove(this, tab.id)
        if (tab.slot == slot) {
            finish()
        } else {
            ToolProcess.stopSlot(this, tab.slot)
            renderTabs()
        }
    }

    private fun goHome() {
        startActivity(
            Intent(this, MainActivity::class.java)
                .addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP)
        )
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
        settings.userAgentString = settings.userAgentString + " TinyShellAndroid/0.9.0"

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
                readerOn = false
                updateReaderButton()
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

    private fun updateReaderButton() {
        if (!this::btnReader.isInitialized) return
        val online = target.startsWith("http://") || target.startsWith("https://")
        btnReader.visibility = if (online) View.VISIBLE else View.GONE
        btnReader.setTextColor(getColor(if (readerOn) R.color.ts_accent else R.color.ts_muted))
        btnReader.contentDescription = if (readerOn) "退出阅读模式" else "阅读模式"
    }

    private fun toggleReader() {
        if (!target.startsWith("http://") && !target.startsWith("https://")) {
            Toast.makeText(this, "本地页面不支持阅读模式", Toast.LENGTH_SHORT).show()
            return
        }
        if (readerOn) {
            readerOn = false
            updateReaderButton()
            webView.reload()
            return
        }
        try {
            val readability = assets.open("readability.js").bufferedReader().use { it.readText() }
            val reader = assets.open("reader.js").bufferedReader().use { it.readText() }
            webView.evaluateJavascript(readability + "\n;\n" + reader) {
                webView.evaluateJavascript("window.__tinyReaderOn === true") { value ->
                    readerOn = value == "true"
                    updateReaderButton()
                    if (!readerOn) Toast.makeText(this, "这个页面没有找到可读正文", Toast.LENGTH_SHORT).show()
                }
            }
        } catch (e: Exception) {
            Toast.makeText(this, "阅读模式没有加载起来", Toast.LENGTH_SHORT).show()
        }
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
            goHome()
        }
    }

    override fun onPause() {
        if (this::webView.isInitialized) webView.onPause()
        super.onPause()
    }

    override fun onDestroy() {
        if (this::webView.isInitialized) {
            webView.destroy()
        }
        super.onDestroy()
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
}

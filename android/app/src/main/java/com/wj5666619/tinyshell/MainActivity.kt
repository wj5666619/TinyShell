package com.wj5666619.tinyshell

import android.content.Intent
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.text.Editable
import android.text.TextWatcher
import android.view.Gravity
import android.view.View
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.HorizontalScrollView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import com.journeyapps.barcodescanner.ScanContract
import com.journeyapps.barcodescanner.ScanOptions
import org.json.JSONObject
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.concurrent.Executors

class MainActivity : AppCompatActivity() {
    private lateinit var repo: ToolRepository
    private lateinit var syncManager: SyncManager
    private lateinit var toolList: RecyclerView
    private lateinit var emptyView: TextView
    private lateinit var syncStatus: TextView
    private lateinit var openTabsScroll: HorizontalScrollView
    private lateinit var openTabs: LinearLayout
    private lateinit var btnAdd: View
    private lateinit var btnSync: View
    private lateinit var btnScan: View
    private lateinit var btnUpdate: TextView
    private lateinit var adapter: ToolAdapter
    private val executor = Executors.newSingleThreadExecutor()
    private val tools = mutableListOf<Tool>()
    private var syncRunning = false
    private var updateBusy = false
    private var statusBusy = false
    private var lastStatusAt = 0L
    private val statuses = mutableMapOf<String, ToolStatus>()
    private val statusHandler = Handler(Looper.getMainLooper())
    private val updateManager by lazy { UpdateManager(this) }
    private val updatePrefs by lazy { getSharedPreferences("update", MODE_PRIVATE) }
    private val scanLauncher = registerForActivityResult(ScanContract()) { result ->
        val contents = result.contents
        if (!contents.isNullOrBlank()) importToolFromQr(contents)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        repo = ToolRepository(this)
        syncManager = SyncManager(this, repo)

        toolList = findViewById(R.id.toolList)
        emptyView = findViewById(R.id.emptyView)
        syncStatus = findViewById(R.id.syncStatus)
        openTabsScroll = findViewById(R.id.openTabsScroll)
        openTabs = findViewById(R.id.openTabs)
        btnAdd = findViewById(R.id.btnAdd)
        btnSync = findViewById(R.id.btnSync)
        btnScan = findViewById(R.id.btnScan)
        btnUpdate = findViewById(R.id.btnUpdate)
        adapter = ToolAdapter(::openTool, ::showToolActions)
        toolList.layoutManager = LinearLayoutManager(this)
        toolList.adapter = adapter

        btnAdd.setOnClickListener { showEditor(null) }
        btnScan.setOnClickListener { startScanner() }
        btnSync.setOnClickListener {
            SyncDialog(this, syncManager) { startSync ->
                if (startSync) startSync() else render()
            }.show()
        }
        btnUpdate.setOnClickListener { checkForUpdates(manual = true) }
        findViewById<View>(R.id.btnSearch).setOnClickListener { showCommandPalette() }
        findViewById<View>(R.id.btnStatus).setOnClickListener { refreshStatuses(force = true) }
        reload()
        refreshStatuses()
        statusHandler.postDelayed(statusTicker, 5 * 60 * 1000L)
        handleIncomingIntent(intent)
        if (savedInstanceState == null) checkForUpdates(manual = false)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleIncomingIntent(intent)
    }

    private fun handleIncomingIntent(intent: Intent?) {
        if (intent == null) return
        val raw = when (intent.action) {
            Intent.ACTION_SEND -> intent.getStringExtra(Intent.EXTRA_TEXT).orEmpty().trim()
            Intent.ACTION_VIEW -> intent.dataString.orEmpty().trim()
            else -> ""
        }
        if (raw.isBlank()) return

        val json = runCatching { JSONObject(raw) }.getOrNull()
        if (json?.optString("type") == "tinyshell.tool") {
            importToolFromQr(raw)
            return
        }

        var url = json?.optString("url").orEmpty().trim()
        var name = json?.optString("name").orEmpty().trim()
        if (url.isBlank() && raw.startsWith("tinyshell://")) {
            val parsed = android.net.Uri.parse(raw)
            url = parsed.getQueryParameter("url").orEmpty().trim()
            if (name.isBlank()) name = parsed.getQueryParameter("name").orEmpty().trim()
        }
        if (url.isBlank()) {
            url = Regex("https?://\\S+").find(raw)?.value.orEmpty()
        }
        if (url.isBlank()) return
        promptShareLink(url, name)
    }

    private fun promptShareLink(rawUrl: String, rawName: String) {
        if (!rawUrl.startsWith("http://") && !rawUrl.startsWith("https://")) {
            Toast.makeText(this, "分享内容里没有网页地址", Toast.LENGTH_SHORT).show()
            return
        }
        val host = runCatching { java.net.URI(rawUrl).host }.getOrNull().orEmpty()
        val name = rawName.trim().ifBlank { host.ifBlank { "手机分享" } }
        val existing = tools.firstOrNull { it.url.equals(rawUrl, ignoreCase = true) && !it.deleted }
        if (existing != null) {
            AlertDialog.Builder(this)
                .setTitle("已经在卡片里")
                .setMessage("$name\n$rawUrl")
                .setPositiveButton("打开") { _, _ -> openTool(existing) }
                .setNegativeButton("取消", null)
                .show()
            return
        }
        AlertDialog.Builder(this)
            .setTitle("从手机分享添加")
            .setMessage("$name\n$rawUrl")
            .setNegativeButton("取消", null)
            .setPositiveButton("添加") { _, _ ->
                repo.add(tools, Tool(
                    id = "",
                    name = name,
                    description = "从手机分享添加",
                    icon = "",
                    url = rawUrl,
                    color = "#2DD4BF"
                ))
                render()
                toolList.scrollToPosition(0)
                Toast.makeText(this, "已添加「$name」", Toast.LENGTH_SHORT).show()
            }
            .show()
    }

    override fun onResume() {
        super.onResume()
        if (::repo.isInitialized) {
            if (!syncRunning) {
                reload()
                refreshStatuses()
            } else renderOpenTabs()
        }
    }

    override fun onDestroy() {
        statusHandler.removeCallbacksAndMessages(null)
        super.onDestroy()
        if (isFinishing) {
            executor.shutdownNow()
            ToolProcess.stopAll(this)
        }
    }

    private fun reload() {
        tools.clear()
        tools.addAll(repo.load())
        render()
    }

    private fun render() {
        val active = repo.active(tools)
        adapter.submit(active, statuses)
        emptyView.visibility = if (active.isEmpty()) View.VISIBLE else View.GONE
        syncStatus.text = statusText()
        renderOpenTabs()
    }

    private val statusTicker = object : Runnable {
        override fun run() {
            refreshStatuses(force = true)
            statusHandler.postDelayed(this, 5 * 60 * 1000L)
        }
    }

    private fun refreshStatuses(force: Boolean = false) {
        if (statusBusy) return
        if (!force && lastStatusAt > 0 && System.currentTimeMillis() - lastStatusAt < 5 * 60 * 1000L) return
        val online = repo.active(tools).filter { it.isOnline }
        if (online.isEmpty()) return
        statusBusy = true
        var remaining = online.size
        for (tool in online) statuses.remove(tool.id)
        render()
        ToolStatusChecker.check(online) { id, status ->
            if (isFinishing) return@check
            statuses[id] = status
            remaining -= 1
            if (remaining <= 0) {
                statusBusy = false
                lastStatusAt = System.currentTimeMillis()
            }
            render()
        }
    }

    private fun renderOpenTabs() {
        val tabs = TabStore.load(this)
        openTabs.removeAllViews()
        openTabsScroll.visibility = if (tabs.isEmpty()) View.GONE else View.VISIBLE
        for (tab in tabs) {
            val chip = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(dp(12), 0, dp(6), 0)
                background = GradientDrawable().apply {
                    cornerRadius = dp(16).toFloat()
                    setColor(Color.parseColor("#16202A"))
                }
            }
            val label = TextView(this).apply {
                text = tab.name
                maxLines = 1
                ellipsize = android.text.TextUtils.TruncateAt.END
                maxWidth = dp(150)
                textSize = 12f
                setTextColor(Color.parseColor("#C9D4DF"))
                setPadding(dp(4), dp(8), dp(6), dp(8))
                setOnClickListener { openOpenTab(tab) }
            }
            val close = TextView(this).apply {
                text = "×"
                textSize = 15f
                gravity = Gravity.CENTER
                setTextColor(Color.parseColor("#8B98A5"))
                setPadding(dp(4), dp(4), dp(4), dp(4))
                setOnClickListener { closeOpenTab(tab) }
            }
            chip.addView(label)
            chip.addView(close, LinearLayout.LayoutParams(dp(26), dp(30)))
            openTabs.addView(
                chip,
                LinearLayout.LayoutParams(
                    LinearLayout.LayoutParams.WRAP_CONTENT,
                    dp(32)
                ).apply { marginEnd = dp(6) }
            )
        }
    }

    private fun openOpenTab(tab: OpenTab) {
        startActivity(
            Intent(this, ToolActivity.activityClass(tab.slot))
                .putExtra("tool_id", tab.id)
                .putExtra("tool_name", tab.name)
                .putExtra("tool_target", tab.target)
                .putExtra("tool_partition", tab.partition)
                .putExtra("tool_slot", tab.slot)
        )
        TabStore.touch(this, tab.id, TabStore.nextActive())
    }

    private fun closeOpenTab(tab: OpenTab) {
        TabStore.remove(this, tab.id)
        ToolProcess.stopSlot(this, tab.slot)
        renderOpenTabs()
    }

    private fun statusText(): String {
        val config = syncManager.loadConfig()
        if (config.url.isBlank()) return "本机工具库 · v${BuildConfig.VERSION_NAME}"
        if (config.lastSyncAt.isBlank()) return "已配置 WebDAV · 尚未同步"
        return "已配置 WebDAV · 上次 ${formatTime(config.lastSyncAt)}"
    }

    private fun startScanner() {
        val options = ScanOptions().apply {
            setDesiredBarcodeFormats(ScanOptions.QR_CODE)
            setPrompt("对准电脑上的工具二维码")
            setBeepEnabled(false)
            setOrientationLocked(false)
        }
        scanLauncher.launch(options)
    }

    private fun importToolFromQr(raw: String) {
        val json = runCatching { JSONObject(raw) }.getOrNull()
        if (json == null || json.optString("type") != "tinyshell.tool") {
            Toast.makeText(this, "这不是小壳的工具二维码", Toast.LENGTH_SHORT).show()
            return
        }
        val url = json.optString("url").trim()
        if (!url.startsWith("http://") && !url.startsWith("https://")) {
            Toast.makeText(this, "二维码里没有可用的网页地址", Toast.LENGTH_SHORT).show()
            return
        }
        val host = runCatching { java.net.URI(url).host }.getOrNull().orEmpty()
        val name = json.optString("name").trim().ifBlank { host.ifBlank { "扫码工具" } }
        val description = json.optString("description").trim()
        val icon = json.optString("icon").trim()
        val color = Tool.normalizeColor(json.optString("color").trim())

        val existing = tools.firstOrNull { it.url.equals(url, ignoreCase = true) && !it.deleted }
        if (existing != null) {
            AlertDialog.Builder(this)
                .setTitle("更新已有卡片")
                .setMessage("$name\n$url\n\n手机里已经有这个地址，用二维码里的信息更新它？")
                .setNegativeButton("取消", null)
                .setPositiveButton("更新") { _, _ ->
                    repo.update(tools, existing.copy(
                        name = name,
                        description = description,
                        icon = icon,
                        color = color
                    ))
                    render()
                    Toast.makeText(this, "已更新「$name」", Toast.LENGTH_SHORT).show()
                }
                .show()
            return
        }

        AlertDialog.Builder(this)
            .setTitle("添加到手机")
            .setMessage("$name\n$url")
            .setNegativeButton("取消", null)
            .setPositiveButton("添加") { _, _ ->
                val tool = Tool(
                    id = "",
                    name = name,
                    description = description,
                    icon = icon,
                    url = url,
                    color = color
                )
                repo.add(tools, tool)
                render()
                toolList.scrollToPosition(0)
                Toast.makeText(this, "已添加「$name」", Toast.LENGTH_SHORT).show()
            }
            .show()
    }

    private fun showEditor(tool: Tool?) {
        ToolEditorDialog(this, tool) { updated ->
            if (tool == null) repo.add(tools, updated) else repo.update(tools, updated)
            render()
        }.show()
    }

    private fun showToolActions(tool: Tool) {
        AlertDialog.Builder(this)
            .setTitle(tool.name)
            .setItems(arrayOf("编辑", "删除")) { _, which ->
                when (which) {
                    0 -> showEditor(tool)
                    1 -> confirmDelete(tool)
                }
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun confirmDelete(tool: Tool) {
        AlertDialog.Builder(this)
            .setTitle("删除「${tool.name}」？")
            .setMessage("会写入删除墓碑，其他设备下次同步时也会删除这张卡。")
            .setNegativeButton("取消", null)
            .setPositiveButton("删除") { _, _ ->
                repo.delete(tools, tool.id)
                render()
            }
            .show()
    }

    private data class PaletteRow(
        val title: String,
        val subtitle: String,
        val action: () -> Unit
    )

    private fun showCommandPalette() {
        val active = repo.active(tools)
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(14), dp(4), dp(14), dp(4))
        }
        val input = EditText(this).apply {
            hint = "搜索工具或执行命令"
            setSingleLine(true)
            textSize = 15f
            setTextColor(getColor(R.color.ts_text))
            setHintTextColor(getColor(R.color.ts_muted))
        }
        root.addView(input, LinearLayout.LayoutParams.MATCH_PARENT, dp(52))

        val list = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        val scroll = ScrollView(this).apply {
            isFillViewport = true
            addView(list)
        }
        root.addView(scroll, LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, dp(420)))

        val dialog = AlertDialog.Builder(this)
            .setTitle("命令面板")
            .setView(root)
            .setNegativeButton("关闭", null)
            .create()

        val actions = listOf(
            PaletteRow("扫码添加", "扫描电脑上生成的工具二维码") {
                dialog.dismiss()
                startScanner()
            },
            PaletteRow("添加工具", "新建一张在线或本地工具卡片") {
                dialog.dismiss()
                showEditor(null)
            },
            PaletteRow("检查更新", "检查并安装小壳新版本") {
                dialog.dismiss()
                checkForUpdates(manual = true)
            },
            PaletteRow("配置同步", "用 WebDAV 同步工具卡片") {
                dialog.dismiss()
                btnSync.performClick()
            },
            PaletteRow("刷新工具状态", "重新检查全部在线工具") {
                dialog.dismiss()
                refreshStatuses(force = true)
            }
        )

        fun rowView(row: PaletteRow): View {
            val box = LinearLayout(this).apply {
                orientation = LinearLayout.VERTICAL
                setPadding(dp(10), dp(10), dp(10), dp(10))
                setBackgroundColor(Color.TRANSPARENT)
                isClickable = true
            }
            box.addView(TextView(this).apply {
                text = row.title
                setTextColor(getColor(R.color.ts_text))
                textSize = 14f
                setTypeface(typeface, android.graphics.Typeface.BOLD)
            })
            box.addView(TextView(this).apply {
                text = row.subtitle
                setTextColor(getColor(R.color.ts_muted))
                textSize = 11f
                setPadding(0, dp(2), 0, 0)
            })
            box.setOnClickListener { row.action() }
            return box
        }

        fun rebuild(query: String) {
            val q = query.trim().lowercase()
            list.removeAllViews()
            val matchedActions = actions.filter {
                q.isBlank() || it.title.lowercase().contains(q) || it.subtitle.lowercase().contains(q)
            }
            val matchedTools = active.filter {
                q.isBlank() || it.name.lowercase().contains(q) ||
                    it.description.lowercase().contains(q) || it.url.lowercase().contains(q)
            }
            for (row in matchedActions) list.addView(rowView(row))
            if (matchedActions.isNotEmpty() && matchedTools.isNotEmpty()) {
                list.addView(TextView(this).apply {
                    text = "工具"
                    setTextColor(getColor(R.color.ts_muted))
                    textSize = 10f
                    setPadding(dp(10), dp(10), dp(10), dp(4))
                })
            }
            for (tool in matchedTools) {
                list.addView(rowView(PaletteRow(tool.name, if (tool.isOnline) tool.url else tool.subtitle) {
                    dialog.dismiss()
                    openTool(tool)
                }))
            }
            if (matchedActions.isEmpty() && matchedTools.isEmpty()) {
                list.addView(TextView(this).apply {
                    text = "没有匹配项"
                    gravity = Gravity.CENTER
                    setTextColor(getColor(R.color.ts_muted))
                    textSize = 12f
                    setPadding(0, dp(28), 0, dp(28))
                })
            }
        }

        input.addTextChangedListener(object : TextWatcher {
            override fun beforeTextChanged(s: CharSequence?, start: Int, count: Int, after: Int) = Unit
            override fun onTextChanged(s: CharSequence?, start: Int, before: Int, count: Int) {
                rebuild(s?.toString().orEmpty())
            }
            override fun afterTextChanged(s: Editable?) = Unit
        })
        dialog.setOnShowListener {
            dialog.window?.setBackgroundDrawable(GradientDrawable().apply {
                setColor(Color.parseColor("#0C0F13"))
                cornerRadius = dp(18).toFloat()
            })
            rebuild("")
            input.requestFocus()
            dialog.window?.setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_STATE_ALWAYS_VISIBLE)
        }
        dialog.show()
    }

    private fun openTool(tool: Tool) {
        if (tool.target.isBlank()) {
            Toast.makeText(this, "这张卡还没有地址", Toast.LENGTH_SHORT).show()
            return
        }
        val partition = tool.partition.ifBlank { tool.id }
        val tabs = TabStore.load(this)
        val existing = tabs.firstOrNull { it.id == tool.id }
        if (existing != null) {
            if (existing.target == tool.target && existing.partition == partition) {
                openOpenTab(existing)
                return
            }
            // The URL changed. Reuse the slot only after its old WebView
            // process has exited, so the new target gets a clean data dir.
            TabStore.remove(this, tool.id)
            ToolProcess.stopSlot(this, existing.slot)
            tabs.removeAll { it.id == tool.id }
        }

        val used = tabs.map { it.slot }.toSet()
        val free = (0 until TabStore.MAX_TABS).firstOrNull { it !in used }
        val slot: Int
        if (free != null) {
            slot = free
            // A process can outlive the tab store (for example after a crash).
            // Kill it before giving this slot to a new tool.
            if (ToolProcess.isRunning(this, slot)) ToolProcess.stopSlot(this, slot)
        } else {
            val evicted = tabs.minByOrNull { it.lastActive } ?: return
            TabStore.remove(this, evicted.id)
            ToolProcess.stopSlot(this, evicted.slot)
            slot = evicted.slot
            Toast.makeText(this, "最多同时打开 ${TabStore.MAX_TABS} 个工具，已替换最久未用的一个", Toast.LENGTH_SHORT).show()
        }

        val tab = OpenTab(
            id = tool.id,
            name = tool.name,
            target = tool.target,
            partition = partition,
            slot = slot,
            lastActive = TabStore.nextActive()
        )
        TabStore.upsert(this, tab)
        openOpenTab(tab)
    }

    private fun startSync() {
        if (syncRunning) return
        syncRunning = true
        btnAdd.isEnabled = false
        btnSync.isEnabled = false
        Toast.makeText(this, "正在同步…", Toast.LENGTH_SHORT).show()
        executor.execute {
            val result = runCatching { syncManager.sync() }
            runOnUiThread {
                syncRunning = false
                btnAdd.isEnabled = true
                btnSync.isEnabled = true
                reload()
                result.onSuccess { outcome ->
                    AlertDialog.Builder(this)
                        .setTitle("同步完成")
                        .setMessage(outcome.message)
                        .setPositiveButton("知道了", null)
                        .show()
                }.onFailure { error ->
                    AlertDialog.Builder(this)
                        .setTitle("同步失败")
                        .setMessage(error.message ?: "未知错误")
                        .setPositiveButton("知道了", null)
                        .show()
                }
            }
        }
    }

    private fun checkForUpdates(manual: Boolean) {
        if (updateBusy) return
        updateBusy = true
        if (manual) btnUpdate.text = getString(R.string.update_checking)
        executor.execute {
            val result = runCatching { updateManager.check() }
            runOnUiThread {
                updateBusy = false
                if (isFinishing || isDestroyed) return@runOnUiThread
                btnUpdate.text = getString(R.string.update_check)
                result.onSuccess { info ->
                    if (info == null) {
                        if (manual) Toast.makeText(this, "已是最新版本 v${BuildConfig.VERSION_NAME}", Toast.LENGTH_SHORT).show()
                        return@onSuccess
                    }
                    val prompted = updatePrefs.getString("prompted", "")
                    if (manual || prompted != info.version) {
                        updatePrefs.edit().putString("prompted", info.version).apply()
                        showUpdateDialog(info)
                    }
                }.onFailure { error ->
                    if (manual) showError("检查更新失败", error.message ?: "未知错误")
                }
            }
        }
    }

    private fun showUpdateDialog(info: UpdateInfo) {
        val notes = info.notes.ifBlank { "包含稳定性修复与体验改进。" }
        AlertDialog.Builder(this)
            .setTitle("发现新版本 ${info.version}")
            .setMessage(
                "当前版本 v${BuildConfig.VERSION_NAME}\n\n" +
                    "$notes\n\n" +
                    "安装包 ${formatBytes(info.size)}，下载后会校验 SHA-256。"
            )
            .setPositiveButton("下载并安装") { _, _ -> downloadUpdate(info) }
            .setNegativeButton("稍后", null)
            .show()
    }

    private fun downloadUpdate(info: UpdateInfo) {
        if (updateBusy) return
        updateBusy = true
        btnUpdate.text = "下载中…"
        Toast.makeText(this, "正在下载 v${info.version}…", Toast.LENGTH_SHORT).show()
        executor.execute {
            val result = runCatching { updateManager.download(info) }
            runOnUiThread {
                updateBusy = false
                if (isFinishing || isDestroyed) return@runOnUiThread
                btnUpdate.text = getString(R.string.update_check)
                result.onSuccess { file ->
                    AlertDialog.Builder(this)
                        .setTitle("下载完成")
                        .setMessage("v${info.version} 已校验，点击「立即安装」交给系统安装器。")
                        .setPositiveButton("立即安装") { _, _ -> installUpdate(file, info) }
                        .setNegativeButton("稍后", null)
                        .show()
                }.onFailure { error ->
                    showError("下载失败", error.message ?: "未知错误")
                }
            }
        }
    }

    private fun installUpdate(file: java.io.File, info: UpdateInfo) {
        runCatching { updateManager.install(file) }
            .onFailure { error ->
                val needsPermission = error.message?.contains("未知应用") == true
                if (needsPermission) {
                    AlertDialog.Builder(this)
                        .setTitle("需要安装权限")
                        .setMessage(error.message)
                        .setPositiveButton("再次安装") { _, _ -> installUpdate(file, info) }
                        .setNegativeButton("取消", null)
                        .show()
                } else {
                    showError("无法安装", error.message ?: "未知错误")
                }
            }
    }

    private fun showError(title: String, message: String) {
        AlertDialog.Builder(this)
            .setTitle(title)
            .setMessage(message)
            .setPositiveButton("知道了", null)
            .show()
    }

    private fun formatBytes(bytes: Long): String {
        if (bytes < 1024) return "$bytes B"
        val kb = bytes / 1024.0
        if (kb < 1024) return String.format("%.1f KB", kb)
        return String.format("%.1f MB", kb / 1024.0)
    }

    private fun formatTime(value: String): String {
        return runCatching {
            DateTimeFormatter.ofPattern("MM-dd HH:mm")
                .withZone(ZoneId.systemDefault())
                .format(Instant.parse(value))
        }.getOrDefault(value)
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).toInt()
}

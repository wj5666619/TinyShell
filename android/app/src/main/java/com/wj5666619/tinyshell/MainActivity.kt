package com.wj5666619.tinyshell

import android.content.Intent
import android.os.Bundle
import android.view.View
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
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
    private lateinit var btnAdd: View
    private lateinit var btnSync: View
    private lateinit var btnUpdate: TextView
    private lateinit var adapter: ToolAdapter
    private val executor = Executors.newSingleThreadExecutor()
    private val tools = mutableListOf<Tool>()
    private var syncRunning = false
    private var updateBusy = false
    private val updateManager by lazy { UpdateManager(this) }
    private val updatePrefs by lazy { getSharedPreferences("update", MODE_PRIVATE) }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)
        repo = ToolRepository(this)
        syncManager = SyncManager(this, repo)

        toolList = findViewById(R.id.toolList)
        emptyView = findViewById(R.id.emptyView)
        syncStatus = findViewById(R.id.syncStatus)
        btnAdd = findViewById(R.id.btnAdd)
        btnSync = findViewById(R.id.btnSync)
        btnUpdate = findViewById(R.id.btnUpdate)
        adapter = ToolAdapter(::openTool, ::showToolActions)
        toolList.layoutManager = LinearLayoutManager(this)
        toolList.adapter = adapter

        btnAdd.setOnClickListener { showEditor(null) }
        btnSync.setOnClickListener {
            SyncDialog(this, syncManager) { startSync ->
                if (startSync) startSync() else render()
            }.show()
        }
        btnUpdate.setOnClickListener { checkForUpdates(manual = true) }
        reload()
        if (savedInstanceState == null) checkForUpdates(manual = false)
    }

    override fun onResume() {
        super.onResume()
        if (::repo.isInitialized && !syncRunning) reload()
    }

    override fun onDestroy() {
        super.onDestroy()
        if (isFinishing) executor.shutdownNow()
    }

    private fun reload() {
        tools.clear()
        tools.addAll(repo.load())
        render()
    }

    private fun render() {
        val active = repo.active(tools)
        adapter.submit(active)
        emptyView.visibility = if (active.isEmpty()) View.VISIBLE else View.GONE
        syncStatus.text = statusText()
    }

    private fun statusText(): String {
        val config = syncManager.loadConfig()
        if (config.url.isBlank()) return "本机工具库 · v${BuildConfig.VERSION_NAME}"
        if (config.lastSyncAt.isBlank()) return "已配置 WebDAV · 尚未同步"
        return "已配置 WebDAV · 上次 ${formatTime(config.lastSyncAt)}"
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

    private fun openTool(tool: Tool) {
        if (tool.target.isBlank()) {
            Toast.makeText(this, "这张卡还没有地址", Toast.LENGTH_SHORT).show()
            return
        }
        val partition = tool.partition.ifBlank { tool.id }
        val session = getSharedPreferences("tool-session", MODE_PRIVATE)
        val sameSession = session.getString("partition", "") == partition &&
            session.getString("target", "") == tool.target
        if (!sameSession) {
            // A different tool needs a fresh :tool process; otherwise WebView
            // can only keep the first card's cookie jar.
            ToolProcess.stop(this)
        }
        session.edit()
            .putString("partition", partition)
            .putString("target", tool.target)
            .apply()
        startActivity(
            Intent(this, ToolActivity::class.java)
                .putExtra("tool_id", tool.id)
                .putExtra("tool_name", tool.name)
                .putExtra("tool_target", tool.target)
                .putExtra("tool_partition", partition)
        )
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
}

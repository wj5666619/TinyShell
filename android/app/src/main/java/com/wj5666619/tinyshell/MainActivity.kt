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
    private lateinit var adapter: ToolAdapter
    private val executor = Executors.newSingleThreadExecutor()
    private val tools = mutableListOf<Tool>()
    private var syncRunning = false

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
        adapter = ToolAdapter(::openTool, ::showToolActions)
        toolList.layoutManager = LinearLayoutManager(this)
        toolList.adapter = adapter

        btnAdd.setOnClickListener { showEditor(null) }
        btnSync.setOnClickListener {
            SyncDialog(this, syncManager) { startSync ->
                if (startSync) startSync() else render()
            }.show()
        }
        reload()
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
        if (config.url.isBlank()) return getString(R.string.local_library)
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

    private fun formatTime(value: String): String {
        return runCatching {
            DateTimeFormatter.ofPattern("MM-dd HH:mm")
                .withZone(ZoneId.systemDefault())
                .format(Instant.parse(value))
        }.getOrDefault(value)
    }
}

package com.wj5666619.tinyshell

import android.app.Dialog
import android.content.Context
import android.graphics.Color
import android.graphics.drawable.ColorDrawable
import android.view.LayoutInflater
import android.view.View
import android.widget.TextView
import com.google.android.material.textfield.TextInputEditText
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter

class SyncDialog(
    private val context: Context,
    private val manager: SyncManager,
    private val onSaved: (startSync: Boolean) -> Unit
) {
    fun show() {
        val dialog = Dialog(context, R.style.Theme_TinyShell_Dialog_Full)
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_sync, null, false)
        dialog.setContentView(view)
        dialog.window?.setBackgroundDrawable(ColorDrawable(Color.TRANSPARENT))
        dialog.window?.setLayout(
            (context.resources.displayMetrics.widthPixels * 0.92f).toInt(),
            android.view.ViewGroup.LayoutParams.WRAP_CONTENT
        )

        val url = view.findViewById<TextInputEditText>(R.id.syncUrl)
        val user = view.findViewById<TextInputEditText>(R.id.syncUser)
        val password = view.findViewById<TextInputEditText>(R.id.syncPassword)
        val note = view.findViewById<TextView>(R.id.syncNote)
        val error = view.findViewById<TextView>(R.id.syncError)
        val config = manager.loadConfig()
        url.setText(config.url)
        user.setText(config.user)
        password.hint = if (manager.hasPassword()) "留空保持已保存的密码" else "WebDAV 密码"
        note.text = when {
            config.lastSyncAt.isBlank() -> "密码只保存在本机 Keystore"
            else -> "上次同步：${formatTime(config.lastSyncAt)} · 密码保存在本机 Keystore"
        }

        fun save(startSync: Boolean): Boolean {
            return try {
                val address = url.text?.toString()?.trim().orEmpty()
                if (address.isBlank()) {
                    showError(error, "先填写 WebDAV 文件地址")
                    false
                } else {
                    val pass = password.text?.toString().orEmpty()
                    manager.saveConfig(address, user.text?.toString().orEmpty(), pass)
                    if (startSync && !manager.hasPassword()) {
                        showError(error, "请填写 WebDAV 密码")
                        false
                    } else {
                        true
                    }
                }
            } catch (e: Exception) {
                showError(error, e.message ?: "保存失败")
                false
            }
        }

        view.findViewById<View>(R.id.btnSyncClose).setOnClickListener { dialog.dismiss() }
        view.findViewById<View>(R.id.btnSyncSave).setOnClickListener {
            if (save(false)) {
                dialog.dismiss()
                onSaved(false)
            }
        }
        view.findViewById<View>(R.id.btnSyncNow).setOnClickListener {
            if (save(true)) {
                dialog.dismiss()
                onSaved(true)
            }
        }
        dialog.show()
        dialog.window?.setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
    }

    private fun showError(view: TextView, message: String) {
        view.text = message
        view.visibility = View.VISIBLE
    }

    private fun formatTime(value: String): String {
        return runCatching {
            val zone = ZoneId.systemDefault()
            DateTimeFormatter.ofPattern("MM-dd HH:mm").withZone(zone).format(Instant.parse(value))
        }.getOrDefault(value)
    }
}

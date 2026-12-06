package com.wj5666619.tinyshell

import android.content.Context
import android.view.LayoutInflater
import android.view.View
import android.widget.TextView
import androidx.appcompat.app.AlertDialog
import com.google.android.material.textfield.TextInputEditText
import java.util.UUID

class ToolEditorDialog(
    private val context: Context,
    private val existing: Tool?,
    private val onSave: (Tool) -> Unit
) {
    @Suppress("DEPRECATION")
    fun show() {
        val view = LayoutInflater.from(context).inflate(R.layout.dialog_tool, null, false)
        val name = view.findViewById<TextInputEditText>(R.id.toolName)
        val description = view.findViewById<TextInputEditText>(R.id.toolDescription)
        val address = view.findViewById<TextInputEditText>(R.id.toolAddress)
        val color = view.findViewById<TextInputEditText>(R.id.toolColor)
        val error = view.findViewById<TextView>(R.id.toolError)

        name.setText(existing?.name.orEmpty())
        description.setText(existing?.description.orEmpty())
        address.setText(existing?.let { if (it.isLocal) it.path else it.url }.orEmpty())
        color.setText(existing?.color ?: "#4F9BFF")

        val dialog = AlertDialog.Builder(context, R.style.Theme_TinyShell_Dialog)
            .setTitle(if (existing == null) "添加工具" else "编辑工具")
            .setView(view)
            .setNegativeButton("取消", null)
            .setPositiveButton("保存", null)
            .create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val title = name.text?.toString()?.trim().orEmpty()
                val desc = description.text?.toString()?.trim().orEmpty()
                val rawAddress = address.text?.toString()?.trim().orEmpty()
                val colorValue = color.text?.toString()?.trim().orEmpty()

                if (title.isBlank()) {
                    showError(error, "名称不能为空")
                    return@setOnClickListener
                }
                if (title.length > 40) {
                    showError(error, "名称最多 40 个字")
                    return@setOnClickListener
                }
                if (desc.length > 160) {
                    showError(error, "说明最多 160 个字")
                    return@setOnClickListener
                }
                if (!rawAddress.startsWith("https://") &&
                    !rawAddress.startsWith("http://") &&
                    !rawAddress.startsWith("tools/")
                ) {
                    showError(error, "地址必须是 http(s):// 或 tools/… 的本地页面")
                    return@setOnClickListener
                }
                if (colorValue.isNotBlank() && !Regex("#[0-9a-fA-F]{6}").matches(colorValue)) {
                    showError(error, "颜色格式应为 #RRGGBB")
                    return@setOnClickListener
                }

                val isOnline = rawAddress.startsWith("http://") || rawAddress.startsWith("https://")
                val id = existing?.id ?: UUID.randomUUID().toString()
                val tool = Tool(
                    id = id,
                    name = title,
                    description = desc,
                    icon = existing?.icon.orEmpty(),
                    url = if (isOnline) rawAddress else "",
                    path = if (isOnline) "" else rawAddress,
                    color = Tool.normalizeColor(colorValue.ifBlank { "#4F9BFF" }),
                    partition = existing?.partition?.ifBlank { id } ?: id,
                    updatedAt = Tool.now(),
                    extra = existing?.extra ?: "{}"
                )
                onSave(tool)
                dialog.dismiss()
            }
        }
        dialog.show()
        dialog.window?.setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_ADJUST_RESIZE)
    }

    private fun showError(view: View, message: String) {
        val text = view as TextView
        text.text = message
        text.visibility = View.VISIBLE
    }
}

package com.wj5666619.tinyshell

import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.TextView
import androidx.recyclerview.widget.RecyclerView

class ToolAdapter(
    private val onClick: (Tool) -> Unit,
    private val onLongClick: (Tool) -> Unit
) : RecyclerView.Adapter<ToolAdapter.Holder>() {

    private val items = mutableListOf<Tool>()
    private val statuses = mutableMapOf<String, ToolStatus>()

    fun submit(list: List<Tool>, nextStatuses: Map<String, ToolStatus> = emptyMap()) {
        items.clear()
        items.addAll(list)
        statuses.clear()
        statuses.putAll(nextStatuses)
        notifyDataSetChanged()
    }

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): Holder {
        val view = LayoutInflater.from(parent.context).inflate(R.layout.item_tool, parent, false)
        return Holder(view)
    }

    override fun onBindViewHolder(holder: Holder, position: Int) = holder.bind(items[position])

    override fun getItemCount(): Int = items.size

    inner class Holder(itemView: View) : RecyclerView.ViewHolder(itemView) {
        private val iconBox: View = itemView.findViewById(R.id.iconBox)
        private val iconImage: ImageView = itemView.findViewById(R.id.iconImage)
        private val monogram: TextView = itemView.findViewById(R.id.monogram)
        private val name: TextView = itemView.findViewById(R.id.name)
        private val description: TextView = itemView.findViewById(R.id.description)
        private val subtitle: TextView = itemView.findViewById(R.id.subtitle)
        private val statusDot: View = itemView.findViewById(R.id.statusDot)

        fun bind(tool: Tool) {
            name.text = tool.name
            description.text = tool.description
            description.visibility = if (tool.description.isBlank()) View.GONE else View.VISIBLE
            subtitle.text = tool.subtitle
            monogram.text = tool.name.trim().take(1).ifBlank { "?" }
            val color = runCatching { Color.parseColor(tool.color) }.getOrDefault(Color.parseColor("#4F9BFF"))
            iconBox.background = GradientDrawable().apply {
                shape = GradientDrawable.RECTANGLE
                cornerRadius = dp(14)
                setColor(color)
            }

            val request = "${tool.id}|${tool.icon}|${tool.url}|${tool.path}"
            iconImage.tag = request
            iconImage.setImageDrawable(null)
            iconImage.visibility = View.GONE
            monogram.visibility = View.VISIBLE
            ToolIconLoader.load(itemView.context, tool) loadIcon@{ bitmap ->
                if (iconImage.tag != request) return@loadIcon
                if (bitmap != null) {
                    iconImage.setImageBitmap(bitmap)
                    iconImage.visibility = View.VISIBLE
                    monogram.visibility = View.GONE
                }
            }

            bindStatus(tool)

            itemView.setOnClickListener { onClick(tool) }
            itemView.setOnLongClickListener {
                onLongClick(tool)
                true
            }
        }

        private fun bindStatus(tool: Tool) {
            if (!tool.isOnline) {
                statusDot.visibility = View.GONE
                return
            }
            statusDot.visibility = View.VISIBLE
            val status = statuses[tool.id]
            val color = when (status?.state) {
                "ok" -> Color.parseColor("#34D399")
                "auth" -> Color.parseColor("#F5B942")
                "down" -> Color.parseColor("#EF6464")
                else -> Color.parseColor("#5B6775")
            }
            statusDot.background = GradientDrawable().apply {
                shape = GradientDrawable.OVAL
                setColor(color)
            }
            statusDot.tooltipText = when {
                status == null -> "正在检查连接"
                status.state == "ok" -> "可访问 · HTTP ${status.code} · ${status.ms} ms"
                status.state == "auth" -> "需要登录或拒绝访问 · HTTP ${status.code}"
                else -> "无法连接${if (status.error.isBlank()) "" else " · ${status.error}"}"
            }
        }

        private fun dp(value: Int): Float =
            itemView.resources.displayMetrics.density * value
    }
}

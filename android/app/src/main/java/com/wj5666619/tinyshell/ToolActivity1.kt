package com.wj5666619.tinyshell

/**
 * Slot 1 of the Android tool page. The manifest pins this class to `:tool1`;
 * inheriting ToolActivity keeps all WebView behaviour identical.
 */
class ToolActivity1 : ToolActivity() {
    override val slot: Int get() = 1
}

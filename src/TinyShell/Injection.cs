using System;
using System.Text;
using Newtonsoft.Json;

namespace TinyShell;

/// <summary>
/// 把 tools.json 里配置的 CSS / JS 拼成一段“文档创建时执行”的脚本。
/// 不改变站点本身，只在本机这个 profile 里生效。
/// </summary>
public static class Injection
{
    /// <summary>单条注入的上限，避免一份配置把启动拖垮。</summary>
    public const int MaxLength = 256 * 1024;

    public static string? Build(ToolDefinition tool)
    {
        var inject = tool.Inject;
        if (inject == null) return null;

        var css = Trim(inject.Css);
        var js = Trim(inject.Js);
        if (css == null && js == null) return null;

        if ((css?.Length ?? 0) + (js?.Length ?? 0) > MaxLength)
        {
            Log.Write($"inject skipped: {tool.Id} 的注入内容超过 {MaxLength} 字符");
            return null;
        }

        var atStart = string.Equals(inject.RunAt?.Trim(), "start", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(inject.RunAt)
            && !atStart
            && !string.Equals(inject.RunAt!.Trim(), "ready", StringComparison.OrdinalIgnoreCase))
        {
            Log.Write($"inject runAt 无法识别（{inject.RunAt}），按 ready 处理：{tool.Id}");
        }

        var script = Template
            .Replace("__CSS__", JsonConvert.SerializeObject(css ?? ""))
            .Replace("__HAS_JS__", js == null ? "false" : "true")
            .Replace("__JS__", js ?? "")
            .Replace("__AT_START__", atStart ? "true" : "false");

        Log.Write($"inject ready: {tool.Id} (css {(css?.Length ?? 0)} 字符, js {(js?.Length ?? 0)} 字符, {(atStart ? "start" : "ready")})");
        return script;
    }

    private static string? Trim(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return value!.Trim();
    }

    private const string Template = """
(function () {
  var css = __CSS__;
  function __tinyApplyCss() {
    if (!css) return;
    var root = document.head || document.documentElement;
    if (!root) { document.addEventListener('DOMContentLoaded', __tinyApplyCss, { once: true }); return; }
    try {
      var style = document.createElement('style');
      style.setAttribute('data-tinyshell', 'inject');
      style.textContent = css;
      root.appendChild(style);
    } catch (e) { console.warn('[TinyShell] inject css failed:', e); }
  }
  function __tinyApplyJs() {
    if (!__HAS_JS__) return;
    try {
__JS__
    } catch (e) { console.warn('[TinyShell] inject js failed:', e); }
  }
  function __tinyRun() { __tinyApplyCss(); __tinyApplyJs(); }
  if (__AT_START__) { __tinyRun(); }
  else if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', __tinyRun, { once: true });
  else __tinyRun();
})();
""";
}

# Windows 2.2.0 实测记录

日期：2026-12-10。构建：`pwsh -File build.ps1` → `dist\TinyShell.exe` 5,440,512 B，内置网页包 3779.7 KB，页脚 `v2.2.0`。

## 测试环境

- 隔离目录 `tmp-22-test`：复制 `dist\TinyShell.exe` + `portable.flag`，`--no-single-instance`，`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9337`。
- `data\apps\小壳\tools.json` 只放一张卡片「测试站」，指向本地 `http://127.0.0.1:9400/` 的 Node 页面，标题可在页面里改。
- 用 Node + 内置 WebSocket 连 CDP：`Runtime.evaluate` 改标题与读数，`Page.captureScreenshot` 截图。

## 结果

| 场景 | 标题 | `getUnread()` | 卡片角标 |
| --- | --- | --- | --- |
| 前缀圆括号 | `(9) 新消息 · 测试站` | `{"count":9}` | `9` |
| 前缀方括号 | `(3) 收件箱 · 测试站` | `{"count":3}` | `3` |
| 尾部方括号 | `收件箱 [5]` | `{"count":5}` | `5` |
| 三位数 | `(120) 收件箱 · 测试站` | `{"count":120}` | `99+` |
| 打开该工具页后 | 不变 | `{"items":[]}` | 隐藏 |
| 外观面板切「关闭」 | 不变 | 不请求 | 隐藏，`localStorage` 写入 `unread:"off"` |
| 切回「开启」 | 不变 | 恢复 | 重新显示 |

补充：

- 只有非活动标签才累计；当前正在看的工具页 `DocumentTitleChanged` 会把未读保持为 0，因此自己正在浏览的页面不会跳出角标。
- 首页每 4 秒轮询一次 `getUnread`，从别的标签切回首页时 `visibilitychange` 再补一次；隐藏页面的定时器会被 Chromium 降频，所以显示以回到首页那一瞬为准。
- 首页切到 `visible` 后 3 秒内角标即更新；关闭工具页后角标随标签一起消失。

## 截图

- `docs/windows-2.2-unread.png`：首页在线工具卡片右侧「9」角标（健康点与「在线」角标之间）。
- `docs/windows-2.2-look.png`：外观面板，新增「未读角标 开启 / 关闭」一行。

## 未覆盖

- 桌面通知、托盘未读总数、独立窗口（`openDetached`）内的角标。
- 真实站点（Gmail / 飞书 / Discord）未逐个登录验证，只用本地可改标题的页面覆盖了解析与展示链路。
# Windows 3.0.0 本机实测记录

2026-12-10 · 环境：Windows 10（本机）、WebView2 运行时、Node 脚本经 CDP 读取真实 DOM。

## 构建产物

| 文件 | 大小 | 校验 |
| --- | --- | --- |
| `dist\TinyShell.exe` | 5,468,672 B（5.22 MB） | SHA-256 `523bb1989d476f0b9ece9186475803de30a07f556f903d5722b0f8f376081d80` |
| `dist\TinyShell-3.0.0.zip` | 5,129,048 B | SHA-256 `80bdeaa6c5f18b2e524920d5e06434ff1e763fff06f9b4ee58606652064570de` |

FileVersion `3.0.0.0`，ProductVersion `3.0.0+59fb390c42d11800375b2e7d100fcacf96b7f695`。

## 浅色主题

方法：先注入 `*{transition:none!important;animation:none!important}` 再读计算样式（窗口在后台时过渡会冻结在起始值，不禁用会读到旧颜色）。

- 深色基线：`body` 背景 `rgb(10, 12, 15)`，全页 0 处亮度 > 0.85 的表面。
- 浅色主页：`html[data-theme="light"]` 生效，底 `#f4f6f9`、面板 `#fff`；扫描结果只剩强调色元素（图标、状态点）与 `.toast`（有意保持深底）。
- 浅色弹层：工具、外观、商店、命令面板、同步、开启动画六个弹层逐一打开扫描，修完后仅剩 `swatch`、`accent-dot`、`store-mark`、`modal-primary`，命令面板 `[]`。
- 对比度（浅色）：`.name` 17.13、`.desc` 6.27、`.nav-item` 14.70、`.hint` 6.30、`.footer .tip` 6.67、`.eyebrow` 5.08、`#q` 17.13、`.badge` 5.03、`.version-btn` 5.08。`--faint` 由 `#7a8595` 调深到 `#5e6a7a` 后达标。
- 持久化：点「浅色」→ `localStorage["tinyshell.look"].theme = "light"`、`documentElement.dataset.theme = "light"`；点「深色」→ 回 `dark`。

## 动效 token

- `:root` 内 `--dur-fast: 140ms`、`--dur: 190ms`、`--dur-slow: 240ms`、`--ease: cubic-bezier(.2,.7,.2,1)` 已定义。
- 全文搜 `\dvar\(--dur` 为 0 处（改写时曾把 `health-pulse 1.2s ease-in-out` 误替换成 `1var(--dur-slow)`，已还原并复查）。
- 剩余非变量时长仅 `card-in .34s`，符合预期。

## 快捷键一览

- 非输入态按 `?` → `#keys-modal` 打开，`keysRows = 9`。
- `Esc` → 关闭，返回 true。
- 命令面板存在「快捷键一览」动作。

## 书签导入

解析（5 条样例：figma、chatgpt、drawio、tinypng 重复项、`javascript:` 伪链接）：

- 汇总「可导入 3 个，跳过 2 个（重复、非 http/https 或超出上限）。」
- 预览 3 行，`#import-go` 启用。

端到端（dev 实例，14 张卡片基线）：

- 上传只含 1 条 URL 的书签文件 → 点导入 → 卡片 14 → 15，新建卡 `{name:"导入测试", color:"#e46a6a", kind:"online"}`，汇总「导入完成：新增 1 张卡片。」
- 用 `deleteTool` 删除测试卡 → 回到 14 张。

> 过程中发现 `saveTool` 的 `zoom` 传字符串 `'0'` 会被宿主拒绝（「缩放范围是 0.5 到 2.0」），导致「新增 0 张，失败 1 个」；改为传空串后通过，与前端编辑器行为一致。

## 构建产物复测

同一套脚本对 `dist\TinyShell.exe`（非 `--dev`，资源已打包）重跑：

- `keysRows = 9`，开关正常。
- 书签解析「可导入 3 个，跳过 2 个」，预览 3 行。
- 主题写入 / 回读正确。
- 页脚文案「最终版本 3.0.0 · 项目已归档，仅保留源码、文档与历史 Release」，`#version` 占位 `v3.0.0`，`#theme-seg` 3 个按钮。

## 未覆盖

- 截图：WebView2 窗口在无交互会话下 `Page.captureScreenshot` 会挂起，本轮全部改为数值断言，没有新增界面截图。
- 真机 / 模拟器：Android 1.0.0 与 iOS 1.0 源码本轮未改动，不涉及回归。
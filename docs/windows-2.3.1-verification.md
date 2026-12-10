# Windows 2.3.1 实测记录

日期：2026-12-10。构建：`pwsh -File build.ps1` → `dist\TinyShell.exe` 5,450,752 B，页脚 `v2.3.1`；`TinyShell-2.3.1.zip` 5,112,799 B。

## 测试环境

- 隔离目录 `tmp-24-test`：`dist\TinyShell.exe` + `portable.flag`，`--no-single-instance`，`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9339`。
- 全新的 `tools.json`（14 张内置卡片），通过 `window.tiny` 接口建空间，用 CDP 派发真实 DragEvent / click 验证界面。

## 空间排序

| 步骤 | 结果 |
| --- | --- |
| 新建 A / B / C | 侧栏 `A,B,C`，宿主 `spaces` 数组同序 |
| 拖 A 到 C 上 | 拖动中 A 半透明（`is-space-dragging`），C 顶部出现强调线（`is-space-over`） |
| 松手 | 宿主顺序变 `B,C,A`，提示「空间顺序已更新」，侧栏同步刷新 |
| 落盘 | `tools.json` 的 `spaces` 依次为 B / C / A |
| 重启进程 | 侧栏仍为 `B,C,A` |

## 未分组入口

| 步骤 | 结果 |
| --- | --- |
| 外观 →「未分组入口 隐藏」 | 侧栏只剩空间项，`localStorage` 写入 `loose:"off"` |
| 刷新页面 | 仍隐藏，卡片总数不变 |
| 重启进程 | 仍隐藏 |
| 切回「显示」 | 「未分组」立即出现，计数为当时的未分组卡片数 |
| 停在「未分组」时切隐藏 | 自动切回全部工具，不留下空白列表 |

## 回归

- 卡片拖进空间：`is-drop` 高亮、计数 +1、未分组数 -1，与 2.3.0 行为一致。
- 空间改名 / 换色 / 删除、空空间空状态、右键「移动到空间…」二级菜单未受影响。
- 外观「恢复默认」后四个分段控件都回到第一项（强调色、舒适、正常、开启、显示）。

## 截图

- `docs/windows-2.3-look.png`：外观面板，新增「未分组入口 显示 / 隐藏」与说明。
- `docs/windows-2.3-spaces.png`：三个空间，顺序为拖动后的结果。

## 未覆盖

- 拖到列表末尾空白处的排序（当前实现只支持插到某一项前面）。
- 真实鼠标拖拽的长按 / 抖动容错，只用合成的 DragEvent 覆盖了逻辑链路。
- Tauri 端未实现 `reorderSpaces`，未测。
# Windows 2.7.0 逐项实测

- 构建：`pwsh -File build.ps1`，`dist\TinyShell.exe` 5,464,576 B，FileVersion `2.7.0.0`，ProductVersion `2.7.0+d8ee003`。
- 环境：Windows 本机，`TinyShell.exe --dev --app app --no-single-instance`，WebView2 挂 `--remote-debugging-port=9377`，用 CDP 读真实 DOM 断言，不靠肉眼。

## 主搜索

| 输入 | 命中卡片 | 说明 |
| --- | --- | --- |
| 空 | 14 | 全量 |
| `tinypng.com` | 1 | 域名命中 TinyPNG |
| `压缩` | 1 | 说明命中 TinyPNG |
| `excalidraw` | 1 | id / 名称命中 |
| `本地` | 10 | 类型词命中全部本地页 |
| `在线 设计` | 0 | AND 语义，工具库无「设计」 |
| `不存在的词` | 0 | 空态文案正确 |
| 清空 | 14 | 全量恢复 |

空态文案实测为「没有找到工具 / 没有匹配“zzzz不存在”的结果。换个关键词，或切回全部工具。」

## 命令面板（Ctrl+K）

输入 `tinypng.com` → 唯一结果「TinyPNG · 在线工具 · 在线压缩 PNG / JPG」。改动前该输入为 0 条。

## 商店搜索

| 输入 | 计数 | 卡片数 |
| --- | --- | --- |
| 空 | 24 / 24 | 24 |
| `图` | 10 / 24 | 10 |
| `设计` | 5 / 24 | 5 |
| `压缩` | 4 / 24 | 4 |
| `zzz` | 0 / 24 | 0 |

打开商店后 `document.activeElement` 即搜索框，清空后恢复 24 / 24。

## 口径

- 域名命中依赖宿主下发的 `location` 字段（前端另有 `url` 兜底），两处都读。
- 本轮没有动布局与配色，未做截图比对；视觉验收沿用 2.6 的结论。
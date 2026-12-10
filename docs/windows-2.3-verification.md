# Windows 2.3.0 实测记录

日期：2026-12-10。构建：`pwsh -File build.ps1` → `dist\TinyShell.exe` 5,450,240 B（5.20 MB），页脚 `v2.3.0`；`TinyShell-2.3.0.zip` 5,112,055 B。

## 测试环境

- 隔离目录 `tmp-23-test`：复制 `dist\TinyShell.exe` + `portable.flag`，`--no-single-instance`，`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9338`。
- 预置 `data\apps\小壳\tools.json` 只有 3 张卡：`figma`（`group:"设计"`）、`notion`、`excalidraw`。启动后程序按既有升级逻辑补齐 8 张 lab 卡片，最终 11 张卡。
- 用 Node + 内置 WebSocket 连 CDP：`Runtime.evaluate` 执行操作、`Page.captureScreenshot` 截图。

## 宿主侧

| 操作 | 结果 |
| --- | --- |
| `listSpaces()` 首次 | `{"loose":10,"spaces":[{"color":"","count":1,"id":"space","name":"设计"}]}` —— 旧 `group` 自动升成空间 |
| `saveSpace({name:'写作',color:'#4f9bff'})` | 返回两个空间，写作 `id:"space-2"`、`count:0`，`loose` 仍 10 |
| `setToolGroup('notion','写作')` | notion 的 `group` 变 `写作`，写作 `count:1`、`loose:9` |
| `saveSpace({name:'设计稿',oldName:'设计',color:'#b07cff'})` | 空间改名并换色，figma 的 `group` 级联成 `设计稿` |
| `deleteSpace('写作')` | 空间删除，notion 的 `group` 变空，`loose` 回到 10 |

中文名 slug 为空时 `NewSpaceId` 走 `space` / `space-2` 递增，重名会自动加后缀。

## 界面侧

| 场景 | 结果 |
| --- | --- |
| 点侧栏 `+` | 弹出「新建空间」，名称框 20 字上限，7 个色点 |
| 填「写作」选橙色 → 提交 | 侧栏立刻出现「写作」色点与计数，弹窗关闭，提示「已新建空间「写作」」 |
| 右键空间项 | 弹出「编辑空间」，名称回填、当前色点高亮、出现「删除空间」 |
| 点「删除空间」 | 确认后空间消失，原卡片回到「未分组」，提示「已删除空间「写作」」 |
| 拖 notion 到「设计稿」 | 目标项高亮，落下后计数变 2、未分组 9，提示「已放入空间「设计稿」」 |
| 右键卡片 →「移动到空间…」 | 二级菜单列出 `✓ 设计稿 / 写作 / 新建空间… / 移出空间`；点「写作」后移动成功且菜单关闭 |
| 只看空空间 | 显示「这个空间还是空的 / 把卡片拖到左侧…」 |
| 编辑卡片 | 「所属空间」下拉列出 `不放入空间 / 设计稿 / 写作`，当前空间预选 |
| 顶部面包屑 | 单行显示「工作台 / 空间 · 设计稿」，区块计数为当前可见数量 |

## 顺手修掉的问题

- 在线卡片右键菜单此前整块不出现：构建时执行到 `icon('open')`（应为 `svgIcon`）抛错，`menu` 没被 `appendChild`。修正后菜单正常，且「手机打开链接」「离线副本」回到正确位置。
- 「移动到空间…」二级菜单会被文档级点击监听立刻关掉（点击目标还是已卸载的旧菜单），给该按钮加了 `stopPropagation`。
- 空空间的卡片计数 `0` 原本也渲染出来，现在为 0 时只留空间名。

## 截图

- `docs/windows-2.3-home.png`：侧栏「空间 · 设计稿」色点 + 计数，只看该空间时列表只剩 Notion，区块计数 1。
- `docs/windows-2.3-space.png`：编辑空间弹窗，名称回填、色点高亮、左下「删除空间」。

## 未覆盖

- 空间拖拽排序入口（宿主 `reorderSpaces` 已实现，前台未接）。
- 空间未读汇总只在有真实站点累计未读时才会显示，本轮用桌面壳的在线站点未触发。
- Android 与 Tauri 端未实测空间；Tauri 的 `listSpaces` 仍返回空数组。
# Windows 2.5.0 实测记录

日期：2026-12-10。构建：`pwsh -File build.ps1` → `dist\TinyShell.exe` 5,457,408 B，FileVersion 2.5.0.0；`TinyShell-2.5.0.zip` 5,119,317 B。

## 测试环境

- 隔离目录 `tmp-25-test`：`dist\TinyShell.exe` + `portable.flag`，`--no-single-instance`，`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9375`。
- 14 张内置卡片；在线页用草料二维码（`https://cli.im/`），通过 CDP 派发真实 `Ctrl+F` 键事件与鼠标移动。

## 页内查找

| 步骤 | 结果 |
| --- | --- |
| 工具页按 `Ctrl+F` | 右上角出现查找栏（输入框 + `0/0` + 上/下/关闭），输入框自动聚焦 |
| 输入「生成二维码」 | 计数 `1/3`，当前命中在绿色按钮上画成琥珀底，其余命中为青绿底 |
| `Enter` | `2/3`，滚动到下一个命中 |
| `Shift+Enter` | 回到 `1/3` |
| `Esc` | 查找栏移除，`CSS.highlights` 中两个注册项都被清空 |
| 首页按 `Ctrl+F` | 顶部搜索框获得焦点，不弹查找栏 |
| 单页应用重绘 | `MutationObserver` 260ms 后重新收集，序号保持在合法范围 |

## 空间与命令面板

| 步骤 | 结果 |
| --- | --- |
| 把卡片归入空间「设计」 | 侧栏项右侧出现箭头入口（`title` 为「打开「设计」里的 1 个工具」） |
| 鼠标移到空间项 | 箭头由透明变可见，悬停箭头本身显示青绿底 |
| 点箭头 | 直接打开组内工具，不经过空间弹窗 |
| 空空间 | 不渲染箭头；弹窗里的「打开这一组」仍是禁用态 |
| `Ctrl+K` 输入「打开这一组」 | 只留「打开这一组：设计」一条，回车批量打开 |

## 回归

- `Ctrl+Alt+R` 阅读模式、`Ctrl+Shift+S` 离线收藏、`Ctrl+1…9` 直达卡片、`Ctrl+0` 回首页都不受新的 `Ctrl+F` 分支影响。
- 查找栏的 keydown 全部 `stopPropagation`，不会触发站点自身的快捷键；关闭后文档级 Esc 监听一并移除。
- 空间拖拽排序、右键菜单、卡片拖入空间与 2.4.0 行为一致。

## 截图

- `docs/windows-2.5-find.png`：草料二维码页查找「生成二维码」，计数 1/3，当前命中琥珀色。
- `docs/windows-2.5-space.png`：侧栏空间项悬停出现整组打开箭头。
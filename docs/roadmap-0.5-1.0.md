# 小壳 0.5–1.0 跨平台、同步与单页 EXE 路线图

> 状态：Windows 2.0.0 已构建（新增工具商店与场景、按站点权限与审计、扫码互传、同步冲突与历史回滚、离线工作台，保留 1.9 的一键建卡与权限中心、1.8 的分组/收藏/最近使用与双工具并排）；Android 1.0.0 已接入系统分享与 `tinyshell://` 建卡；macOS/Linux 0.7.4、iOS 1.0 源码作为平台预览继续独立更新；统一清单已接入 Windows、Android 和 Tauri 桌面壳。

## 先说结论

这三个目标不能塞进同一个 0.5 版本：

- **跨平台**是客户端架构问题，Windows 的 WinForms + WebView2 不能直接搬到 Android / iOS。
- **配置同步**是数据模型和冲突合并问题，必须先定义“同步什么、不同步什么”。
- **网页转 EXE**是 Windows 构建器问题，可以独立于跨平台先做。

建议按下面的顺序落地，先统一数据层，再统一界面：

| 版本 | 范围 | 目标 |
| --- | --- | --- |
| 0.5.0 | Windows | 已实现：配置同步 + 单页 EXE 导出 |
| 0.6.0 | Android | 已实现：共享工具库、手机 WebView、同步 |
| 0.7.0 | Android | 已实现：3 个工具标签、3 个独立进程槽、重启恢复 |
| 0.8.1 | Android | 已实现：命令面板、在线工具状态点、阅读模式，对齐 Windows 1.5.0 / 1.5.1 |
| 0.9.0 | Android | 已实现：扫码添加/更新卡片、顶部「扫」入口、命令面板扫码动作 |
| 0.7.2 | macOS / Linux | 已实现：Tauri 2 桌面壳、共用工具库、WebDAV 同步、下载校验与 Windows/Linux 自动替换 |
| 0.7.4 | macOS / Linux | 已实现：命令面板、阅读模式、状态点、单实例、托盘、热键、退出恢复；安装包待 CI |
| 0.8.0 | iOS | 源码与模拟器构建完成；TestFlight 待 Apple 签名 |
| 1.0.0 | Windows | 已发布：Windows 稳定版 1.0，统一清单、自动下载校验与替换 |
| 1.1.0 | Windows | 已发布：`Ctrl+1…9` 工具快捷键、退出恢复标签、`rememberTabs` |
| 1.2.0 | Windows | 已发布：卡片拖动排序、置顶常用工具、`pinned` 字段 |
| 1.3.0 | Windows | 已发布：`TinyShell.exe pack` 命令行单页 EXE |
| 1.4.0 | Windows | 已发布：本地 HTML 目录整包离线单页 EXE |
| 1.4.1 | Windows | 已发布：修复本地页面卡片右键不显示导出 |
| 1.5.0 | Windows | 已发布：命令面板、阅读模式、在线工具状态点 |
| 1.5.1 | Windows | 已发布：修复 WebView 目录占用导致的 `0x800700AA` |
| 1.6.0 | Windows | 已发布：8 个实验室功能 + 旧工具库自动补齐到 14 张卡 |
| 1.7.0 | Windows | 已发布：工具包、工作区、便携模式、离线收藏、多账号、备份迁移、剪贴板捕获 |
| 1.8.0 | Windows | 已发布：工具分组/收藏/最近使用、双工具并排、独立窗口、统一下载中心与文件拖出 |
| 1.9.0 | Windows | 已发布：一键建卡自动识别、权限与隐私中心、手机扫码添加；Android 0.9.0 同步支持扫码导入 |
| 2.0.0 | Windows | 本次：工具商店与场景、按站点权限与审计、扫码互传、同步冲突与历史回滚、离线工作台 |
| 1.0.0 | Android | 本次：系统分享与 `tinyshell://` 建卡，保留三工具标签、命令面板、状态点与阅读模式 |
| 1.0.0 | iOS | 源码：URL Scheme `tinyshell` 与 `onOpenURL`，待 macOS / Xcode 出包 |

不推荐一上来把 Windows 壳重写成 Tauri 2 全平台。那会同时改动窗口、标签、WebView、托盘、更新器和安装包，回归面太大。更稳的做法是：**保留 Windows 壳，新增移动端和 macOS/Linux 壳，共用一套 `tools.json` / `sync.json` 协议**。

## 平台矩阵

| 能力 | Windows | Android | macOS / Linux | iOS |
| --- | --- | --- | --- | --- |
| 工具卡片工作台 | 已有 | 已有 | 新增 | 新增 |
| 多标签 WebView | 已有 | 3 个工具标签（进程隔离） | 新增 | 新增 |
| 每工具独立会话 | WebView2 profile | WebView 数据目录 + 独立进程 | 应用级 WebView 会话（0.7.1） | WKWebView 数据存储 |
| 配置同步 | 0.5 | 0.6 | 0.7 | 0.8 |
| 导出单页 EXE | 0.5 | 不支持 | 不支持 | 不支持 |
| 自动更新 | 1.0：下载校验后替换并重启 | APK 下载/校验/安装 | Windows 便携版/Linux AppImage 下载校验替换；macOS 打开 DMG | App Store |
| 桌面快捷方式 | 已有 | 无 | 可做 | 无 |
| 工具分组 / 收藏 / 最近使用 | 1.8.0 已有 | 未接入 | 未接入 | 未接入 |
| 双工具并排 / 独立窗口 | 1.8.0 已有 | 不支持 | 不支持 | 不支持 |
| 统一下载中心 / 文件拖出 | 1.8.0 已有 | 下载交给系统 | 不支持 | 不支持 |
| 一键建卡自动识别 | 1.9.0 已有 | 未接入 | 未接入 | 未接入 |
| 权限与隐私中心 | 1.9.0 已有 | 系统级权限 | 系统级权限 | 系统级权限 |
| 手机扫码添加 | 1.9.0 生成二维码 | 0.9.0 扫码导入 | 不支持 | 0.9.0 源码接入 |
| 实验室 8 项 | 1.6.0 已有 | 未接入 | 未接入 | 未接入 |

移动端不能承诺“和桌面共用登录态”。Cookie、证书、WebView 实现都不同，能同步的是**工具定义和设置**，不是登录会话。

## 一、配置同步

### 同步什么

同步包只放可迁移数据：

- 工具卡片：名称、说明、URL / 相对路径、颜色、图标、分组、排序。
- 应用设置：主题、启动页、更新通道、是否自动检查更新。
- 工具包引用：只存来源和版本，不重复存大文件。
- 图标：小于 64 KB 的图标转成 data URL；大图标存独立资源。

不同步：

- WebView Cookie、登录态、缓存、`localStorage`。
- 窗口位置、窗口大小、最近标签、托盘状态。
- 本机绝对路径、桌面快捷方式、WebView profile 目录。
- 更新包和日志。

### 同步包格式

```json
{
  "schema": 2,
  "deviceId": "win-9f2c",
  "updatedAt": "2026-12-06T10:00:00Z",
  "tools": [
    {
      "id": "mermaid",
      "updatedAt": "2026-12-06T09:58:00Z",
      "deleted": false,
      "name": "Mermaid 图表",
      "kind": "online",
      "location": "https://mermaid.live/",
      "locations": {
        "windows": "https://mermaid.live/",
        "android": "https://mermaid.live/"
      },
      "color": "#3FB6C8",
      "order": 7
    }
  ],
  "settings": {
    "theme": "matte-dark",
    "autoUpdate": true
  }
}
```

### 冲突规则

- 以工具为最小单位合并，不整包覆盖。
- 每张卡带 `updatedAt`，同一 id 取更新时间较新的版本。
- 删除写 `deleted: true` 墓碑，保留 30 天，避免另一台设备把旧卡同步回来。
- 先写本地 `.tmp`，成功后再替换；同步前保留一份 `sync-backup.json`。
- 服务端返回 `412 Precondition Failed` 时，重新拉取、合并、再提交，最多重试 2 次。

### 后端优先级

1. **WebDAV（推荐）**：坚果云、Nextcloud、群晖等。用户自带存储，跨平台稳定。
2. **GitHub Gist**：上手快，但需要 token，国内网络可能不稳。
3. **自建 TinyShell 同步服务**：账号、审计、冲突都可控，但需要服务器和运维。
4. **本地加密导入导出**：不做云同步时的兜底。

0.5 先做 WebDAV + 本地导出。凭据用 Windows DPAPI（CurrentUser）加密后单独存 `sync-secret.bin`，不进 `tools.json`；同步包是明文 JSON，但只在用户自己的 WebDAV 上。

### 0.5 验收（已实现）

- 两台 Windows 设备用同一 WebDAV 目录，5 秒内看到对方新增的卡片。
- 同时修改同一张卡，不丢数据，冲突按 `updatedAt` 解决。
- 删除卡片后另一台设备不会把它复活。
- 断网、401、412、磁盘只读都有明确提示，旧配置不丢。
- 同步包中搜不到 Cookie、密码、窗口坐标。

## 二、网页转单页 EXE

### 两种产物，不要混在一起

**A. 在线网页外壳 EXE**

- 输入一个 http/https URL，生成一个独立 exe。
- 运行时用 WebView2 打开该 URL，窗口标题、图标、初始尺寸可配置。
- 体积约 1–2 MB，但目标机器需要 WebView2 运行时。
- 适合公司后台、内部工具、单页应用入口。

**B. 离线网页整包 EXE**

- 把 HTML、JS、CSS、图片打成 zip，嵌进 exe。
- 用 WebView2 的虚拟主机映射读取，断网可用。
- 体积 = 网页素材 + 外壳；大图和大视频会让 exe 迅速变大。
- 只适合静态页面、文档、简单工具；依赖后端 API 的网站离线打不开。

不建议把“生成安装包”叫成“网页转 EXE”。安装包是安装器，不是单文件应用。

### 实现方式

0.5 先做在线外壳，采用**通用宿主 + 追加配置**，避免每张卡都调用编译器：

1. 复用现有 `TinyShell.exe` 作为宿主，不再单独发布 `TinyShell.Single.exe`。
2. 导出时生成 `payload.json`，追加到宿主末尾，并写入固定 footer（magic + 长度 + SHA-256）。
3. 宿主启动时读自己的尾部，校验后加载 URL、标题、图标、窗口尺寸。
4. 输出 `xxx.exe` 和 `xxx.exe.sha256`；0.5 只支持标题取工具名、默认窗口尺寸，图标暂用宿主默认图标。
5. 离线整包放到 0.6/0.7，用同一套 footer，只是 payload 里多一个 zip。

### 安全边界

- 只允许 http/https；拒绝 `file:`、`javascript:`、`data:` 和自定义协议。
- 导出前让用户确认“这是我有权打包的页面”，并显示“未签名 exe，首次运行可能触发 SmartScreen”。
- 不把 Cookie、登录态、WebView profile 打进 exe。
- 不在 exe 里内置自动更新；单页 EXE 是静态入口。
- 后续如要公开分发，必须做 Authenticode 签名；没有签名就明确标注。

### 0.5 验收（已实现）

- 输入一个 URL，10 秒内生成可双击运行的 exe。
- 目标机器没有 WebView2 时给出下载提示，不白屏。
- 生成的 exe 不包含源机器的 Cookie、用户名、路径。
- 修改标题/图标/窗口尺寸后重新导出，旧文件不被覆盖。
- 输出 SHA-256；文件被改动一位，宿主拒绝启动。

## 三、跨平台客户端

### Android（0.6，已实现）

- Kotlin + Android WebView，不引入 React Native / Flutter，保持体积。
- 首页复用卡片式信息架构，但按手机宽度改单列。
- `partition` 映射为 WebView 数据目录；工具页固定运行在 `:tool` 进程，切换卡片时结束旧进程，避免 Cookie 串号。
- 工具库读写、WebDAV 同步；不支持导出 EXE。
- 处理返回键、后台冻结、下载文件、外部浏览器跳转。
- 受单进程单数据目录限制，0.6 一次只保留一个工具页；多工具页留到后续版本。

### macOS / Linux（0.7）

- 优先 Tauri 2（Rust + 系统 WebView），或 Avalonia + WebView；二选一在 0.6 结束前做技术验证。
- 复用首页 HTML/CSS 和 `bridge` 协议，减少 UI 重写。
- 托盘、全局热键、单实例、窗口记忆按平台重做。
- 更新包按 `macos-arm64` / `macos-x64` / `linux-x64` 分资产。

### iOS（0.8）

- SwiftUI + WKWebView；App Store 审核对“网页聚合器”较敏感，需要准备审核说明。
- 只同步工具定义，不承诺共享登录态。
- 不做 EXE 导出，不做任意代码执行。
- 先 TestFlight，再决定是否公开上架。

## 四、更新清单升级

当前 `latest.json` 只有单文件 `url`。多平台后改成：

```json
{
  "version": "0.5.0",
  "notes": "配置同步与单页 EXE",
  "platforms": {
    "windows-x64": {
      "url": "https://.../TinyShell-0.5.0.exe",
      "sha256": "...",
      "size": 1234567
    },
    "android-arm64": {
      "url": "https://.../TinyShell-0.5.0.apk",
      "sha256": "...",
      "size": 2345678
    },
    "macos-arm64": {
      "url": "https://.../TinyShell-0.5.0.dmg",
      "sha256": "...",
      "size": 3456789
    }
  }
}
```

- Windows 客户端优先读 `platforms.windows-x64`，读不到时回退旧 `url`。
- 每个资产独立 SHA-256 和大小；清单本身仍不签名，信任边界写进 `SECURITY.md`。
- Release workflow 改为矩阵构建；先跑 Windows，Android/macOS 逐个接入，避免一次全红。

## 五、版本与优先级

### 0.5.0（Windows，建议先做）

1. `SyncService`：WebDAV、ETag、合并、墓碑、备份。
2. 同步设置页：地址、账号、远程目录、立即同步、冲突提示。
3. `SingleExeExporter`：在线外壳、payload footer、SHA-256、图标/标题。
4. 单元测试：合并、删除、412、断网、损坏 payload。
5. 文档：同步格式、EXE 导出边界、安全说明。

### 0.6.0（Android，已实现）

1. 工具库读取与同步。
2. WebView 卡片工作台与工具页。
3. 手机端设置与冲突提示。
4. 不碰 EXE 导出。

### 0.7.0 / 0.8.0

1. macOS/Linux 壳。
2. iOS TestFlight。
3. 多平台更新清单与发布流水线。

## 六、明确不做

- 不把 WebView Cookie 同步到其他设备。
- 不承诺所有网站都能离线打包。
- 不在 Android/iOS 上生成 Windows EXE。
- 不在没有代码签名的情况下宣称“安全无毒”。
- 不为跨平台把现有 Windows 0.4.0 直接推倒重来。

## 七、需要确认的三件事

1. 平台顺序：`Windows + Android 先落地`，还是三桌面 + 双移动一次全上。
2. 同步后端：WebDAV、GitHub Gist、自建服务，先选一个主路径。
3. EXE 形态：先在线外壳，还是在线 + 离线整包一起做。

默认建议：**0.5 先做 WebDAV 同步 + 在线单页 EXE；0.6 做 Android；macOS/Linux/iOS 后置。**







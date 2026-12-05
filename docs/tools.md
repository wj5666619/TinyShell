# tools.json 工具列表

`tools.json` 可以放在 exe 同目录（也可以用 `--tools` 指定别的文件），也可以在首页直接管理卡片。它决定首页工作台里有哪些卡片、每张卡片点开是什么。

从 0.4.0 起，**界面里保存的卡片优先**：路径是 `%LOCALAPPDATA%\TinyShell\apps\<appId>\tools.json`。如果这个文件不存在，再读 exe 旁边的 `tools.json`，最后退回 exe 内置列表。用户工具库损坏时启动会写日志并回退到内置列表，避免应用打不开。

## 界面内管理（0.4.0）

- 顶栏「添加工具」打开表单：名称、在线/本地、链接或相对路径、说明、图标地址、颜色。
- 卡片右键「编辑卡片」可回填当前值；「删除卡片」只移除卡片，不清除该工具的 WebView2 数据。
- 保存前宿主会校验：名称非空且 ≤40 字，在线必须是 http/https，本地必须是网页目录内且文件存在的相对路径，说明 ≤160 字，颜色必须是 `#RRGGBB`。
- 保存时先写 `.tmp` 再替换本机工具库；成功后首页立即重绘。改名或改地址会关闭旧工具标签，避免继续用旧配置。
- 把所有卡片删完后，空状态会出现「恢复内置列表」（仅在未使用 `--tools` 时可用）。
- 网页通过 `window.tiny.saveTool / deleteTool / resetTools` 调用同一套逻辑。

## 结构

```json
{
  "title": "小壳工作台",
  "tools": [
    {
      "id": "caoliao",
      "name": "草料二维码",
      "description": "生成、解码、批量制作二维码",
      "url": "https://cli.im/",
      "color": "#4F9BFF",
      "partition": "caoliao"
    },
    {
      "id": "notes",
      "name": "便签",
      "description": "随手记，自动保存在本机",
      "path": "tools/notes/index.html",
      "icon": "icons/notes.png",
      "color": "#E8B84B",
      "partition": "notes"
    }
  ]
}
```

## 字段

| 字段 | 必填 | 说明 |
| --- | --- | --- |
| `id` | 是 | 工具标识，只保留字母、数字、`-`、`_`。重复的 id 会被跳过；`--open <id>` 用它定位 |
| `name` | 是 | 卡片与标签上的名字，空则用 id |
| `description` | 否 | 卡片第二行说明 |
| `url` | 二选一 | 在线工具地址，必须是 http/https，会自动规范化 |
| `path` | 二选一 | 本地页面，相对网页根目录，例如 `tools/notes/index.html`；不允许包含 `..` |
| `icon` | 否 | 图标文件，相对 `tools.json` 所在目录，找不到再试网页目录与 exe 目录；也接受 http(s) 图片地址。缺省用首字母色块 |
| `color` | 否 | 卡片主色（`#RRGGBB`），不写则按名字散列出稳定颜色 |
| `badge` | 否 | 卡片角标文案，默认「在线」或「本地」 |
| `partition` | 否 | Cookie / 缓存隔离档名。相同 partition 的工具共享登录状态；不写则用 id。只允许字母、数字、`-`、`_` |
| `devTools` | 否 | 为这个工具单独打开开发者工具（仍受 `--dev` 影响） |
| `zoom` | 否 | 这个工具的页面缩放，0.5–3.0 |
| `inject` | 否 | 给这个工具注入 CSS / JS，只影响本机这个 profile，见下节 |

注：`url` 和 `path` 同时写时以 `url` 为准，`path` 会被清空。

## 给单个工具注入 CSS / JS

在线站点不方便改，但可以在本机这一份里改：`inject.css` 追加样式，`inject.js` 追加脚本。它们只作用于这个工具的标签，不会上传、不影响别人，也不会写进站点的缓存。

```json
{
  "id": "photopea",
  "url": "https://www.photopea.com/",
  "inject": {
    "css": ".ad, .banner, #ad { display: none !important; }",
    "js": "document.title = 'Photopea';"
  }
}
```

| 字段 | 说明 |
| --- | --- |
| `css` | 追加到页面的一段 CSS，适合隐藏广告位、压暗亮色界面、加大字号 |
| `js` | 一段普通页面脚本，默认在 DOM 就绪后执行，`document`、`window` 都可直接用 |
| `runAt` | 默认 `ready`；写 `start` 表示文档创建时立刻执行，适合在站点脚本之前改全局对象 |

几条边界：

- 脚本直接内联执行，不经过 `eval`，不会因为站点禁止 eval 而失效；出错只会在控制台打一条 `[TinyShell] inject js failed`，不会白屏。
- 注入在每次页面加载时重新执行，刷新、跳转后依然有效。
- 少数站点有严格 CSP，会拒绝内联样式，这时 CSS 可能不生效，JS 仍会执行。
- 单条注入上限 256 KB，超出会被跳过并写日志。
- 注入在标签创建时注册：改完 `tools.json` 后需要关掉该标签再重新打开；「重新加载工具列表」只刷新首页卡片，不会给已开的标签补注入。

## 本地页面放在哪

`path` 相对网页根目录解析，查找顺序是：

1. `--app <目录>` 指定的目录
2. exe 旁边的 `app\` 目录
3. exe 内置的网页包（解压到 `%LOCALAPPDATA%\TinyShell\web\<hash>`）

所以自己加一个本地工具，最省事的做法是：

```
你的目录\
  TinyShell.exe
  tools.json
  app\
    tools\my-tool\index.html
```

然后在 `tools.json` 里写 `"path": "tools/my-tool/index.html"`。exe 旁边的 `app\` 会整体覆盖内置页面，改首页也一样。

## 会话与存储

- 每个工具（包括本地页面）在 `%LOCALAPPDATA%\TinyShell\apps\小壳\webview\` 下有一个独立 profile。
- 同一个 `partition` 的多个工具共享 Cookie：比如把草料和另一个自家站点写成同一个 partition，就能共享登录。
- 本地页面的 `localStorage` 也按 profile 隔离，删掉 `webview\` 会把它们一起清空。
- 想清空某个站点的登录状态，退出应用后删掉对应 profile 目录即可（目录名就是 partition）。

## 重新加载

改完 `tools.json` 不需要重启：

- 托盘右键 →「重新加载工具列表」，首页会立即刷新；优先读本机工具库，没有再读 `--tools` / exe 旁边的列表。
- 正在打开的工具标签保持原样；新加的卡片马上可用。
- 写错 JSON 时会弹窗指出错误，旧列表继续生效。
- 界面里保存后会自动刷新，不需要再点「重新加载」。

## 校验与常见错误

| 现象 | 原因 |
| --- | --- |
| 卡片没出现 | id 重复、url 不是 http/https、path 含 `..`、url 与 path 都为空 |
| 点开显示「页面不存在」 | `path` 指向的文件不在网页根目录里 |
| 点开一片空白 | 在线站点要求登录或被网络拦截，用 `--dev` 看控制台与日志 |
| 登录状态互相串 | 多个工具写了同一个 `partition`，或都没写但 id 相同 |

日志：`%LOCALAPPDATA%\TinyShell\apps\<appId>\logs\tiny-shell.log`，会记录每个被跳过的工具及原因。

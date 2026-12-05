# 工具包示例

这里是可以直接加载的 `tools.json` 示例。每个包只包含在线网页地址，不依赖小壳的内置网页目录。

## 使用方式

先退出正在运行的小壳，再用 `--tools` 指向包文件：

```powershell
.\TinyShell.exe --tools "D:\Apps\TinyShell\examples\tool-packs\office.json"
```

也可以在桌面快捷方式的“目标”后面追加：

```text
--tools "D:\Apps\TinyShell\examples\tool-packs\office.json"
```

启动后首页会直接显示这套卡片。之后在界面里增删改，会写入自己的用户工具库，不会回写示例包。

## 现有包

| 文件 | 内容 |
| --- | --- |
| `office.json` | 腾讯文档、飞书文档、ProcessOn、幕布 |
| `image.json` | TinyPNG、Photopea、remove.bg、Squoosh |
| `dev.json` | Excalidraw、JSON Crack、Regex101、CodePen |

## 自己做一个

复制任意文件，保留 `tools` 数组，改 `id`、`name`、`description`、`url`、`color`。规则：

- `id` 只能包含字母、数字、`_`、`-`，同一个包内不能重复
- `name` 最多 40 个字符，`description` 最多 160 个字符
- `url` 必须是 `http://` 或 `https://`
- `color` 必须是 `#RRGGBB`
- `partition` 决定登录状态隔离；同一个 `partition` 的卡片共享 Cookie，留空则按工具 id 自动生成

这些在线服务由第三方提供，登录、可用性和数据政策以各网站为准。

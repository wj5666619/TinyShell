# Windows 2.1.0 实测记录

> 日期：2026-12-10。环境：Windows（用户本机），隔离实例目录 + `portable.flag`，WebView2 通过 `--remote-debugging-port` 读取页面状态并截图。

## 构建

- 命令：`pwsh -NoProfile -ExecutionPolicy Bypass -File build.ps1`
- 产物：`dist/TinyShell.exe` 5,438,976 B（5.19 MB），内置网页包 3778.9 KB
- SHA-256：`8ce83bda7c3146e909b2ad2c4c250214fa42e72eef626b5a74ca34cbb51d7193`
- 打包：`docs/downloads/TinyShell-2.1.0.zip` 5,125,701 B，SHA-256 `1bad8410c02887663e2876cf68890276e0f3f52d113c36590e57ad8b7eda658c`
- 页脚显示 `v2.1.0`，顶栏新增「外观」按钮。

## 卡片级缩放

1. 新建卡片「示例站点」，页面缩放选 125%，展开「高级定制」写入 CSS `.ad-banner { display: none !important; }` 与 JS `document.documentElement.dataset.theme = "dark";`。
2. 保存后 toast 提示「已添加“示例站点”，重新打开卡片后按新设置生效」，卡片名称后出现「定制」角标。
3. `tools.json` 写入：

```json
{
  "id": "tool",
  "name": "示例站点",
  "url": "https://example.com/",
  "partition": "tool",
  "zoom": 1.25,
  "inject": {
    "css": ".ad-banner { display: none !important; }",
    "js": "document.documentElement.dataset.theme = \"dark\";",
    "runAt": "ready"
  }
}
```

4. 打开该卡片后，日志出现 `inject ready: tool (css 40 字符, js 48 字符, ready)`；在页面上下文读取到 `{"zoom":1.25,"theme":"dark","style":true}`，即 `devicePixelRatio` = 1.25、JS 注入生效、CSS 的 `<style data-tinyshell=inject>` 节点存在。

## 外观面板

- 打开「外观」，切到湖蓝 + 紧凑 + 减少动效后：`--accent` = `#4f9bff`，`body[data-density]` = `compact`，`body[data-motion]` = `off`；首页卡片高度下降到 62 px、说明行隐藏。
- 点「恢复默认」回到青绿 / 舒适 / 正常，刷新后仍保持默认。
- 选择写入本机 `localStorage`（键 `tinyshell.look`），不进入 `tools.json`，也不随 WebDAV 同步。

## 商店

- `app/store.json` 24 条，分类：图像 5、设计 5、开发 6、效率 4、AI 3、影音 1。
- 商店网格按 6 个分类筛选正常，安装后卡片数与「已在工作台」状态沿用 2.0 逻辑。

## 截图

- `docs/windows-2.1-home.png`：首页（v2.1.0，顶部「外观」入口）
- `docs/windows-2.1-appearance.png`：外观面板（默认青绿）
- `docs/windows-2.1-appearance-blue.png`：切到湖蓝 + 紧凑 + 减少动效
- `docs/windows-2.1-compact.png`：紧凑密度下的首页
- `docs/windows-2.1-custom.png`：卡片编辑器的缩放、注入时机与 CSS / JS 输入区

## 未覆盖

- 没有在真实站点上验证「隐藏广告位」的效果，只在 example.com 上确认样式节点注入成功。
- 注入与缩放在修改后需要重新打开卡片；未做热重载。
- Android 1.0.0、macOS / Linux 0.7.4、iOS 1.0 未同步本轮能力。
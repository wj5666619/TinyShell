use chrono::{DateTime, Duration, SecondsFormat, Utc};
use reqwest::blocking::Client;
use reqwest::header::{HeaderMap, HeaderValue, CONTENT_TYPE, ETAG, IF_MATCH};
use serde::{Deserialize, Serialize};
use serde_json::{json, Map, Value};
use sha2::{Digest, Sha256};
use std::collections::HashSet;
use std::fs;
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::str::FromStr;
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Arc, Mutex};
use std::time::Instant;
use tauri::menu::{Menu, MenuItem};
use tauri::tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent};
use tauri::{AppHandle, Manager, State, WebviewUrl, WebviewWindow, WebviewWindowBuilder};
use tauri_plugin_global_shortcut::{GlobalShortcutExt, Shortcut, ShortcutState};

const SEED_TOOLS: &str = include_str!("../../../tools.json");
const APP_VERSION: &str = "0.7.4";
const SCHEMA_VERSION: u32 = 2;
const UPDATE_URL: &str = "https://wj5666619.github.io/TinyShell/latest.json";
const KEYRING_SERVICE: &str = "tinyshell-sync";
const KEYRING_USER: &str = "webdav";
const SHOW_SHORTCUT: &str = "Ctrl+Shift+Alt+T";
const READABILITY_JS: &str = include_str!("../../../app/assets/Readability.js");
const READER_TOGGLE_JS: &str = include_str!("reader.js");
const TOOL_KEYS_SCRIPT: &str = r#"
(function () {
  if (window.__tinyToolKeys) return;
  window.__tinyToolKeys = true;
  document.addEventListener('keydown', function (event) {
    if (event.ctrlKey && event.altKey && event.key.toLowerCase() === 'r') {
      event.preventDefault();
      if (window.__TAURI__ && window.__TAURI__.core) {
        window.__TAURI__.core.invoke('tiny_call', { method: 'toggleReader', args: [] }).catch(function () {});
      }
    }
    if (event.ctrlKey && !event.altKey && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      if (window.__TAURI__ && window.__TAURI__.core) {
        window.__TAURI__.core.invoke('tiny_call', { method: 'commandPalette', args: [] }).catch(function () {});
      }
    }
  }, true);
})();
"#;

#[derive(Serialize, Deserialize, Clone)]
#[serde(rename_all = "camelCase")]
struct Tool {
    id: String,
    name: String,
    #[serde(default)]
    description: String,
    #[serde(default)]
    url: String,
    #[serde(default)]
    path: String,
    #[serde(default)]
    color: String,
    #[serde(default)]
    partition: String,
    #[serde(default)]
    updated_at: String,
    #[serde(default)]
    deleted: bool,
    #[serde(flatten)]
    extra: Map<String, Value>,
}

#[derive(Serialize, Deserialize, Clone, Default)]
#[serde(rename_all = "camelCase")]
struct SyncConfig {
    #[serde(default)]
    url: String,
    #[serde(default)]
    user_name: String,
    #[serde(default)]
    last_sync_at: String,
}

struct AppState {
    data_dir: PathBuf,
    tools: Mutex<Vec<Tool>>,
    sync: Mutex<SyncConfig>,
    readers: Mutex<HashSet<String>>,
    next_window: AtomicU64,
}

fn now_text() -> String {
    Utc::now().to_rfc3339_opts(SecondsFormat::Millis, true)
}

fn parse_time(value: &str) -> DateTime<Utc> {
    DateTime::parse_from_rfc3339(value)
        .map(|v| v.with_timezone(&Utc))
        .unwrap_or_else(|_| DateTime::<Utc>::from_timestamp(0, 0).unwrap())
}

fn path_of(state: &AppState, name: &str) -> PathBuf {
    state.data_dir.join(name)
}

fn open_windows_path(app: &AppHandle) -> Option<PathBuf> {
    app.path().app_data_dir().ok().map(|dir| dir.join("open-windows.json"))
}

fn load_open_windows(app: &AppHandle) -> Vec<String> {
    let Some(path) = open_windows_path(app) else { return Vec::new() };
    let Ok(text) = fs::read_to_string(path) else { return Vec::new() };
    serde_json::from_str::<Vec<String>>(&text).unwrap_or_default()
}

fn save_open_windows(app: &AppHandle, ids: &[String]) {
    let Some(path) = open_windows_path(app) else { return };
    let text = serde_json::to_string(ids).unwrap_or_else(|_| "[]".to_string());
    let _ = fs::write(path, text);
}

fn remember_open_window(app: &AppHandle, id: &str) {
    let mut ids = load_open_windows(app);
    if !ids.iter().any(|item| item == id) {
        ids.push(id.to_string());
        save_open_windows(app, &ids);
    }
}

fn forget_open_window(app: &AppHandle, id: &str) {
    let mut ids = load_open_windows(app);
    ids.retain(|item| item != id);
    save_open_windows(app, &ids);
}

fn show_main(app: &AppHandle) {
    if let Some(window) = app.get_webview_window("main") {
        let _ = window.show();
        let _ = window.unminimize();
        let _ = window.set_focus();
    }
}

fn open_tool_by_id(app: &AppHandle, id: &str) {
    if id.is_empty() {
        return;
    }
    let state = app.state::<Arc<AppState>>();
    if let Err(error) = open_tool_window(app, state.inner(), id) {
        eprintln!("打开工具失败：{error}");
    }
}

fn handle_cli_args(app: &AppHandle, args: &[String]) {
    show_main(app);
    if let Some(index) = args.iter().position(|arg| arg == "--open-tool") {
        if let Some(id) = args.get(index + 1) {
            open_tool_by_id(app, id);
        }
    }
}

fn restore_open_windows(app: &AppHandle) {
    for id in load_open_windows(app) {
        open_tool_by_id(app, &id);
    }
}

fn load_tools_file(path: &Path) -> Result<Vec<Tool>, String> {
    if !path.exists() {
        return Ok(seed_tools());
    }
    let text = fs::read_to_string(path).map_err(|e| format!("读取工具库失败：{e}"))?;
    let value: Value = serde_json::from_str(&text).map_err(|e| format!("工具库不是合法 JSON：{e}"))?;
    let list = value
        .get("tools")
        .and_then(Value::as_array)
        .ok_or_else(|| "工具库缺少 tools 数组".to_string())?;
    let mut tools = Vec::with_capacity(list.len());
    for item in list {
        tools.push(serde_json::from_value(item.clone()).map_err(|e| format!("工具卡片格式错误：{e}"))?);
    }
    Ok(tools)
}

fn seed_tools() -> Vec<Tool> {
    serde_json::from_str::<Value>(SEED_TOOLS)
        .ok()
        .and_then(|v| v.get("tools").and_then(Value::as_array).cloned())
        .map(|list| {
            list.into_iter()
                .filter_map(|item| serde_json::from_value(item).ok())
                .collect()
        })
        .unwrap_or_default()
}

fn write_tools_file(path: &Path, tools: &[Tool]) -> Result<(), String> {
    let body = json!({ "tools": tools });
    let text = serde_json::to_string_pretty(&body).map_err(|e| format!("序列化工具库失败：{e}"))?;
    let temp = path.with_extension("json.tmp");
    {
        let mut file = fs::File::create(&temp).map_err(|e| format!("创建临时文件失败：{e}"))?;
        file.write_all(text.as_bytes()).map_err(|e| format!("写入工具库失败：{e}"))?;
        file.sync_all().map_err(|e| format!("刷新工具库失败：{e}"))?;
    }
    if path.exists() {
        let backup = path.with_extension("json.bak");
        let _ = fs::copy(path, &backup);
        fs::remove_file(path).map_err(|e| format!("替换工具库失败：{e}"))?;
    }
    fs::rename(&temp, path).map_err(|e| format!("替换工具库失败：{e}"))?;
    Ok(())
}

fn view_of(tool: &Tool) -> Value {
    let kind = if !tool.url.trim().is_empty() { "online" } else { "local" };
    let location = if kind == "online" { tool.url.clone() } else { tool.path.clone() };
    let badge = tool
        .extra
        .get("badge")
        .and_then(Value::as_str)
        .unwrap_or(if kind == "online" { "在线" } else { "本地" });
    let icon = tool
        .extra
        .get("icon")
        .and_then(Value::as_str)
        .filter(|v| v.starts_with("http://") || v.starts_with("https://") || v.starts_with("data:"))
        .unwrap_or("");
    json!({
        "id": tool.id,
        "name": tool.name,
        "description": tool.description,
        "kind": kind,
        "location": location,
        "badge": badge,
        "colorValue": tool.color,
        "color": if tool.color.is_empty() { "#2dd4bf" } else { tool.color.as_str() },
        "icon": icon,
        "iconRaw": tool.extra.get("icon").and_then(Value::as_str).unwrap_or(""),
        "partition": tool.partition,
    })
}

fn active_views(tools: &[Tool]) -> Vec<Value> {
    tools.iter().filter(|t| !t.deleted).map(view_of).collect()
}

fn get_tool<'a>(tools: &'a [Tool], id: &str) -> Option<&'a Tool> {
    tools.iter().find(|t| t.id == id && !t.deleted)
}

fn sanitize_label(id: &str) -> String {
    id.chars()
        .map(|c| if c.is_ascii_alphanumeric() || c == '-' || c == '_' { c } else { '_' })
        .collect()
}

fn arg_string(args: &[Value], index: usize) -> String {
    args.get(index).and_then(Value::as_str).unwrap_or("").to_string()
}

fn valid_http(url: &str) -> bool {
    let value = url.trim();
    (value.starts_with("http://") || value.starts_with("https://"))
        && value.len() > 8
        && !value.contains(char::is_whitespace)
        && url::Url::parse(value).is_ok()
}

fn valid_local(path: &str) -> bool {
    let value = path.trim();
    value.starts_with("tools/")
        && value.ends_with(".html")
        && !value.contains("..")
        && !value.contains('\\')
        && !value.starts_with('/')
}

fn build_window(app: &AppHandle, label: String, url: WebviewUrl, title: String) -> Result<Value, String> {
    if let Some(window) = app.get_webview_window(&label) {
        let _ = window.unminimize();
        let _ = window.show();
        let _ = window.set_focus();
        return Ok(json!({ "existing": true }));
    }
    WebviewWindowBuilder::new(app, &label, url)
        .title(title)
        .inner_size(1100.0, 760.0)
        .min_inner_size(720.0, 480.0)
        .initialization_script(TOOL_KEYS_SCRIPT)
        .build()
        .map_err(|e| format!("打开工具窗口失败：{e}"))?;
    Ok(json!({ "existing": false }))
}

fn open_tool_window(app: &AppHandle, state: &AppState, id: &str) -> Result<Value, String> {
    let tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
    let tool = get_tool(&tools, id).ok_or_else(|| "找不到这张工具卡片".to_string())?;
    let label = format!("tool-{}", sanitize_label(&tool.id));
    let title = tool.name.clone();
    let url = if !tool.url.trim().is_empty() {
        let parsed = url::Url::parse(tool.url.trim()).map_err(|e| format!("工具网址无效：{e}"))?;
        WebviewUrl::External(parsed)
    } else if valid_local(&tool.path) {
        WebviewUrl::App(PathBuf::from(tool.path.trim()))
    } else {
        return Err("工具地址无效".to_string());
    };
    let result = build_window(app, label, url, title)?;
    remember_open_window(app, &tool.id);
    Ok(result)
}

fn open_url_window(app: &AppHandle, state: &AppState, url: &str, title: &str) -> Result<Value, String> {
    if !valid_http(url) {
        return Err("只支持 http:// 或 https:// 网址".to_string());
    }
    let seq = state.next_window.fetch_add(1, Ordering::Relaxed);
    let parsed = url::Url::parse(url.trim()).map_err(|e| format!("网址无效：{e}"))?;
    let label = format!("url-{seq}");
    let title = if title.trim().is_empty() { "网页工具".to_string() } else { title.trim().to_string() };
    build_window(app, label, WebviewUrl::External(parsed), title)
}

fn save_sync_config_file(path: &Path, config: &SyncConfig) -> Result<(), String> {
    let text = serde_json::to_string_pretty(config).map_err(|e| format!("序列化同步配置失败：{e}"))?;
    fs::write(path, text).map_err(|e| format!("写入同步配置失败：{e}"))
}

fn get_password() -> Result<String, String> {
    keyring::Entry::new(KEYRING_SERVICE, KEYRING_USER)
        .map_err(|e| format!("系统密钥库不可用：{e}"))?
        .get_password()
        .map_err(|e| format!("读取同步密码失败：{e}"))
}

fn set_password(password: &str) -> Result<(), String> {
    keyring::Entry::new(KEYRING_SERVICE, KEYRING_USER)
        .map_err(|e| format!("系统密钥库不可用：{e}"))?
        .set_password(password)
        .map_err(|e| format!("保存同步密码失败：{e}"))
}

fn merge_tools(local: &[Tool], remote: &[Tool]) -> Vec<Tool> {
    let mut result: Vec<Tool> = local.to_vec();
    for remote_tool in remote {
        match result.iter_mut().find(|t| t.id == remote_tool.id) {
            Some(local_tool) => {
                if parse_time(&remote_tool.updated_at) > parse_time(&local_tool.updated_at) {
                    *local_tool = remote_tool.clone();
                }
            }
            None => result.push(remote_tool.clone()),
        }
    }
    // 删除墓碑保留 30 天，避免另一端把已删卡片又合并回来。
    let cutoff = Utc::now() - Duration::days(30);
    result.retain(|t| !(t.deleted && parse_time(&t.updated_at) < cutoff));
    result
}

fn remote_get(client: &Client, config: &SyncConfig, password: &str) -> Result<(Option<String>, Option<String>), String> {
    let response = client
        .get(&config.url)
        .basic_auth(&config.user_name, Some(password))
        .send()
        .map_err(|e| format!("访问 WebDAV 失败：{e}"))?;
    if response.status().as_u16() == 404 {
        return Ok((None, None));
    }
    if !response.status().is_success() {
        return Err(format!("WebDAV 返回 HTTP {}", response.status()));
    }
    let etag = response
        .headers()
        .get(ETAG)
        .and_then(|v| v.to_str().ok())
        .map(str::to_string);
    let body = response.text().map_err(|e| format!("读取远端配置失败：{e}"))?;
    Ok((Some(body), etag))
}

fn remote_put(
    client: &Client,
    config: &SyncConfig,
    password: &str,
    body: &str,
    etag: Option<&str>,
) -> Result<u16, String> {
    let mut headers = HeaderMap::new();
    headers.insert(CONTENT_TYPE, HeaderValue::from_static("application/json"));
    if let Some(value) = etag {
        if let Ok(header) = HeaderValue::from_str(value) {
            headers.insert(IF_MATCH, header);
        }
    }
    let response = client
        .put(&config.url)
        .basic_auth(&config.user_name, Some(password))
        .headers(headers)
        .body(body.to_string())
        .send()
        .map_err(|e| format!("写入 WebDAV 失败：{e}"))?;
    Ok(response.status().as_u16())
}

fn do_sync(state: &AppState) -> Result<Value, String> {
    let config = state.sync.lock().map_err(|_| "同步配置被占用".to_string())?.clone();
    if !valid_http(&config.url) {
        return Err("请先填写有效的 WebDAV 地址".to_string());
    }
    if config.user_name.trim().is_empty() {
        return Err("请先填写 WebDAV 用户名".to_string());
    }
    let password = get_password()?;
    let client = Client::builder()
        .timeout(std::time::Duration::from_secs(30))
        .user_agent(format!("TinyShell/{APP_VERSION}"))
        .build()
        .map_err(|e| format!("创建网络客户端失败：{e}"))?;

    let local = state.tools.lock().map_err(|_| "工具库被占用".to_string())?.clone();
    let mut remote_tools: Vec<Tool> = Vec::new();
    let mut last_error = String::new();

    for _attempt in 0..3 {
        let (body, etag) = remote_get(&client, &config, &password)?;
        remote_tools = match body {
            Some(text) if !text.trim().is_empty() => {
                let value: Value = serde_json::from_str(&text).map_err(|e| format!("远端配置不是合法 JSON：{e}"))?;
                let list = value.get("tools").and_then(Value::as_array).cloned().unwrap_or_default();
                list.into_iter()
                    .filter_map(|item| serde_json::from_value(item).ok())
                    .collect()
            }
            _ => Vec::new(),
        };

        let merged = merge_tools(&local, &remote_tools);
        let body = json!({
            "schema": SCHEMA_VERSION,
            "updatedAt": now_text(),
            "tools": merged,
        });
        let text = serde_json::to_string(&body).map_err(|e| format!("序列化同步包失败：{e}"))?;
        let status = remote_put(&client, &config, &password, &text, etag.as_deref())?;
        if status == 412 {
            last_error = "远端已被其他设备修改，正在重试".to_string();
            continue;
        }
        if !(200..300).contains(&status) {
            return Err(format!("WebDAV 写入返回 HTTP {status}"));
        }

        let before = active_views(&local);
        let after = active_views(&merged);
        let added = after.iter().filter(|v| {
            let id = v.get("id").and_then(Value::as_str).unwrap_or("");
            !before.iter().any(|old| old.get("id").and_then(Value::as_str) == Some(id))
        }).count();
        let deleted = before.iter().filter(|v| {
            let id = v.get("id").and_then(Value::as_str).unwrap_or("");
            !after.iter().any(|new| new.get("id").and_then(Value::as_str) == Some(id))
        }).count();
        let updated = after.len().saturating_sub(added);
        let mut state_tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
        *state_tools = merged.clone();
        drop(state_tools);
        write_tools_file(&path_of(state, "tools.json"), &merged)?;
        let mut sync = state.sync.lock().map_err(|_| "同步配置被占用".to_string())?;
        sync.last_sync_at = now_text();
        save_sync_config_file(&path_of(state, "sync-config.json"), &sync)?;
        return Ok(json!({
            "added": added,
            "updated": updated,
            "deleted": deleted,
            "total": after.len(),
            "lastSyncAt": sync.last_sync_at,
        }));
    }

    let _ = remote_tools;
    Err(format!("同步失败：{last_error}"))
}

fn update_platform_key() -> Option<&'static str> {
    match std::env::consts::OS {
        "windows" => Some("windows-tauri-x64"),
        "macos" => {
            if std::env::consts::ARCH == "aarch64" {
                Some("macos-arm64")
            } else {
                Some("macos-x64")
            }
        }
        "linux" => {
            if std::env::consts::ARCH == "aarch64" {
                Some("linux-arm64")
            } else {
                Some("linux-x64")
            }
        }
        _ => None,
    }
}

fn valid_sha256(value: &str) -> bool {
    value.len() == 64 && value.bytes().all(|b| b.is_ascii_hexdigit() && !b.is_ascii_uppercase())
}

fn version_newer(candidate: &str, current: &str) -> bool {
    let left: Vec<u64> = candidate
        .trim_start_matches('v')
        .split('-')
        .next()
        .unwrap_or("")
        .split('.')
        .map(|part| part.parse::<u64>().unwrap_or(0))
        .collect();
    let right: Vec<u64> = current
        .trim_start_matches('v')
        .split('-')
        .next()
        .unwrap_or("")
        .split('.')
        .map(|part| part.parse::<u64>().unwrap_or(0))
        .collect();
    for i in 0..left.len().max(right.len()) {
        let l = left.get(i).copied().unwrap_or(0);
        let r = right.get(i).copied().unwrap_or(0);
        if l != r {
            return l > r;
        }
    }
    false
}

fn parse_update_manifest(root: &Value, key: &str, current: &str) -> Result<Value, String> {
    let platform = root.get("platforms").and_then(|v| v.get(key));
    let source = match root.get("platforms") {
        Some(_) => match platform {
            Some(value) => value,
            None => {
                return Ok(json!({
                    "available": false,
                    "version": current,
                    "platform": key,
                    "message": "当前平台暂时没有可用的更新资产",
                }))
            }
        },
        None => root,
    };

    let version = source.get("version").and_then(Value::as_str).unwrap_or("").trim();
    let url = source.get("url").and_then(Value::as_str).unwrap_or("").trim();
    let sha = source.get("sha256").and_then(Value::as_str).unwrap_or("").trim();
    let size = source.get("size").and_then(Value::as_u64).unwrap_or(0);
    let notes = source.get("notes").and_then(Value::as_str).unwrap_or("");
    if version.is_empty() || url.is_empty() {
        return Err("更新清单缺少版本号或下载地址".to_string());
    }
    if !secure_update_url(url) {
        return Err("更新地址必须是 https".to_string());
    }
    if !valid_sha256(sha) {
        return Err("更新清单 SHA-256 格式不正确".to_string());
    }
    if size == 0 {
        return Err("更新清单文件大小无效".to_string());
    }
    if !version_newer(version, current) {
        return Ok(json!({
            "available": false,
            "version": current,
            "remoteVersion": version,
            "platform": key,
            "message": "已是最新版本",
        }));
    }
    Ok(json!({
        "available": true,
        "version": version,
        "currentVersion": current,
        "url": url,
        "sha256": sha,
        "size": size,
        "notes": notes,
        "platform": key,
        "message": format!("发现新版本 {version}，当前桌面版打开下载页手动安装。"),
    }))
}

fn update_url() -> String {
    #[cfg(debug_assertions)]
    if let Ok(value) = std::env::var("TINYSHELL_UPDATE_URL") {
        if valid_http(&value) {
            return value;
        }
    }
    UPDATE_URL.to_string()
}

fn check_update() -> Result<Value, String> {
    let key = update_platform_key().ok_or_else(|| "当前平台不在统一清单支持范围内".to_string())?;
    let client = Client::builder()
        .timeout(std::time::Duration::from_secs(20))
        .user_agent(format!("TinyShell-Desktop/{APP_VERSION}"))
        .build()
        .map_err(|e| format!("创建更新检查客户端失败：{e}"))?;
    let response = client
        .get(update_url())
        .send()
        .map_err(|e| format!("读取更新清单失败：{e}"))?;
    if !response.status().is_success() {
        return Err(format!("更新清单 HTTP {}", response.status()));
    }
    let root: Value = response
        .json()
        .map_err(|e| format!("更新清单不是合法 JSON：{e}"))?;
    parse_update_manifest(&root, key, APP_VERSION)
}

fn update_file_name(url: &str, pid: u32) -> Result<String, String> {
    let parsed = url::Url::parse(url).map_err(|e| format!("更新地址无效：{e}"))?;
    let remote = parsed
        .path_segments()
        .and_then(|mut segments| segments.next_back())
        .unwrap_or("update.bin");
    let ext = Path::new(remote)
        .extension()
        .and_then(|v| v.to_str())
        .unwrap_or("bin")
        .chars()
        .filter(|c| c.is_ascii_alphanumeric())
        .take(10)
        .collect::<String>();
    let ext = if ext.is_empty() { "bin".to_string() } else { ext };
    Ok(format!("tinyshell-update-{pid}.{ext}"))
}

fn secure_update_url(url: &str) -> bool {
    url.starts_with("https://") || (cfg!(debug_assertions) && url.starts_with("http://"))
}

fn download_update(info: &Value) -> Result<PathBuf, String> {
    let url = info.get("url").and_then(Value::as_str).unwrap_or("").trim();
    let sha = info.get("sha256").and_then(Value::as_str).unwrap_or("").trim();
    let size = info.get("size").and_then(Value::as_u64).unwrap_or(0);
    if !secure_update_url(url) {
        return Err("更新地址必须是 https".to_string());
    }
    if !valid_sha256(sha) {
        return Err("更新清单 SHA-256 格式不正确".to_string());
    }
    if size == 0 || size > 256 * 1024 * 1024 {
        return Err("更新文件大小超出允许范围".to_string());
    }
    let file_name = update_file_name(url, std::process::id())?;
    let dir = std::env::temp_dir().join("tinyshell-updates");
    fs::create_dir_all(&dir).map_err(|e| format!("创建更新目录失败：{e}"))?;
    let path = dir.join(file_name);
    let _ = fs::remove_file(&path);

    let client = Client::builder()
        .timeout(std::time::Duration::from_secs(300))
        .user_agent(format!("TinyShell-Desktop/{APP_VERSION}"))
        .build()
        .map_err(|e| format!("创建下载客户端失败：{e}"))?;
    let mut response = client
        .get(url)
        .send()
        .map_err(|e| format!("下载更新失败：{e}"))?;
    if !response.status().is_success() {
        return Err(format!("下载更新 HTTP {}", response.status()));
    }
    if let Some(length) = response.content_length() {
        if length != size {
            return Err(format!("更新文件大小不一致：清单 {size}，服务器 {length}"));
        }
    }

    let mut file = fs::File::create(&path).map_err(|e| format!("创建更新文件失败：{e}"))?;
    let mut hasher = Sha256::new();
    let mut total = 0u64;
    let mut buf = [0u8; 64 * 1024];
    loop {
        let n = response
            .read(&mut buf)
            .map_err(|e| format!("读取更新文件失败：{e}"))?;
        if n == 0 {
            break;
        }
        total += n as u64;
        if total > 256 * 1024 * 1024 {
            drop(file);
            let _ = fs::remove_file(&path);
            return Err("更新文件超过 256 MB，已拒绝".to_string());
        }
        hasher.update(&buf[..n]);
        file.write_all(&buf[..n])
            .map_err(|e| format!("写入更新文件失败：{e}"))?;
    }
    drop(file);

    if total != size {
        let _ = fs::remove_file(&path);
        return Err(format!("更新文件大小校验失败：清单 {size}，实际 {total}"));
    }
    let actual = format!("{:x}", hasher.finalize());
    if actual != sha {
        let _ = fs::remove_file(&path);
        return Err("更新文件 SHA-256 校验失败".to_string());
    }
    Ok(path)
}

fn writable_directory(target: &Path) -> Result<(), String> {
    let dir = target.parent().ok_or_else(|| "找不到程序所在目录".to_string())?;
    let probe = dir.join(format!(".tinyshell-write-test-{}", std::process::id()));
    let result = fs::OpenOptions::new()
        .create(true)
        .write(true)
        .truncate(true)
        .open(&probe);
    let _ = fs::remove_file(&probe);
    result
        .map(|_| ())
        .map_err(|e| format!("程序目录不可写，无法自动替换：{e}"))
}

#[cfg(target_os = "windows")]
fn windows_apply_script(download: &Path, target: &Path, restart: bool) -> String {
    let start_line = if restart {
        format!("start \"\" \"{}\"\r\n", target.display())
    } else {
        String::new()
    };
    format!(
        "@echo off\r\nsetlocal\r\nping -n 3 -w 1000 127.0.0.1 >nul\r\nset tries=0\r\n:retry\r\ncopy /Y \"{}\" \"{}\" >nul 2>&1\r\nif not errorlevel 1 goto done\r\nset /a tries+=1\r\nif %tries% GEQ 30 goto fail\r\nping -n 2 -w 1000 127.0.0.1 >nul\r\ngoto retry\r\n:done\r\n{}exit /b 0\r\n:fail\r\nexit /b 1\r\n",
        download.display(),
        target.display(),
        start_line
    )
}

#[cfg(target_os = "windows")]
fn install_platform(download: &Path) -> Result<Value, String> {
    use std::os::windows::process::CommandExt;

    let target = std::env::current_exe().map_err(|e| format!("找不到当前程序：{e}"))?;
    writable_directory(&target)?;
    let helper = std::env::temp_dir().join(format!("tinyshell-apply-{}.cmd", std::process::id()));
    let script = windows_apply_script(download, &target, true);
    fs::write(&helper, script).map_err(|e| format!("写入更新脚本失败：{e}"))?;
    std::process::Command::new("cmd")
        .arg("/C")
        .arg(&helper)
        .creation_flags(0x08000000)
        .spawn()
        .map_err(|e| format!("启动更新脚本失败：{e}"))?;
    Ok(json!({
        "staged": true,
        "restarting": true,
        "message": "更新已下载并校验，正在重启替换程序。",
    }))
}

#[cfg(target_os = "linux")]
fn install_platform(download: &Path) -> Result<Value, String> {
    let target = std::env::var_os("APPIMAGE")
        .map(PathBuf::from)
        .or_else(|| std::env::current_exe().ok())
        .ok_or_else(|| "找不到当前程序".to_string())?;
    if std::env::var_os("APPIMAGE").is_none() {
        open::that(download).map_err(|e| format!("打开更新包失败：{e}"))?;
        return Ok(json!({
            "opened": true,
            "manual": true,
            "message": "已下载并校验更新包，当前不是 AppImage，请按发行版方式安装。",
        }));
    }
    writable_directory(&target)?;
    let helper = std::env::temp_dir().join(format!("tinyshell-apply-{}.sh", std::process::id()));
    let script = "#!/bin/sh\nsleep 2\nfor i in $(seq 1 30); do\n  if cp \"$1\" \"$2.new\" 2>/dev/null; then\n    chmod +x \"$2.new\"\n    if mv -f \"$2.new\" \"$2\" 2>/dev/null; then\n      \"$2\" >/dev/null 2>&1 &\n      break\n    fi\n  fi\n  sleep 1\ndone\nrm -f \"$0\" \"$2.new\"\n";
    fs::write(&helper, script).map_err(|e| format!("写入更新脚本失败：{e}"))?;
    std::process::Command::new("sh")
        .arg(&helper)
        .arg(download)
        .arg(&target)
        .spawn()
        .map_err(|e| format!("启动更新脚本失败：{e}"))?;
    Ok(json!({
        "staged": true,
        "restarting": true,
        "message": "更新已下载并校验，正在重启替换 AppImage。",
    }))
}

#[cfg(target_os = "macos")]
fn install_platform(download: &Path) -> Result<Value, String> {
    open::that(download).map_err(|e| format!("打开 DMG 失败：{e}"))?;
    Ok(json!({
        "opened": true,
        "manual": true,
        "message": "已下载并校验 DMG，请把应用拖入「应用程序」完成安装。",
    }))
}

#[cfg(not(any(target_os = "windows", target_os = "linux", target_os = "macos")))]
fn install_platform(_download: &Path) -> Result<Value, String> {
    Err("当前平台不支持自动更新".to_string())
}

fn install_update(info: &Value) -> Result<Value, String> {
    let path = download_update(info)?;
    install_platform(&path)
}

fn is_local_window(webview: &WebviewWindow) -> bool {
    let Ok(url) = webview.url() else { return false };
    if matches!(url.scheme(), "tauri" | "asset") {
        return true;
    }
    // Tauri 2 的生产资源域名是 tauri.localhost；dev 模式下才允许 localhost。
    url.host_str() == Some("tauri.localhost")
        || (cfg!(debug_assertions) && url.host_str() == Some("localhost"))
}

fn trim_error(message: &str) -> String {
    let text = message.trim();
    if text.chars().count() <= 120 {
        text.to_string()
    } else {
        format!("{}…", text.chars().take(120).collect::<String>())
    }
}

fn probe_tool(client: &Client, id: &str, url: &str) -> Value {
    let started = Instant::now();
    let mut response = client.head(url).send();
    if let Ok(ref r) = response {
        if matches!(
            r.status().as_u16(),
            403 | 405 | 501
        ) {
            response = client.get(url).send();
        }
    }

    match response {
        Ok(r) => {
            let code = r.status().as_u16();
            let state = if (200..400).contains(&code) {
                "ok"
            } else if code == 401 || code == 403 {
                "auth"
            } else {
                "down"
            };
            json!({
                "id": id,
                "status": state,
                "code": code,
                "ms": started.elapsed().as_millis() as i64,
                "error": if state == "down" { r.status().canonical_reason().unwrap_or("") } else { "" }
            })
        }
        Err(error) => json!({
            "id": id,
            "status": "down",
            "code": 0,
            "ms": started.elapsed().as_millis() as i64,
            "error": trim_error(&error.to_string())
        }),
    }
}

fn check_tool_statuses(tools: Vec<(String, String)>) -> Vec<Value> {
    let Ok(client) = Client::builder()
        .timeout(std::time::Duration::from_secs(10))
        .user_agent(format!("TinyShell-Desktop/{APP_VERSION}"))
        .build()
    else {
        return tools
            .into_iter()
            .map(|(id, _)| json!({ "id": id, "status": "down", "code": 0, "ms": 0, "error": "无法创建网络客户端" }))
            .collect();
    };

    let mut rows = Vec::new();
    std::thread::scope(|scope| {
        let mut handles = Vec::new();
        for (id, url) in tools {
            let client = client.clone();
            handles.push(scope.spawn(move || probe_tool(&client, &id, &url)));
        }
        for handle in handles {
            match handle.join() {
                Ok(row) => rows.push(row),
                Err(_) => rows.push(json!({ "id": "", "status": "down", "code": 0, "ms": 0, "error": "状态检查线程失败" })),
            }
        }
    });
    rows
}

fn toggle_reader(webview: &WebviewWindow, state: &AppState) -> Result<Value, String> {
    let label = webview.label().to_string();
    if !label.starts_with("tool-") {
        return Err("阅读模式只适用于在线工具窗口".to_string());
    }
    let Ok(url) = webview.url() else {
        return Err("当前工具窗口还没有准备好".to_string());
    };
    if !matches!(url.scheme(), "http" | "https") {
        return Err("阅读模式只适用于在线工具".to_string());
    }

    let mut readers = state.readers.lock().map_err(|_| "阅读模式状态被占用".to_string())?;
    if readers.remove(&label) {
        webview.reload().map_err(|e| format!("退出阅读模式失败：{e}"))?;
        return Ok(json!({ "on": false }));
    }
    let script = format!("{READABILITY_JS}\n{READER_TOGGLE_JS}");
    webview.eval(script).map_err(|e| format!("进入阅读模式失败：{e}"))?;
    readers.insert(label);
    Ok(json!({ "on": true }))
}

fn command_palette(app: &AppHandle) -> Result<Value, String> {
    show_main(app);
    let main = app.get_webview_window("main").ok_or_else(|| "工作台窗口还没有准备好".to_string())?;
    main.eval("if (window.tinyPalette) window.tinyPalette.open();")
        .map_err(|e| format!("打开命令面板失败：{e}"))?;
    Ok(json!(true))
}

fn create_shortcut(state: &AppState, id: &str) -> Result<Value, String> {
    let tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
    let tool = get_tool(&tools, id).ok_or_else(|| "找不到这张工具卡片".to_string())?;
    let exe = std::env::current_exe().map_err(|e| format!("无法定位小壳程序：{e}"))?;
    let home = std::env::var("HOME").map_err(|_| "无法定位用户主目录".to_string())?;
    let safe_name: String = tool
        .name
        .chars()
        .map(|c| if c.is_whitespace() || c == '/' || c == '\\' { '_' } else { c })
        .collect();
    #[cfg(target_os = "linux")]
    {
        let desktop = PathBuf::from(&home).join("Desktop");
        fs::create_dir_all(&desktop).map_err(|e| format!("创建桌面目录失败：{e}"))?;
        let path = desktop.join(format!("小壳 - {safe_name}.desktop"));
        let body = format!(
            "[Desktop Entry]\nType=Application\nName=小壳 · {}\nComment={}\nExec=\"{}\" --open-tool \"{}\"\nTerminal=false\nCategories=Utility;\n",
            tool.name,
            tool.description.replace('\n', " "),
            exe.display(),
            tool.id
        );
        fs::write(&path, body).map_err(|e| format!("写入快捷方式失败：{e}"))?;
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            let _ = fs::set_permissions(&path, fs::Permissions::from_mode(0o755));
        }
        return Ok(json!({ "path": path.display().to_string(), "created": true }));
    }
    #[cfg(target_os = "macos")]
    {
        let desktop = PathBuf::from(&home).join("Desktop");
        fs::create_dir_all(&desktop).map_err(|e| format!("创建桌面目录失败：{e}"))?;
        let path = desktop.join(format!("小壳 - {safe_name}.command"));
        let body = format!("#!/bin/sh\nexec \"{}\" --open-tool \"{}\"\n", exe.display(), tool.id);
        fs::write(&path, body).map_err(|e| format!("写入快捷方式失败：{e}"))?;
        use std::os::unix::fs::PermissionsExt;
        fs::set_permissions(&path, fs::Permissions::from_mode(0o755))
            .map_err(|e| format!("设置快捷方式权限失败：{e}"))?;
        return Ok(json!({ "path": path.display().to_string(), "created": true }));
    }
    #[cfg(not(any(target_os = "linux", target_os = "macos")))]
    {
        let _ = (exe, home, safe_name);
        Err("当前平台暂不支持桌面快捷方式".to_string())
    }
}

#[tauri::command]
async fn tiny_call(
    app: AppHandle,
    state: State<'_, Arc<AppState>>,
    webview: WebviewWindow,
    method: String,
    args: Vec<Value>,
) -> Result<Value, String> {
    let label = webview.label().to_string();
    let tool_reader_call = label.starts_with("tool-")
        && matches!(method.as_str(), "toggleReader" | "commandPalette");
    if !is_local_window(&webview) && !tool_reader_call {
        return Err("外部网页不能调用小壳桌面接口".to_string());
    }
    let state_arc = Arc::clone(&state);
    match method.as_str() {
        "checkTools" => {
            let requested: HashSet<String> = args
                .first()
                .and_then(Value::as_array)
                .map(|items| items.iter().filter_map(Value::as_str).map(str::to_string).collect())
                .unwrap_or_default();
            let tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
            let targets: Vec<(String, String)> = tools
                .iter()
                .filter(|tool| !tool.deleted && !tool.url.trim().is_empty())
                .filter(|tool| requested.is_empty() || requested.contains(&tool.id))
                .map(|tool| (tool.id.clone(), tool.url.clone()))
                .collect();
            drop(tools);
            Ok(Value::Array(check_tool_statuses(targets)))
        }
        "toggleReader" => toggle_reader(&webview, &state),
        "commandPalette" => command_palette(&app),
        "getVersion" => Ok(json!(APP_VERSION)),
        "getConfig" => Ok(json!({
            "version": APP_VERSION,
            "canResetTools": true,
            "autoUpdate": false,
            "platform": std::env::consts::OS,
        })),
        "listTools" => {
            let tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
            Ok(Value::Array(active_views(&tools)))
        }
        "saveTool" => {
            let input = args.first().cloned().unwrap_or(Value::Null);
            let obj = input.as_object().ok_or_else(|| "卡片数据格式错误".to_string())?;
            let name = obj.get("name").and_then(Value::as_str).unwrap_or("").trim().to_string();
            if name.is_empty() || name.chars().count() > 40 {
                return Err("名称不能为空，且不能超过 40 个字符".to_string());
            }
            let description = obj.get("description").and_then(Value::as_str).unwrap_or("").trim().to_string();
            if description.chars().count() > 160 {
                return Err("说明不能超过 160 个字符".to_string());
            }
            let kind = obj.get("kind").and_then(Value::as_str).unwrap_or("online");
            let location = obj.get("location").and_then(Value::as_str).unwrap_or("").trim().to_string();
            if kind == "online" && !valid_http(&location) {
                return Err("在线工具地址必须是 http:// 或 https://".to_string());
            }
            if kind == "local" && !valid_local(&location) {
                return Err("本地页面必须以 tools/ 开头、.html 结尾".to_string());
            }
            let color = obj.get("color").and_then(Value::as_str).unwrap_or("").trim().to_string();
            if !color.is_empty() && !(color.len() == 7 && color.starts_with('#') && color[1..].chars().all(|c| c.is_ascii_hexdigit())) {
                return Err("颜色必须是 #RRGGBB 格式".to_string());
            }
            let icon = obj.get("icon").and_then(Value::as_str).unwrap_or("").trim().to_string();
            let input_id = obj.get("id").and_then(Value::as_str).unwrap_or("").trim().to_string();
            let mut tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
            let existing_index = if input_id.is_empty() { None } else { tools.iter().position(|t| t.id == input_id) };
            let created = existing_index.is_none();
            let id = if created {
                format!("tool-{}", Utc::now().timestamp_millis())
            } else {
                input_id.clone()
            };
            let mut extra = existing_index
                .map(|i| tools[i].extra.clone())
                .unwrap_or_default();
            if icon.is_empty() { extra.remove("icon"); } else { extra.insert("icon".to_string(), json!(icon)); }
            let tool = Tool {
                id: id.clone(),
                name,
                description,
                url: if kind == "online" { location.clone() } else { String::new() },
                path: if kind == "local" { location } else { String::new() },
                color: if color.is_empty() { "#2dd4bf".to_string() } else { color },
                partition: existing_index
                    .map(|i| tools[i].partition.clone())
                    .filter(|v| !v.is_empty())
                    .unwrap_or_else(|| id.clone()),
                updated_at: now_text(),
                deleted: false,
                extra,
            };
            if let Some(i) = existing_index { tools[i] = tool; } else { tools.push(tool); }
            write_tools_file(&path_of(&state, "tools.json"), &tools)?;
            Ok(json!({ "id": id, "created": created, "tools": active_views(&tools) }))
        }
        "deleteTool" => {
            let id = arg_string(&args, 0);
            let mut tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
            if let Some(tool) = tools.iter_mut().find(|t| t.id == id) {
                tool.deleted = true;
                tool.updated_at = now_text();
            } else {
                return Err("找不到这张工具卡片".to_string());
            }
            write_tools_file(&path_of(&state, "tools.json"), &tools)?;
            Ok(json!({ "tools": active_views(&tools) }))
        }
        "resetTools" => {
            let mut tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
            *tools = seed_tools();
            let now = now_text();
            for tool in tools.iter_mut() {
                tool.updated_at = now.clone();
                tool.deleted = false;
            }
            write_tools_file(&path_of(&state, "tools.json"), &tools)?;
            Ok(json!({ "tools": active_views(&tools) }))
        }
        "openTool" => {
            let id = arg_string(&args, 0);
            open_tool_window(&app, &state, &id)
        }
        "openUrl" => {
            let url = arg_string(&args, 0);
            let title = arg_string(&args, 1);
            open_url_window(&app, &state, &url, &title)
        }
        "openUrlDialog" => {
            if let Some(value) = tinyfiledialogs::input_box("打开网页", "输入 http:// 或 https:// 网址", "") {
                open_url_window(&app, &state, value.trim(), "")
            } else {
                Ok(json!({ "canceled": true }))
            }
        }
        "openExternal" => {
            let url = arg_string(&args, 0);
            if !valid_http(&url) && !url.starts_with("mailto:") {
                return Err("只允许打开 http/https/mailto 链接".to_string());
            }
            open::that(url).map_err(|e| format!("打开系统浏览器失败：{e}"))?;
            Ok(json!(true))
        }
        "getTool" => {
            let label = webview.label();
            if label == "main" {
                return Ok(json!({ "kind": "home" }));
            }
            if let Some(id) = label.strip_prefix("tool-") {
                let tools = state.tools.lock().map_err(|_| "工具库被占用".to_string())?;
                let mut view = tools.iter().find(|t| sanitize_label(&t.id) == id).map(view_of).unwrap_or(Value::Null);
                if let Some(obj) = view.as_object_mut() {
                    obj.insert("label".to_string(), json!(label));
                }
                return Ok(view);
            }
            Ok(Value::Null)
        }
        "createShortcut" => {
            let id = arg_string(&args, 0);
            create_shortcut(&state, &id)
        }
        "exportExe" => Err("单页 EXE 导出目前仅 Windows 版支持；macOS / Linux 可建桌面快捷方式".to_string()),
        "checkUpdate" => {
            tauri::async_runtime::spawn_blocking(check_update)
                .await
                .map_err(|e| format!("更新检查线程失败：{e}"))?
        }
        "installUpdate" => {
            let info = args.first().cloned().unwrap_or(Value::Null);
            tauri::async_runtime::spawn_blocking(move || install_update(&info))
                .await
                .map_err(|e| format!("更新下载线程失败：{e}"))?
        }
        "getSyncConfig" => {
            let config = state.sync.lock().map_err(|_| "同步配置被占用".to_string())?;
            Ok(json!({
                "url": config.url,
                "userName": config.user_name,
                "hasPassword": get_password().is_ok(),
                "lastSyncAt": config.last_sync_at,
            }))
        }
        "saveSyncConfig" => {
            let url = arg_string(&args, 0).trim().to_string();
            let user_name = arg_string(&args, 1).trim().to_string();
            let password = arg_string(&args, 2);
            if !valid_http(&url) {
                return Err("WebDAV 地址必须是 http:// 或 https://".to_string());
            }
            if user_name.is_empty() {
                return Err("用户名不能为空".to_string());
            }
            if !password.is_empty() {
                set_password(&password)?;
            }
            let mut config = state.sync.lock().map_err(|_| "同步配置被占用".to_string())?;
            config.url = url;
            config.user_name = user_name;
            save_sync_config_file(&path_of(&state, "sync-config.json"), &config)?;
            Ok(json!({
                "url": config.url,
                "userName": config.user_name,
                "hasPassword": get_password().is_ok(),
                "lastSyncAt": config.last_sync_at,
            }))
        }
        "syncNow" => {
            let state_for_sync = Arc::clone(&state_arc);
            tauri::async_runtime::spawn_blocking(move || do_sync(&state_for_sync))
                .await
                .map_err(|e| format!("同步线程失败：{e}"))?
        }
        "setTitle" => {
            let title = arg_string(&args, 0);
            if title.trim().is_empty() { return Err("标题不能为空".to_string()); }
            webview.set_title(title.trim()).map_err(|e| format!("设置标题失败：{e}"))?;
            Ok(json!(true))
        }
        "minimize" => {
            webview.minimize().map_err(|e| format!("最小化失败：{e}"))?;
            Ok(json!(true))
        }
        "toggleMaximize" => {
            if webview.is_maximized().unwrap_or(false) {
                webview.unmaximize().map_err(|e| format!("还原窗口失败：{e}"))?;
            } else {
                webview.maximize().map_err(|e| format!("最大化失败：{e}"))?;
            }
            Ok(json!(true))
        }
        "setAlwaysOnTop" => {
            let value = args.first().and_then(Value::as_bool).unwrap_or(false);
            webview.set_always_on_top(value).map_err(|e| format!("置顶失败：{e}"))?;
            Ok(json!(true))
        }
        "reload" => {
            webview.eval("location.reload()").map_err(|e| format!("刷新失败：{e}"))?;
            Ok(json!(true))
        }
        "closeTab" => {
            if webview.label() == "main" {
                return Err("首页不能关闭".to_string());
            }
            webview.close().map_err(|e| format!("关闭标签失败：{e}"))?;
            Ok(json!(true))
        }
        "quit" => {
            app.exit(0);
            Ok(json!(true))
        }
        _ => Err(format!("不支持的接口：{method}")),
    }
}

fn build_tray(app: &AppHandle) -> Result<(), Box<dyn std::error::Error>> {
    let show = MenuItem::with_id(app, "show", "显示工作台", true, None::<&str>)?;
    let quit = MenuItem::with_id(app, "quit", "退出小壳", true, None::<&str>)?;
    let menu = Menu::with_items(app, &[&show, &quit])?;
    let mut builder = TrayIconBuilder::new()
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_menu_event(|app, event| match event.id.as_ref() {
            "show" => show_main(app),
            "quit" => app.exit(0),
            _ => {}
        })
        .on_tray_icon_event(|tray, event| {
            if let TrayIconEvent::Click {
                button: MouseButton::Left,
                button_state: MouseButtonState::Up,
                ..
            } = event
            {
                show_main(&tray.app_handle());
            }
        });
    if let Some(icon) = app.default_window_icon() {
        builder = builder.icon(icon.clone());
    }
    builder.build(app)?;
    Ok(())
}

fn main() {
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, args, _cwd| {
            handle_cli_args(app, &args);
        }))
        .plugin(
            tauri_plugin_global_shortcut::Builder::new()
                .with_handler(|app, _shortcut, event| {
                    if event.state() == ShortcutState::Pressed {
                        show_main(app);
                    }
                })
                .build(),
        )
        .setup(|app| {
            let data_dir = app
                .path()
                .app_data_dir()
                .map_err(|e| format!("无法定位应用数据目录：{e}"))?;
            fs::create_dir_all(&data_dir)?;
            let tools_path = data_dir.join("tools.json");
            let tools = match load_tools_file(&tools_path) {
                Ok(tools) => tools,
                Err(error) => {
                    let corrupt = data_dir.join("tools.json.corrupt");
                    let _ = fs::copy(&tools_path, &corrupt);
                    eprintln!("{error}，已备份到 {}", corrupt.display());
                    seed_tools()
                }
            };
            let sync_path = data_dir.join("sync-config.json");
            let sync = fs::read_to_string(&sync_path)
                .ok()
                .and_then(|text| serde_json::from_str::<SyncConfig>(&text).ok())
                .unwrap_or_default();
            if !tools_path.exists() {
                let _ = write_tools_file(&tools_path, &tools);
            }
            app.manage(Arc::new(AppState {
                data_dir,
                tools: Mutex::new(tools),
                sync: Mutex::new(sync),
                readers: Mutex::new(HashSet::new()),
                next_window: AtomicU64::new(1),
            }));

            build_tray(app.handle())?;
            if let Ok(shortcut) = Shortcut::from_str(SHOW_SHORTCUT) {
                if let Err(error) = app.global_shortcut().register(shortcut) {
                    eprintln!("注册全局热键失败：{error}");
                }
            }

            let args: Vec<String> = std::env::args().collect();
            let open_tool = args.iter().any(|arg| arg == "--open-tool");
            if open_tool {
                handle_cli_args(app.handle(), &args);
            } else if !args.iter().any(|arg| arg == "--no-restore") {
                restore_open_windows(app.handle());
            }
            Ok(())
        })
        .on_window_event(|window, event| {
            let label = window.label().to_string();
            if label == "main" && matches!(event, tauri::WindowEvent::Destroyed) {
                window.app_handle().exit(0);
            }
            if let Some(id) = label.strip_prefix("tool-") {
                if matches!(event, tauri::WindowEvent::Destroyed) {
                    if let Some(state) = window.app_handle().try_state::<Arc<AppState>>() {
                        if let Ok(mut readers) = state.readers.lock() {
                            readers.remove(&label);
                        }
                    }
                    forget_open_window(window.app_handle(), id);
                }
            }
        })
        .invoke_handler(tauri::generate_handler![tiny_call])
        .run(tauri::generate_context!())
        .expect("error while running TinyShell");
}

#[cfg(test)]
mod tests {
    use super::*;

    fn sample(id: &str, updated_at: &str, deleted: bool) -> Tool {
        Tool {
            id: id.to_string(),
            name: id.to_string(),
            description: String::new(),
            url: "https://example.com/".to_string(),
            path: String::new(),
            color: "#2dd4bf".to_string(),
            partition: id.to_string(),
            updated_at: updated_at.to_string(),
            deleted,
            extra: Map::new(),
        }
    }

    #[test]
    fn newer_remote_wins_and_new_ids_are_added() {
        let local = vec![sample("a", "2026-12-01T00:00:00Z", false)];
        let remote = vec![
            sample("a", "2026-12-02T00:00:00Z", false),
            sample("b", "2026-12-01T00:00:00Z", false),
        ];
        let merged = merge_tools(&local, &remote);
        assert_eq!(merged.len(), 2);
        assert!(merged.iter().any(|t| t.id == "a" && t.updated_at == "2026-12-02T00:00:00Z"));
        assert!(merged.iter().any(|t| t.id == "b"));
    }

    #[test]
    fn older_remote_does_not_overwrite_local() {
        let local = vec![sample("a", "2026-12-03T00:00:00Z", false)];
        let remote = vec![sample("a", "2026-12-01T00:00:00Z", false)];
        let merged = merge_tools(&local, &remote);
        assert_eq!(merged[0].updated_at, "2026-12-03T00:00:00Z");
    }

    #[test]
    fn old_tombstone_is_dropped() {
        let local: Vec<Tool> = Vec::new();
        let remote = vec![sample("gone", "2025-01-01T00:00:00Z", true)];
        let merged = merge_tools(&local, &remote);
        assert!(merged.is_empty());
    }

    #[test]
    fn validators_reject_traversal_and_bad_schemes() {
        assert!(valid_http("https://example.com/"));
        assert!(!valid_http("file:///etc/passwd"));
        assert!(valid_local("tools/notes/index.html"));
        assert!(!valid_local("../../etc/passwd.html"));
        assert!(!valid_local("C:\\temp\\x.html"));
    }

    #[test]
    fn version_compare_handles_patch_levels() {
        assert!(version_newer("0.7.2", "0.7.1"));
        assert!(version_newer("1.0.0", "0.7.1"));
        assert!(!version_newer("0.7.1", "0.7.1"));
        assert!(!version_newer("0.7.0", "0.7.1"));
        assert!(version_newer("v0.7.2", "0.7.1"));
    }

    #[test]
    fn sha256_requires_lowercase_hex() {
        assert!(valid_sha256(&"a".repeat(64)));
        assert!(!valid_sha256(&"A".repeat(64)));
        assert!(!valid_sha256("abc"));
    }

    #[test]
    fn manifest_prefers_platform_entry() {
        let root = json!({
            "version": "0.9.9",
            "platforms": {
                "linux-x64": {
                    "version": "0.7.2",
                    "url": "https://example.com/app",
                    "sha256": "a".repeat(64),
                    "size": 123
                }
            }
        });
        let result = parse_update_manifest(&root, "linux-x64", "0.7.1").unwrap();
        assert_eq!(result["available"], json!(true));
        assert_eq!(result["version"], json!("0.7.2"));
        assert_eq!(result["platform"], json!("linux-x64"));
    }

    #[test]
    fn manifest_falls_back_to_legacy_shape() {
        let root = json!({
            "version": "0.7.2",
            "url": "https://example.com/app",
            "sha256": "a".repeat(64),
            "size": 123
        });
        let result = parse_update_manifest(&root, "linux-x64", "0.7.1").unwrap();
        assert_eq!(result["available"], json!(true));
        assert_eq!(result["url"], json!("https://example.com/app"));
    }

    #[test]
    fn manifest_reports_missing_platform_asset() {
        let root = json!({ "platforms": { "windows-x64": { "version": "0.7.2" } } });
        let result = parse_update_manifest(&root, "linux-x64", "0.7.1").unwrap();
        assert_eq!(result["available"], json!(false));
        assert_eq!(result["message"], json!("当前平台暂时没有可用的更新资产"));
    }

    #[test]
    fn update_file_name_keeps_only_safe_extension() {
        assert_eq!(update_file_name("https://example.com/a.exe", 7).unwrap(), "tinyshell-update-7.exe");
        assert_eq!(
            update_file_name("https://example.com/a.AppImage?x=1", 9).unwrap(),
            "tinyshell-update-9.AppImage"
        );
        assert_eq!(update_file_name("https://example.com/a", 3).unwrap(), "tinyshell-update-3.bin");
    }

    #[test]
    fn download_rejects_insecure_or_malformed_info() {
        let mut info = json!({
            "url": "ftp://example.com/a.exe",
            "sha256": "a".repeat(64),
            "size": 10
        });
        assert!(download_update(&info).is_err());
        info["url"] = json!("https://example.com/a.exe");
        info["sha256"] = json!("A".repeat(64));
        assert!(download_update(&info).is_err());
        info["sha256"] = json!("a".repeat(64));
        info["size"] = json!(0);
        assert!(download_update(&info).is_err());
    }

    #[test]
    fn download_checks_size_and_sha256() {
        use std::net::TcpListener;

        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let addr = listener.local_addr().unwrap();
        let body = b"tinyshell update payload".to_vec();
        let expected = format!("{:x}", Sha256::digest(&body));
        let server_body = body.clone();
        std::thread::spawn(move || {
            if let Ok((mut stream, _)) = listener.accept() {
                let mut request = [0u8; 1024];
                let _ = stream.read(&mut request);
                let head = format!(
                    "HTTP/1.1 200 OK\r\nContent-Length: {}\r\nConnection: close\r\n\r\n",
                    server_body.len()
                );
                let _ = stream.write_all(head.as_bytes());
                let _ = stream.write_all(&server_body);
            }
        });
        let info = json!({
            "url": format!("http://{addr}/update.exe"),
            "sha256": expected,
            "size": body.len() as u64
        });
        let path = download_update(&info).unwrap();
        assert_eq!(fs::read(&path).unwrap(), body);
        let _ = fs::remove_file(path);
    }

    #[cfg(target_os = "windows")]
    #[test]
    fn windows_helper_replaces_target_after_copy() {
        let dir = std::env::temp_dir().join(format!("tinyshell-helper-test-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        let download = dir.join("payload.exe");
        let target = dir.join("target.exe");
        let helper = dir.join("apply.cmd");
        fs::write(&download, b"new-version").unwrap();
        fs::write(&target, b"old-version").unwrap();
        fs::write(&helper, windows_apply_script(&download, &target, false)).unwrap();
        let status = std::process::Command::new("cmd")
            .arg("/C")
            .arg(&helper)
            .status()
            .unwrap();
        assert!(status.success());
        assert_eq!(fs::read(&target).unwrap(), b"new-version");
        let _ = fs::remove_dir_all(dir);
    }
}

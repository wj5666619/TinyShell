/*
 * 小壳工作台注入给每个页面的 API，在页面脚本之前执行，直接用 window.tiny 即可。
 * 所有调用都返回 Promise；外壳拒绝时会抛出带中文原因的 Error。
 */
(function () {
  if (window.tiny) return;

  var seq = 0;
  var pending = Object.create(null);

  function call(method, args) {
    return new Promise(function (resolve, reject) {
      var id = ++seq;
      pending[id] = { resolve: resolve, reject: reject };
      // 直接发对象：WebView2 会序列化成 JSON，宿主收到的就是 JSON 对象
      window.chrome.webview.postMessage({ id: id, method: method, args: args || [] });
    });
  }

  window.chrome.webview.addEventListener('message', function (event) {
    var message = event.data;
    if (!message || typeof message !== 'object' || !message.id) return;

    var entry = pending[message.id];
    if (!entry) return;
    delete pending[message.id];

    if (message.ok) {
      entry.resolve(message.result);
    } else {
      entry.reject(new Error(message.error || 'tiny: 调用失败'));
    }
  });

  window.tiny = {
    /** 当前标签的标题（首页调用无效） */
    setTitle: function (title) { return call('setTitle', [title]); },
    /** 外壳版本，例如 "0.3.0" */
    getVersion: function () { return call('getVersion'); },
    /** 应用名、网页目录、数据目录、工具列表路径等 */
    getConfig: function () { return call('getConfig'); },
    /** 工具列表：[{ id, name, description, kind, badge, color, icon, colorValue, iconRaw, location }] */
    listTools: function () { return call('listTools'); },
    /** 新增或更新一张卡片，返回 { id, created, tools } */
    saveTool: function (tool) { return call('saveTool', [tool]); },
    /** 置顶或取消置顶一张卡片，返回 { tools } */
    setPinned: function (id, pinned) { return call('setPinned', [id, !!pinned]); },
    /** 按给定 id 顺序重排卡片，返回 { tools } */
    reorderTools: function (ids) { return call('reorderTools', [ids || []]); },
    /** 删除一张卡片，返回 { tools } */
    deleteTool: function (id) { return call('deleteTool', [id]); },
    /** 恢复内置工具列表，返回 { tools } */
    resetTools: function () { return call('resetTools'); },
    /** 检查更新；宿主会用原生提示展示结果 */
    checkUpdate: function () { return call('checkUpdate'); },
    /** 打开某个工具（已经打开就直接切过去） */
    openTool: function (id) { return call('openTool', [id]); },
    /** 给某个工具创建桌面快捷方式，返回 { path } */
    createShortcut: function (id) { return call('createShortcut', [id]); },
    /** 读取配置同步设置：{ url, userName, hasPassword, lastSyncAt } */
    getSyncConfig: function () { return call('getSyncConfig'); },
    /** 保存同步设置；密码留空表示保留本机已加密的旧密码 */
    saveSyncConfig: function (url, userName, password) {
      return call('saveSyncConfig', [url, userName, password]);
    },
    /** 立即执行 WebDAV 同步，返回 { added, updated, deleted, total, lastSyncAt } */
    syncNow: function () { return call('syncNow'); },
    /** 把在线工具导出为单页 exe，返回 { canceled, path, sha256 } */
    exportExe: function (id) { return call('exportExe', [id]); },
    /** 用新标签打开任意 http/https 网址，第二个参数是标题（可选） */
    openUrl: function (url, title) { return call('openUrl', [url, title]); },
    /** 弹出一个输入框让用户填网址 */
    openUrlDialog: function () { return call('openUrlDialog'); },
    /** 当前标签对应的工具信息；首页返回 kind: "home" */
    getTool: function () { return call('getTool'); },
    /** 关闭当前标签（首页不可关闭） */
    closeTab: function () { return call('closeTab'); },
    /** 用系统浏览器打开 http/https/mailto 链接 */
    openExternal: function (url) { return call('openExternal', [url]); },
    minimize: function () { return call('minimize'); },
    toggleMaximize: function () { return call('toggleMaximize'); },
    /** 置顶开关 */
    setAlwaysOnTop: function (value) { return call('setAlwaysOnTop', [value]); },
    /** 检查在线工具连通性，返回 [{ id, status, code, ms, error }] */
    checkTools: function (ids) { return call('checkTools', [ids || []]); },
    /** 切换当前在线工具的阅读模式；再次调用恢复原页面 */
    toggleReader: function () { return call('toggleReader'); },
    /** 回到首页并打开命令面板 */
    commandPalette: function () { return call('commandPalette'); },
    /** 1.6 实验室：状态、局域网、转写、硬件、HTTP、Syncthing、TTS、Ollama */
    labInfo: function () { return call('labInfo'); },
    labPickFolder: function (initial) { return call('labPickFolder', [initial || '']); },
    labPickFile: function (filter) { return call('labPickFile', [filter || '']); },
    labLanStart: function (folder, port) { return call('labLanStart', [folder, port || 0]); },
    labLanStop: function () { return call('labLanStop'); },
    labWhisper: function (path) { return call('labWhisper', [path]); },
    labHardware: function () { return call('labHardware'); },
    labScan: function (path) { return call('labScan', [path]); },
    labHttp: function (method, url, headers, body) { return call('labHttp', [method, url, headers || {}, body || '']); },
    labSyncthingStatus: function () { return call('labSyncthingStatus'); },
    labSyncthingStart: function () { return call('labSyncthingStart'); },
    labSyncthingStop: function () { return call('labSyncthingStop'); },
    labVoices: function () { return call('labVoices'); },
    labSpeak: function (text, voice, rate, volume) { return call('labSpeak', [text, voice || '', rate || 0, volume || 80]); },
    labStopSpeak: function () { return call('labStopSpeak'); },
    labOllamaModels: function (baseUrl) { return call('labOllamaModels', [baseUrl || '']); },
    labOllamaChat: function (baseUrl, model, prompt, system) { return call('labOllamaChat', [baseUrl || '', model || '', prompt, system || '']); },
    /** 重新加载当前标签 */
    reload: function () { return call('reload'); },
    /** 退出整个应用（托盘里也会消失） */
    quit: function () { return call('quit'); }
  };

  // Ctrl+K 命令面板；Ctrl+Alt+R 阅读模式；Ctrl+1…9 直达卡片；Ctrl+0 回首页。
  // 捕获阶段先于网页自身快捷键处理。
  window.addEventListener('keydown', function (event) {
    if (event.metaKey) return;

    if (event.ctrlKey && !event.shiftKey && event.key.toLowerCase() === 'k') {
      event.preventDefault();
      event.stopPropagation();
      call('commandPalette');
      return;
    }

    if (event.ctrlKey && event.altKey && !event.shiftKey && event.key.toLowerCase() === 'r') {
      event.preventDefault();
      event.stopPropagation();
      call('toggleReader').catch(function (err) {
        try { alert('阅读模式：' + err.message); } catch (e) { /* 忽略弹窗失败 */ }
      });
      return;
    }

    if (!event.ctrlKey || event.shiftKey || event.altKey) return;
    if (event.key === '0') {
      event.preventDefault();
      event.stopPropagation();
      call('homeShortcut');
      return;
    }
    if (event.key.length === 1 && event.key >= '1' && event.key <= '9') {
      event.preventDefault();
      event.stopPropagation();
      call('toolShortcut', [event.key.charCodeAt(0) - 48]);
    }
  }, true);

  window.dispatchEvent(new Event('tiny-ready'));
})();

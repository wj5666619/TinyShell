/*
 * Tauri 版 window.tiny 适配层。Windows 版由外壳在页面脚本前注入 bridge.js，
 * 这里检测到 window.tiny 已存在就直接退出；Tauri 通过 withGlobalTauri 暴露
 * window.__TAURI__，再用一个通用 tiny_call 命令分发。
 */
(function () {
  if (window.tiny) return;
  var tauri = window.__TAURI__;
  if (!tauri || !tauri.core || typeof tauri.core.invoke !== 'function') return;

  function call(method, args) {
    return tauri.core.invoke('tiny_call', { method: method, args: args || [] });
  }

  window.tiny = {
    setTitle: function (title) { return call('setTitle', [title]); },
    getVersion: function () { return call('getVersion'); },
    getConfig: function () { return call('getConfig'); },
    listTools: function () { return call('listTools'); },
    saveTool: function (tool) { return call('saveTool', [tool]); },
    deleteTool: function (id) { return call('deleteTool', [id]); },
    resetTools: function () { return call('resetTools'); },
    checkTools: function (ids) { return call('checkTools', [ids || []]); },
    listSpaces: function () { return Promise.resolve({ spaces: [], loose: 0 }); },
    saveSpace: function (space) { return call('saveSpace', [space || {}]); },
    deleteSpace: function (name) { return call('deleteSpace', [name]); },
    reorderSpaces: function (names) { return call('reorderSpaces', [names || []]); },
    getUnread: function () { return Promise.resolve({ items: [] }); },
    toggleReader: function () { return call('toggleReader'); },
    commandPalette: function () { return call('commandPalette'); },
    checkUpdate: function () { return call('checkUpdate'); },
    installUpdate: function (info) { return call('installUpdate', [info]); },
    openTool: function (id) { return call('openTool', [id]); },
    createShortcut: function (id) { return call('createShortcut', [id]); },
    getSyncConfig: function () { return call('getSyncConfig'); },
    saveSyncConfig: function (url, userName, password) {
      return call('saveSyncConfig', [url, userName, password]);
    },
    syncNow: function () { return call('syncNow'); },
    exportExe: function (id) { return call('exportExe', [id]); },
    openUrl: function (url, title) { return call('openUrl', [url, title]); },
    openUrlDialog: function () { return call('openUrlDialog'); },
    getTool: function () { return call('getTool'); },
    closeTab: function () { return call('closeTab'); },
    openExternal: function (url) { return call('openExternal', [url]); },
    minimize: function () { return call('minimize'); },
    toggleMaximize: function () { return call('toggleMaximize'); },
    setAlwaysOnTop: function (value) { return call('setAlwaysOnTop', [value]); },
    reload: function () { return call('reload'); },
    quit: function () { return call('quit'); }
  };

  window.dispatchEvent(new Event('tiny-ready'));
})();

/* 小壳页内查找：Ctrl+F 在任意工具页里打开一条紧凑查找栏。
   用 CSS Custom Highlight API 标出全部命中，不修改页面 DOM；
   旧内核退化为 window.find，只做逐个跳转。 */
(function () {
  var existing = document.getElementById('tinyshell-find');
  if (existing) {
    var oldInput = existing.querySelector('input');
    if (oldInput) { oldInput.focus(); oldInput.select(); }
    return 'focus';
  }

  var supportsHighlight = !!(window.CSS && window.CSS.highlights && window.Highlight);
  var bar = document.createElement('div');
  bar.id = 'tinyshell-find';
  bar.setAttribute('data-tinyshell', 'find');
  bar.style.cssText = [
    'position:fixed', 'top:14px', 'right:14px', 'z-index:2147483647',
    'display:flex', 'align-items:center', 'gap:6px',
    'padding:7px 8px', 'border:1px solid #2b3542', 'border-radius:10px',
    'background:rgba(14,18,24,.94)', 'box-shadow:0 14px 34px rgba(0,0,0,.5)',
    'font:13px/1.2 system-ui,-apple-system,"Segoe UI","Microsoft YaHei",sans-serif',
    'color:#e6edf3', 'backdrop-filter:blur(10px)'
  ].join(';');

  var input = document.createElement('input');
  input.type = 'search';
  input.placeholder = '页内查找';
  input.setAttribute('aria-label', '页内查找');
  input.style.cssText = [
    'width:180px', 'padding:7px 9px', 'border:1px solid #283240', 'border-radius:7px',
    'background:#0a0e13', 'color:#e6edf3', 'font:13px/1.2 system-ui,sans-serif',
    'outline:none'
  ].join(';');
  input.addEventListener('focus', function () { input.style.borderColor = '#2dd4bf'; });
  input.addEventListener('blur', function () { input.style.borderColor = '#283240'; });

  var count = document.createElement('span');
  count.style.cssText = 'min-width:46px;text-align:center;color:#8b97a5;font:11px/1.4 "Cascadia Mono",Consolas,monospace';
  count.textContent = '0/0';

  function mkBtn(label, title) {
    var b = document.createElement('button');
    b.type = 'button';
    b.title = title;
    b.setAttribute('aria-label', title);
    b.textContent = label;
    b.style.cssText = [
      'width:24px', 'height:24px', 'display:flex', 'align-items:center', 'justify-content:center',
      'border:0', 'border-radius:6px', 'background:transparent', 'color:#9aa6b4',
      'font:14px/1 system-ui,sans-serif', 'cursor:pointer', 'padding:0'
    ].join(';');
    b.addEventListener('mouseenter', function () { b.style.background = '#1a212a'; b.style.color = '#e6edf3'; });
    b.addEventListener('mouseleave', function () { b.style.background = 'transparent'; b.style.color = '#9aa6b4'; });
    return b;
  }

  var prev = mkBtn('↑', '上一个（Shift+Enter）');
  var next = mkBtn('↓', '下一个（Enter）');
  var close = mkBtn('×', '关闭（Esc）');

  bar.appendChild(input);
  bar.appendChild(count);
  bar.appendChild(prev);
  bar.appendChild(next);
  bar.appendChild(close);

  var style = document.createElement('style');
  style.setAttribute('data-tinyshell', 'find');
  style.textContent = '::highlight(tiny-find){background-color:rgba(45,212,191,.32);color:inherit;}' +
    '::highlight(tiny-find-current){background-color:#e8a33d;color:#0b0f13;}';

  var matches = [];
  var active = -1;
  var query = '';
  var timer = 0;
  var obsTimer = 0;
  // 单页应用常在输入后重绘正文，旧 Range 会失效；监听变化后重新收集，保住当前序号
  var observer = new MutationObserver(function (records) {
    if (!query) return;
    var relevant = false;
    for (var i = 0; i < records.length; i++) {
      if (!bar.contains(records[i].target)) { relevant = true; break; }
    }
    if (!relevant) return;
    clearTimeout(obsTimer);
    obsTimer = setTimeout(function () {
      var keep = active;
      collect(query);
      if (matches.length) {
        active = Math.max(0, Math.min(keep, matches.length - 1));
        paint();
        updateCount();
      }
    }, 260);
  });

  function clearHighlights() {
    if (!supportsHighlight) return;
    try {
      CSS.highlights.delete('tiny-find');
      CSS.highlights.delete('tiny-find-current');
    } catch (err) { /* ignore */ }
  }

  function visible(element) {
    if (!element || !element.isConnected) return false;
    var rects = element.getClientRects();
    return rects && rects.length > 0;
  }

  function collect(text) {
    matches = [];
    active = -1;
    var needle = String(text || '').toLowerCase();
    if (!needle) { clearHighlights(); return; }
    var root = document.body || document.documentElement;
    var budget = 6000;
    var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode: function (node) {
        if (budget-- < 0) return NodeFilter.FILTER_REJECT;
        var value = node.nodeValue;
        if (!value || value.length < needle.length) return NodeFilter.FILTER_REJECT;
        var parent = node.parentElement;
        if (!parent) return NodeFilter.FILTER_REJECT;
        var tag = parent.tagName;
        if (tag === 'SCRIPT' || tag === 'STYLE' || tag === 'NOSCRIPT' ||
            tag === 'TEXTAREA' || tag === 'INPUT' || tag === 'SELECT' || tag === 'OPTION') {
          return NodeFilter.FILTER_REJECT;
        }
        if (bar.contains(parent)) return NodeFilter.FILTER_REJECT;
        if (value.toLowerCase().indexOf(needle) < 0) return NodeFilter.FILTER_REJECT;
        return visible(parent) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_REJECT;
      }
    });
    var node;
    while ((node = walker.nextNode()) && matches.length < 400) {
      var hay = node.nodeValue.toLowerCase();
      var from = hay.indexOf(needle);
      while (from >= 0 && matches.length < 400) {
        var range = document.createRange();
        range.setStart(node, from);
        range.setEnd(node, from + needle.length);
        matches.push(range);
        from = hay.indexOf(needle, from + needle.length);
      }
    }
    if (matches.length) active = 0;
    paint();
  }

  function paint() {
    if (!supportsHighlight) return;
    try {
      if (!matches.length) { clearHighlights(); return; }
      CSS.highlights.set('tiny-find', new Highlight(...matches));
      if (active >= 0 && matches[active]) {
        CSS.highlights.set('tiny-find-current', new Highlight(matches[active]));
      } else {
        CSS.highlights.delete('tiny-find-current');
      }
    } catch (err) { /* 高亮不可用时仍能靠跳转定位 */ }
  }

  function updateCount() {
    if (!query) { count.textContent = '0/0'; return; }
    if (!matches.length) { count.textContent = '无结果'; return; }
    count.textContent = (active + 1) + '/' + matches.length;
  }

  function reveal(range) {
    if (!range) return;
    var rect = range.getBoundingClientRect();
    if (!rect || (!rect.width && !rect.height)) return;
    if (rect.top >= 8 && rect.bottom <= window.innerHeight - 8) return;
    var top = window.scrollY + rect.top - window.innerHeight / 2 + rect.height / 2;
    window.scrollTo({ top: Math.max(0, top), behavior: 'smooth' });
  }

  function legacyStep(back) {
    try {
      var hit = window.find(query, false, back, true, false, false, false);
      count.textContent = hit ? '命中' : '无结果';
    } catch (err) {
      count.textContent = '—';
    }
  }

  function step(direction) {
    if (!query) return;
    if (!supportsHighlight) { legacyStep(direction < 0); return; }
    if (!matches.length) { collect(query); updateCount(); return; }
    active = (active + direction + matches.length) % matches.length;
    paint();
    updateCount();
    reveal(matches[active]);
  }

  function runNow() {
    query = input.value.trim();
    if (!supportsHighlight) {
      updateCount();
      if (query) legacyStep(false);
      return;
    }
    collect(query);
    updateCount();
    if (matches.length) reveal(matches[active]);
  }

  input.addEventListener('input', function () {
    clearTimeout(timer);
    timer = setTimeout(runNow, 90);
  });

  input.addEventListener('keydown', function (event) {
    event.stopPropagation();
    if (event.key === 'Enter') {
      event.preventDefault();
      if (!query && input.value.trim()) runNow();
      step(event.shiftKey ? -1 : 1);
      return;
    }
    if (event.key === 'Escape') {
      event.preventDefault();
      shutdown();
    }
  });

  prev.addEventListener('click', function () { step(-1); input.focus(); });
  next.addEventListener('click', function () { step(1); input.focus(); });
  close.addEventListener('click', function () { shutdown(); });

  function shutdown() {
    clearTimeout(timer);
    clearTimeout(obsTimer);
    observer.disconnect();
    clearHighlights();
    bar.remove();
    style.remove();
    window.__tinyFindBar = null;
    document.removeEventListener('keydown', onEsc, true);
  }

  function onEsc(event) {
    if (event.key === 'Escape' && !bar.contains(event.target)) shutdown();
  }

  (document.head || document.documentElement).appendChild(style);
  (document.body || document.documentElement).appendChild(bar);
  document.addEventListener('keydown', onEsc, true);
  observer.observe(document.body || document.documentElement, {
    childList: true,
    subtree: true,
    characterData: true
  });
  window.__tinyFindBar = { focus: function () { input.focus(); input.select(); } };
  input.focus();
  input.select();
  return 'ok';
})();
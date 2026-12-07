(function () {
  try {
    if (window.__tinyReaderOn) {
      window.__tinyReaderOn = false;
      location.reload();
      return { ok: true, on: false };
    }
    if (!window.Readability) {
      return { ok: false, error: "Readability 没有加载" };
    }

    var article = new window.Readability(document.cloneNode(true), {
      charThreshold: 0,
      keepClasses: false
    }).parse();
    if (!article || !article.content) {
      return { ok: false, error: "这个页面没有找到可读正文" };
    }

    var style = document.createElement("style");
    style.setAttribute("data-tinyshell", "reader");
    style.textContent = `
      html, body { background: #0c0f13 !important; color: #dbe2ea !important; }
      body { margin: 0 !important; }
      #tinyshell-reader {
        max-width: 760px; margin: 0 auto; padding: 64px 28px 96px;
        color: #dbe2ea;
        font: 18px/1.85 "Segoe UI", "Microsoft YaHei UI", "PingFang SC", sans-serif;
      }
      #tinyshell-reader header { margin-bottom: 34px; padding-bottom: 24px; border-bottom: 1px solid #27313b; }
      #tinyshell-reader h1 { margin: 0; color: #f2f5f8; font-size: 34px; line-height: 1.28; letter-spacing: -.02em; }
      #tinyshell-reader .tinyshell-byline { margin-top: 12px; color: #7f8b99; font: 12px/1.5 "Cascadia Mono", Consolas, monospace; }
      #tinyshell-reader .tinyshell-reader-body { font-size: 18px; }
      #tinyshell-reader .tinyshell-reader-body h2 { margin: 2.1em 0 .7em; color: #f2f5f8; font-size: 24px; line-height: 1.35; }
      #tinyshell-reader .tinyshell-reader-body h3 { margin: 1.7em 0 .5em; color: #e6edf3; font-size: 20px; }
      #tinyshell-reader .tinyshell-reader-body p { margin: 0 0 1.15em; }
      #tinyshell-reader .tinyshell-reader-body a { color: #5eead4; text-decoration: none; border-bottom: 1px solid rgba(94, 234, 212, .35); }
      #tinyshell-reader .tinyshell-reader-body img { max-width: 100%; height: auto; border-radius: 6px; }
      #tinyshell-reader .tinyshell-reader-body blockquote { margin: 1.6em 0; padding: 2px 0 2px 18px; border-left: 2px solid #2dd4bf; color: #9aa6b4; }
      #tinyshell-reader .tinyshell-reader-body pre { overflow: auto; padding: 14px 16px; border: 1px solid #26303a; border-radius: 8px; background: #11161c; font: 13px/1.6 "Cascadia Mono", Consolas, monospace; }
      #tinyshell-reader .tinyshell-reader-body code { color: #b7f7ec; font-family: "Cascadia Mono", Consolas, monospace; }
      #tinyshell-reader .tinyshell-reader-body li { margin-bottom: .45em; }
      @media (max-width: 640px) {
        #tinyshell-reader { padding: 38px 20px 70px; font-size: 17px; }
        #tinyshell-reader h1 { font-size: 27px; }
      }
    `;
    document.head.appendChild(style);

    var main = document.createElement("main");
    main.id = "tinyshell-reader";
    var header = document.createElement("header");
    var h1 = document.createElement("h1");
    h1.textContent = article.title || document.title || "未命名页面";
    header.appendChild(h1);
    if (article.byline) {
      var byline = document.createElement("div");
      byline.className = "tinyshell-byline";
      byline.textContent = article.byline;
      header.appendChild(byline);
    }
    main.appendChild(header);

    var body = document.createElement("div");
    body.className = "tinyshell-reader-body";
    body.innerHTML = article.content;
    main.appendChild(body);

    document.body.innerHTML = "";
    document.body.appendChild(main);
    document.body.setAttribute("data-tinyshell-reader", "on");
    window.__tinyReaderOn = true;
    window.scrollTo(0, 0);

    return {
      ok: true,
      on: true,
      title: article.title || document.title || "",
      chars: (article.textContent || "").length
    };
  } catch (e) {
    return { ok: false, error: String((e && e.message) || e) };
  }
})()

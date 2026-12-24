(() => {
  if (globalThis.__omniClose) {
    globalThis.__omniClose();
    return;
  }
  const engine = globalThis.OmniEngine;
  const host = document.createElement('div');
  host.style.cssText =
    'all:initial!important;position:fixed!important;inset:0!important;z-index:2147483647!important;display:block!important;pointer-events:auto!important';
  // A content script cannot rely on @font-face declarations inside a shadow root.
  // Scope the face to this overlay and remove it when the panel is dismissed.
  const face = new FontFace('OmniCopyMi', 'url("' + chrome.runtime.getURL('MiSans-Medium.ttf') + '")', {
    weight: '100 900',
    display: 'swap',
  });
  document.fonts.add(face);
  face.load().catch(() => document.fonts.delete(face));
  const root = host.attachShadow({ mode: 'closed' });
  const style = document.createElement('style');
  style.textContent = `
:host{color-scheme:light}
*{box-sizing:border-box}
.mask,.backdrop,.tip,.done{
  --ink:#102849;--dim:#334d6d;--line:#58769e2e;--paper:#fbfdff;--well:#f8fbffd9;
  --blue:#1459df;--ice:#ffffffa3;--focus:#2471ff;--edge:#ffffffeb;--green:#057355;--bad:#a32840;
  --glass:linear-gradient(137deg,#fbfeffdf,#ecfaffb0 42%,#e0eaff99 75%,#f4feffd1);
  --solid:radial-gradient(ellipse at 10% 90%,#e5fdff,transparent 54%),radial-gradient(ellipse at 93% 10%,#e8e5ff,transparent 43%),linear-gradient(146deg,#f4fbff,#c2e4ff 72%,#e6f4ff);
  font:14px/1.5 OmniCopyMi,"MiSans","Segoe UI","Microsoft YaHei UI",sans-serif;letter-spacing:normal;text-align:left;direction:ltr;color:var(--ink)
}
button,a,input,textarea,select{font:inherit;color:inherit;letter-spacing:0}
button{display:inline-flex;align-items:center;justify-content:center;gap:7px;border:1px solid var(--edge);border-radius:23px;
  padding:10px 15px;cursor:pointer;background:var(--ice);font-weight:550;white-space:nowrap;box-shadow:0 2px 5px #234a7f09;
  transition:background .16s,color .16s,box-shadow .18s,transform .18s cubic-bezier(.2,.8,.3,1)}
button:hover{background:var(--paper);color:var(--blue);transform:translateY(-1px)}
button:active{transform:translateY(1px) scale(.98)}
button:focus-visible,.shot:focus-visible,a:focus-visible,input:focus-visible,textarea:focus-visible,select:focus-visible{outline:3px solid var(--focus);outline-offset:2px}
button:disabled{opacity:.6;cursor:wait}
button.primary{color:white;border-color:#2266e6;background:linear-gradient(#438bff,#2068f4 42%,#164bd6);
  box-shadow:inset 0 1px 1px #ffffff80,inset 0 -2px 4px #0c32a644,0 5px 12px #164ae338}
button.primary:hover{color:white;box-shadow:inset 0 1px 2px #fffe,0 6px 18px #164ae351}
svg{width:17px;height:17px;stroke:currentColor;stroke-width:1.8;stroke-linecap:round;stroke-linejoin:round;fill:none;flex-shrink:0}
.mask,.backdrop{position:fixed;inset:0}
.mask{contain:strict;overflow:hidden;background:#11294b36;cursor:crosshair;touch-action:none;user-select:none}
.mask.picking{background:transparent}
.shade{display:none}
.picking .shade{display:block;position:absolute;inset:0 auto auto 0;width:1px;height:1px;transform-origin:0 0;background:#0c204965;will-change:transform;pointer-events:none}
.rect{position:absolute;inset:0 auto auto 0;outline:2px solid #338bff;box-shadow:inset 0 0 0 1px #ffffffb0;will-change:transform;pointer-events:none}
.rect:before,.rect:after{content:"";position:absolute;width:7px;height:7px;border-radius:50%;background:#196dfa;border:2px solid white}
.rect:before{left:-6px;top:-6px}.rect:after{right:-6px;bottom:-6px}
.tip,.done{position:fixed;top:22px;left:50%;transform:translateX(-50%);padding:10px 19px;color:white;
  background:linear-gradient(177deg,#294573ed,#10243ff5);border-radius:30px;border:1px solid #ffffff66;box-shadow:0 4px 18px #0d244535;
  pointer-events:none;width:max-content;max-width:95vw;font-variant-numeric:tabular-nums}
.backdrop{background:#0b1e394d;display:grid;place-items:center;padding:13px;overscroll-behavior:contain}
.panel{color:var(--ink);width:min(778px,100%);min-width:0;max-height:95vh;overflow:auto;
  border-radius:30px;box-shadow:inset 0 2px 4px #ffffffad,inset 0 -3px 9px #ffffff6b,0 22px 65px #041a433d,0 2px 8px #0d2b5629;
  padding:20px 22px;border:1px solid var(--edge);background:var(--glass);backdrop-filter:blur(26px) saturate(158%);
  animation:open .24s cubic-bezier(.18,.9,.22,1) both;overscroll-behavior:contain}
.panel:focus{outline:none}
@keyframes open{from{opacity:0;transform:translateY(8px) scale(.989)}to{opacity:1;transform:none}}
.row{display:flex;align-items:center;flex-wrap:wrap;gap:8px}
.head{margin-bottom:16px;gap:8px}.head b{font-size:20px;letter-spacing:-.65px}.head img{width:29px;height:29px}
.muted,.note{color:var(--dim);font-size:13px}.muted{margin-left:6px}.spacer{flex:1}
button.ghost{border-color:transparent;box-shadow:none;background:transparent;padding:7px 9px;font-size:13px;color:var(--dim)}
button.ghost:hover{background:var(--ice);color:var(--blue)}
.tabs{gap:3px;border:1px solid var(--edge);border-radius:24px;background:#4a72a81a;position:relative;isolation:isolate;padding:4px;
  box-shadow:inset 0 1px 3px #093f8d08}
.tabs button{flex:1;box-shadow:none;background:transparent;border-color:transparent;font-size:14px;padding:7px 9px;color:var(--dim);border-radius:20px}
.tabs button:hover{color:var(--blue)}
.tabs button[aria-pressed=true]{color:var(--blue)}
.tabs:before{content:"";position:absolute;top:0;left:0;z-index:-1;pointer-events:none;border-radius:22px;
 background:var(--paper);box-shadow:0 2px 7px #18427d1f,inset 0 1px 3px var(--edge);
 width:var(--w,0);height:var(--h,0);transform:translate(var(--x,0),var(--y,0))}
@media(prefers-reduced-motion:no-preference){.tabs.slide:before{transition:transform .26s cubic-bezier(.15,.86,.2,1),width .22s}}
.meta{font-size:13px;color:var(--dim);min-height:49px;padding:4px 2px}
.meta button.ghost{color:var(--blue);padding:5px 7px}
select{font:inherit;border:1px solid var(--line);border-radius:11px;background:var(--paper);padding:4px 5px;cursor:pointer}
input[type=checkbox]{width:15px;height:15px;accent-color:var(--blue);margin:0;cursor:pointer}
.preview{height:clamp(176px,39vh,394px);overflow:auto;overscroll-behavior:contain;position:relative;background:var(--well);
  border:1px solid var(--edge);border-radius:17px;isolation:isolate;scrollbar-width:thin;box-shadow:inset 0 1px 4px #28497410}
.preview>*{animation:open .19s ease-out}
.preview[data-mode=shot]{display:grid;place-items:center;grid-template: minmax(0,1fr) / minmax(0,1fr);
  background-image:radial-gradient(var(--line) .8px,transparent .8px);background-size:15px 15px}
.shot{display:block;max-width:97%;max-height:calc(100% - 14px);border-radius:4px;box-shadow:0 5px 26px #0f37631a;cursor:zoom-in;object-fit:contain}
.preview[data-mode=shot].zoom{display:block}
.preview[data-mode=long] .shot{margin:auto;max-height:none}
.tip.progress{display:flex;gap:14px;align-items:center;pointer-events:auto;top:auto;bottom:20px;padding:8px 8px 8px 17px}
.progress button{color:white;border-color:#ffffff4d;background:#ffffff1f;padding:5px 11px}
.progress button:hover{background:#ffffff32}
.zoom .shot{max-width:none;max-height:none;width:var(--pixels);height:auto;cursor:zoom-out;border-radius:0}
.preview table{border-spacing:0;min-width:100%;background:var(--paper)}
.preview td,.preview th{border:solid var(--line);border-width:0 1px 1px 0;padding:9px 13px;white-space:pre;max-width:300px;overflow:hidden;text-overflow:ellipsis;font-size:14px;cursor:text;text-align:left;font-weight:400}
.preview th{position:sticky;top:0;z-index:1;background:var(--paper);color:var(--blue);font-weight:600;text-align:center;padding:7px}
.preview th label{display:flex;align-items:center;justify-content:center;gap:6px;cursor:pointer}
.preview td.dim{color:var(--dim);opacity:.52;text-decoration:line-through}
.preview td[contenteditable=plaintext-only]:focus{outline:2px solid var(--focus);outline-offset:-2px;white-space:pre-wrap;overflow-wrap:anywhere}
.preview textarea{resize:none;display:block;background:var(--paper);border:none;line-height:1.8;padding:17px;width:100%;height:100%;font-size:15px}
.preview textarea:focus-visible{outline-offset:-3px}
.url{display:grid;gap:3px;border-bottom:1px solid var(--line);padding:12px 16px;overflow-wrap:anywhere}
.url a{color:var(--blue);font-size:13px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.gallery{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(160px,100%),1fr));gap:10px;padding:10px}
.gallery figure{margin:0;background:var(--paper);border-radius:14px;overflow:hidden;border:1px solid var(--line)}
.gallery figure:has(input:checked){border-color:var(--focus)}
.gallery figure>button{display:block;width:100%;padding:8px;background:transparent;border:none}
.gallery img{display:block;width:100%;height:147px;object-fit:contain}
.gallery figcaption{display:flex;align-items:center;gap:5px;padding:4px 10px 7px;font-size:12px}
.gallery label{display:inline-flex;align-items:center;gap:6px;cursor:pointer;margin-right:auto}
.gallery .ghost{padding:5px}
.pending{color:var(--dim);padding:12px}
.bottom{margin-top:17px;gap:9px}
.head .open-collection,.bottom .collect{color:var(--blue)}
.collect:disabled{cursor:progress}
.status,.note{margin-top:12px;color:var(--dim);font-size:13px;overflow-wrap:anywhere}
.status:empty{display:none}.status.bad{color:var(--bad)}.status.ok{color:var(--green)}
@media(max-width:640px){
 .panel{padding:14px;border-radius:23px}.tabs button{padding:6px 8px;font-size:13px;gap:4px}
 .head{gap:2px}.head b{font-size:17px}.head img{width:24px;height:24px}.head .muted{display:none}
 .head button.ghost{padding:6px}.head .open-collection svg{display:none}.bottom{gap:6px}.bottom button{padding:8px 9px;font-size:13px}
 .bottom .spacer{display:none}.preview{height:32vh}.meta{font-size:12px}
}
@media(prefers-color-scheme:dark){
 :host{color-scheme:dark}
 .backdrop{--ink:#f0f6ff;--dim:#b6c7e2;--line:#abcaff29;--edge:#e4f3ff30;--ice:#c7deff14;
 --blue:#99c3ff;--green:#96ebc1;--bad:#ffa6af;--paper:#17263e;--well:#0e1f36cc;
 --solid:linear-gradient(142deg,#223955,#142747 52%,#25325a);--glass:linear-gradient(145deg,#283f5fea,#12243bd8,#182442da);background:#02081887}
 .panel{box-shadow:inset 0 1px 2px #ffffff26,0 24px 72px #010b2277}
}
@media(prefers-reduced-motion:reduce){.panel,.preview>*{animation:none}button{transition:none}}
@media(prefers-reduced-transparency:reduce){.panel{backdrop-filter:none;background:var(--solid)}}
`;
  root.append(style);
  const dom = (tag, cls, text) => {
    const el = document.createElement(tag);
    if (cls) el.className = cls;
    if (text !== undefined) el.textContent = text;
    return el;
  };
  const add = (p, tag, cls, text) => {
    const el = dom(tag, cls, text);
    p.append(el);
    return el;
  };
  const btn = (p, label, fn, cls = '') => {
    const b = add(p, 'button', cls, label);
    b.type = 'button';
    b.addEventListener('click', fn);
    return b;
  };
  const abort = new AbortController();
  const listen = (target, type, handler, opts = {}) =>
    target.addEventListener(type, handler, { ...opts, signal: abort.signal });
  const oldFocus = document.activeElement;
  const close = () => {
    abort.abort();
    document.fonts.delete(face);
    host.remove();
    delete globalThis.__omniClose;
    if (oldFocus instanceof HTMLElement && oldFocus.isConnected && document.activeElement === document.body)
      oldFocus.focus({ preventScroll: true });
  };
  globalThis.__omniClose = close;
  const msg = (body) => chrome.runtime.sendMessage(body);
  const help = () => msg({ action: 'help' });
  document.documentElement.append(host);
  const mask = add(root, 'div', 'mask'),
    tip = add(mask, 'div', 'tip', '拖动框选　·　按住 Ctrl 松开可智能粘贴　·　Esc 退出');
  let start,
    scrolling,
    rect,
    box,
    phase = 'pick';
  listen(
    window,
    'keydown',
    (e) => {
      if (e.key === 'Escape' && !e.isComposing && !root.activeElement?.isContentEditable) {
        e.preventDefault();
        e.stopImmediatePropagation();
        if (scrolling) scrolling.abort();
        else close();
        return;
      }
      if (scrolling && ['Tab', 'Home', 'End', 'ArrowLeft', 'ArrowRight'].includes(e.key)) e.preventDefault();
      if (phase !== 'show' && ['PageUp', 'PageDown', 'ArrowUp', 'ArrowDown', ' '].includes(e.key))
        e.preventDefault();
    },
    { capture: true }
  );
  listen(
    window,
    'wheel',
    (e) => {
      if (phase !== 'show') e.preventDefault();
    },
    { passive: false, capture: true }
  );
  listen(mask, 'contextmenu', (e) => {
    e.preventDefault();
    close();
  });
  const shades = Array.from({ length: 4 }, () => add(mask, 'i', 'shade'));
  let frame = 0,
    latest;
  function paint() {
    frame = 0;
    if (!start) return;
    const { x: left, y: top, width, height } = box;
    const shade = (index, x, y, w, h) => {
      shades[index].style.transform = 'translate3d(' + x + 'px,' + y + 'px,0) scale(' + w + ',' + h + ')';
    };
    shade(0, 0, 0, start.w, top);
    shade(1, 0, top, left, height);
    shade(2, left + width, top, start.w - left - width, height);
    shade(3, 0, top + height, start.w, start.h - top - height);
    rect.style.transform = 'translate3d(' + left + 'px,' + top + 'px,0)';
    rect.style.width = width + 'px';
    rect.style.height = height + 'px';
    const label =
      Math.round(width) + ' × ' + Math.round(height) + (latest ? '　·　松开智能粘贴' : '　·　松开预览');
    if (tip.textContent !== label) tip.textContent = label;
  }
  function update(e) {
    const x = Math.min(start.w, Math.max(0, e.clientX));
    const y = Math.min(start.h, Math.max(0, e.clientY));
    latest = e.ctrlKey;
    box = {
      x: Math.min(x, start.x),
      y: Math.min(y, start.y),
      width: Math.abs(start.x - x),
      height: Math.abs(start.y - y),
    };
  }
  listen(mask, 'pointerdown', (e) => {
    if (e.button !== 0 || start || phase !== 'pick') return;
    e.preventDefault();
    e.stopPropagation();
    mask.setPointerCapture(e.pointerId);
    start = { x: e.clientX, y: e.clientY, w: innerWidth, h: innerHeight, id: e.pointerId };
    rect = add(mask, 'div', 'rect');
    mask.classList.add('picking');
    update(e);
    paint();
  });
  listen(mask, 'pointermove', (e) => {
    if (!start || e.pointerId !== start.id) return;
    update(e);
    if (!frame) frame = requestAnimationFrame(paint);
  });
  listen(mask, 'pointercancel', close);
  listen(mask, 'pointerup', async (e) => {
    if (!start || e.pointerId !== start.id || phase !== 'pick') return;
    cancelAnimationFrame(frame);
    frame = 0;
    update(e);
    start = null;
    if (box.width < 8 || box.height < 8) {
      rect.remove();
      mask.classList.remove('picking');
      tip.textContent = '范围太小，请重新框选';
      return;
    }
    phase = 'reading';
    mask.remove();
    host.style.setProperty('pointer-events', 'none', 'important');
    const { scrollX: sx, scrollY: sy, innerWidth: w, innerHeight: h } = window;
    try {
      await new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok)));
      if (abort.signal.aborted) return;
      const capture = msg({ action: 'capture' });
      const result = engine.collect(box);
      const { data, error } = await capture;
      if (abort.signal.aborted) return;
      if (error) throw Error(error);
      if (w !== innerWidth || h !== innerHeight || sx !== scrollX || sy !== scrollY)
        throw Error('页面位置变了，请重新框选。');
      const screen = new Image();
      screen.src = data;
      await screen.decode();
      result.shot = cropScreen(screen, w, h, box, 5000000);
      result.size = result.shot.width + ' × ' + result.shot.height + ' px';
      // Keep the captured source identity. A carousel may change before Images is opened.
      const items = result.images;
      if (!items.length) screen.removeAttribute('src');
      let task;
      result.prepare = () => (task ??= encodeImages(items, screen, w, h, box));
      if (!abort.signal.aborted) panel(result, e.ctrlKey, { x: sx, y: sy, w, h, url: location.href });
    } catch (err) {
      if (abort.signal.aborted) return;
      root.querySelector('.tip')?.remove();
      phase = 'show';
      host.style.setProperty('pointer-events', 'auto', 'important');
      const bg = add(root, 'div', 'backdrop'),
        p = add(bg, 'div', 'panel row');
      add(p, 'span', '', err.message.includes('MAX_CAPTURE') ? '截图太频繁，请稍后重试。' : err.message);
      btn(p, '重试', retry, 'primary');
      btn(p, '关闭', close);
    }
  });
  // Encode only when the user requests individual files. Two workers share the
  // pixel budget and keep item order, with one promise for all consumers.
  async function encodeImages(items, screen, w, h, selection) {
    let cursor = 0,
      remain = 10000000;
    async function next() {
      while (cursor < items.length) {
        if (abort.signal.aborted) return;
        const i = cursor++,
          item = items[i],
          image = item.el;
        const limit = Math.min(2200000, Math.floor(remain / (items.length - i)));
        const pixels = image.naturalWidth * image.naturalHeight;
        remain -= Math.min(pixels, limit);
        item.name =
          String(i + 1).padStart(2, '0') +
          '-' +
          ((item.name || '')
            .replace(/[^\p{L}\p{N} _-]/gu, '')
            .slice(0, 48)
            .trim() || 'image') +
          '.png';
        try {
          if (!pixels || (image.currentSrc || image.src) !== item.source) throw Error('图源已变更');
          item.mode = pixels > limit ? '已缩小' : '网页图';
          item.data = await blobFrom(render(image, 0, 0, image.naturalWidth, image.naturalHeight, limit));
        } catch {
          item.mode = '屏幕裁图';
          const r = item.r,
            x = Math.max(r.left, selection.x),
            y = Math.max(r.top, selection.y);
          const bw = Math.min(r.right, selection.x + selection.width) - x;
          const bh = Math.min(r.bottom, selection.y + selection.height) - y;
          item.data = await blobFrom(
            cropScreen(screen, w, h, { x, y, width: bw, height: bh }, Math.min(300000, limit))
          );
        }
        item.el = null;
        item.source = null;
      }
    }
    await Promise.all([next(), next()]);
    // Release the full tab bitmap as soon as the fallback crops are complete.
    screen.removeAttribute('src');
  }
  function retry() {
    close();
    msg({ action: 'retry' }).catch(() => {});
  }
  // Fractional display scaling must not interpolate neighboring pixels in a 1:1 copy.
  function cropScreen(screen, w, h, rect, limit) {
    const sx = screen.naturalWidth / w,
      sy = screen.naturalHeight / h;
    const left = Math.round(rect.x * sx),
      top = Math.round(rect.y * sy);
    const right = Math.round((rect.x + rect.width) * sx),
      bottom = Math.round((rect.y + rect.height) * sy);
    return render(screen, left, top, Math.max(1, right - left), Math.max(1, bottom - top), limit);
  }
  function render(img, x, y, w, h, limit) {
    const scale = Math.min(1, Math.sqrt(limit / Math.max(1, w * h)), 8192 / w, 8192 / h);
    const c = document.createElement('canvas');
    c.width = Math.max(1, Math.round(w * scale));
    c.height = Math.max(1, Math.round(h * scale));
    const context = c.getContext('2d');
    if (scale < 1) context.imageSmoothingQuality = 'high';
    context.drawImage(img, x, y, w, h, 0, 0, c.width, c.height);
    return c;
  }
  function blobFrom(c) {
    return new Promise((ok, fail) => {
      c.toBlob((blob) => (blob ? ok(blob) : fail(Error('图片过大，请缩小选区。'))), 'image/png');
    });
  }
  // Native messaging accepts JSON. Only materialize base64 when crossing that boundary.
  function dataURL(blob) {
    return new Promise((ok, fail) => {
      const reader = new FileReader();
      reader.onload = () => ok(reader.result);
      reader.onerror = () => fail(Error('读取图片失败。'));
      reader.readAsDataURL(blob);
    });
  }
  function download(blob, name) {
    const a = dom('a');
    a.href = URL.createObjectURL(blob);
    a.download = name;
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 30000);
  }
  function symbol(name) {
    const paths = {
      copy: 'M8 8h13v13H8zM4 15H3V3h12v1',
      folder: 'M2 5Q2 3 4 3H10L13 6H20Q22 6 22 8V18Q22 20 20 20H4Q2 20 2 18Z M2 10H22',
      collect: 'M4 5Q4 3 6 3H18Q20 3 20 5V21L12 16L4 21Z M9 9H15 M12 6V12',
      retry: 'M3 10a9 9 0 1 1 2 8M3 4v6h6',
      close: 'M6 6l12 12M18 6 6 18',
      shot: 'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6M7 12h10',
      long: 'M5 3h14v18H5z M12 7v10 M9 14l3 3 3-3',
      rows: 'M3 4h18v16H3zM3 10h18M3 15h18M10 10v10',
      images: 'M3 4h18v16H3zM4 18l6-6 4 4 3-4 4 4M8 8h1',
      links: 'M9 15l6-6M8 10l-4 4a4.3 4.3 0 0 0 6 6l4-4m-4-8 4-4a4.3 4.3 0 0 1 6 6l-4 4',
      text: 'M4 5h16M4 10h12M4 15h16M4 20h10',
      save: 'M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5',
      smart: 'M13 2 4 14h7l-1 8 10-13h-8z',
    };
    const ns = 'http://www.w3.org/2000/svg',
      icon = document.createElementNS(ns, 'svg'),
      path = document.createElementNS(ns, 'path');
    icon.setAttribute('viewBox', '0 0 24 24');
    icon.setAttribute('aria-hidden', 'true');
    path.setAttribute('d', paths[name]);
    icon.append(path);
    return icon;
  }
  function panel(data, quick, origin) {
    phase = 'show';
    host.style.setProperty('pointer-events', 'auto', 'important');
    const { links, images, shot, kind } = data;
    let screenshot, strip, stripBlob, clipped;
    const getShot = () => (screenshot ??= blobFrom(shot));
    const getLong = () => (stripBlob ??= blobFrom(strip));
    abort.signal.addEventListener(
      'abort',
      () => {
        for (const item of images) if (item.url) URL.revokeObjectURL(item.url);
        shot.width = shot.height = 1;
        if (strip) strip.width = strip.height = 1;
        scrolling?.abort();
      },
      { once: true }
    );
    let rows = data.rows,
      gridRows = null,
      gridCols = null;
    let text = data.text,
      active = 'shot',
      ocrText = '',
      language = '',
      recognizing = false;
    const bg = add(root, 'div', 'backdrop'),
      p = add(bg, 'section', 'panel');
    p.role = 'dialog';
    p.ariaLabel = 'OmniCopy 框选结果';
    p.setAttribute('aria-modal', 'true');
    const top = add(p, 'div', 'row head');
    const icon = add(top, 'img');
    icon.src = chrome.runtime.getURL('icons/48.png');
    icon.alt = '';
    add(top, 'b', '', 'OmniCopy');
    add(top, 'span', 'muted', kind);
    add(top, 'span', 'spacer');
    btn(top, '重选', retry, 'ghost').prepend(symbol('retry'));
    const privateTab = chrome.extension.inIncognitoContext;
    if (!privateTab)
      btn(
        top,
        '收集夹',
        async () => {
          try {
            const result = await msg({ action: 'openCollection' });
            if (!result.ok) throw Error(result.error);
          } catch (error) {
            say(error.message, true);
          }
        },
        'ghost open-collection'
      ).prepend(symbol('folder'));
    btn(top, '使用指南', help, 'ghost');
    const dismiss = btn(top, '', close, 'ghost');
    dismiss.ariaLabel = '关闭';
    dismiss.append(symbol('close'));
    const tabs = add(p, 'div', 'row tabs'),
      meta = add(p, 'div', 'row meta'),
      preview = add(p, 'div', 'preview');
    const bottom = add(p, 'div', 'row bottom'),
      status = add(p, 'div', 'status');
    status.role = 'status';
    const say = (s, bad = false) => {
      status.textContent = s;
      status.className = 'status' + (bad ? ' bad' : /^已/.test(s) ? ' ok' : '');
    };
    if (data.truncated) add(p, 'div', 'note', '内容较多，部分结果已省略。缩小选区可继续提取。');

    const options = [
      ['shot', '截图'],
      ['rows', '表格', rows.length],
      ['images', '图片', images.length],
      ['links', '链接', links.length],
      ['text', '文字', text ? null : 0],
    ].filter((o) => o[2] !== 0);
    const allColumns = (list) => Array(Math.max(0, ...list.map((r) => r.length))).fill(true);
    const webCols = allColumns(rows);
    let cols = webCols;
    const selected = images.map(() => true);
    const chosen = () => images.filter((_, i) => selected[i]);
    const sheet = () => rows.map((r) => cols.flatMap((show, i) => (show ? [r[i] || ''] : [])));
    const write = async (type, item) => {
      try {
        if (!navigator.clipboard?.write) throw Error('请在 HTTPS 网页使用剪贴板，或直接保存。');
        const formats = {};
        if (type === 'shot' || type === 'images') formats['image/png'] = item || getShot();
        else {
          const raw =
            type === 'rows'
              ? engine.tsv(sheet())
              : type === 'links'
                ? engine.md(links)
                : type === 'url'
                  ? links.map((a) => a[1]).join('\n')
                  : type === 'ocr'
                    ? ocrText
                    : text;
          formats['text/plain'] = new Blob([raw], { type: 'text/plain' });
          if (type === 'rows') formats['text/html'] = new Blob([engine.html(sheet())], { type: 'text/html' });
        }
        await navigator.clipboard.write([new ClipboardItem(formats)]);
        say('已复制，可以切换窗口粘贴。');
      } catch (e) {
        say(e.message || '复制失败，请保存文件。', true);
      }
    };
    let collecting = false;
    async function collect(button, name) {
      if (collecting) return;
      collecting = button.disabled = true;
      say('正在保存到本机收集夹…');
      try {
        let entry;
        if (name === 'rows') entry = { kind: name, data: sheet(), header: active !== 'grid' && data.header };
        else if (name === 'links') entry = { kind: name, data: links };
        else if (name === 'text' || name === 'ocr')
          entry = { kind: 'text', data: name === 'ocr' ? ocrText : text };
        else {
          const items = chosen();
          if (name === 'images') await data.prepare();
          if (abort.signal.aborted) return;
          const files =
            name === 'shot'
              ? [await getShot()]
              : name === 'long'
                ? [await getLong()]
                : items.map((item) => item.data);
          if (files.reduce((sum, file) => sum + file.size, 0) > 17 * 1024 * 1024)
            throw Error('图片超过 17 MB，请减少所选图片或直接下载。');
          entry = { kind: name === 'long' ? 'shot' : name, data: await Promise.all(files.map(dataURL)) };
        }
        if (abort.signal.aborted) return;
        const reply = await msg({ action: 'collect', entry });
        if (!reply.ok) throw Error(reply.error);
        const label = { rows: '表格', links: '链接', text: '文字', shot: '截图', images: '图片' }[entry.kind];
        say('已将' + label + '加入本机收集夹。可继续框选，或在收集夹合并导出。');
      } catch (error) {
        say(error.message || '收集失败，请重试。', true);
      } finally {
        collecting = button.disabled = false;
      }
    }
    let busy = false;
    async function activate(instant) {
      if (busy) return;
      busy = true;
      say(images.length ? '正在准备图片…' : '正在连接 Windows 助手…');
      try {
        const [capture] = await Promise.all([getShot(), data.prepare()]);
        if (abort.signal.aborted) return;
        const files = chosen();
        if (capture.size + files.reduce((n, i) => n + i.data.size, 0) > 18000000)
          throw Error('选区数据过大，请缩小范围或单独导出。');
        const packet = {
          shot: await dataURL(capture),
          rows: sheet().map((r) => r.map(engine.safe)),
          text: (active === 'ocr' || active === 'grid' ? ocrText : text) || ocrText || engine.md(links),
          images: await Promise.all(files.map((i) => dataURL(i.data))),
          names: files.map((i) => i.name),
        };
        const bytes = packet.shot.length + packet.images.reduce((sum, url) => sum + url.length, 0);
        if (bytes + new TextEncoder().encode(JSON.stringify([packet.rows, packet.text])).length > 24000000)
          throw Error('选区数据过大，请缩小选区或单独导出。');
        if (abort.signal.aborted) return;
        const res = await msg({ action: 'smart', packet });
        if (res.missing) {
          say('未连接 Windows 助手。请在「使用指南」中查看安装方法，也可直接复制或保存。', true);
          return;
        }
        if (!res.ok) throw Error(res.error || '无法启用智能粘贴。');
        if (instant) {
          bg.remove();
          host.style.setProperty('pointer-events', 'none', 'important');
          add(root, 'div', 'done', '智能粘贴已就绪　·　切换到目标窗口后按 Ctrl+V');
          setTimeout(() => {
            if (!abort.signal.aborted) close();
          }, 2300);
        } else say('已就绪。10 分钟内切换到目标窗口后按 Ctrl+V。重新复制或退出托盘即可结束。');
      } catch (e) {
        say(e.message, true);
      } finally {
        busy = false;
      }
    }
    function checkbox(parent, label, values, i, onChange) {
      const wrap = add(parent, 'label'),
        box = add(wrap, 'input');
      box.type = 'checkbox';
      box.checked = values[i];
      wrap.append(label);
      box.onchange = () => {
        if (!box.checked && values.filter(Boolean).length === 1) {
          box.checked = true;
          say('请至少保留一项。', true);
          return;
        }
        values[i] = box.checked;
        onChange();
      };
    }
    async function scrollCapture() {
      if (scrolling || busy || collecting || recognizing) {
        say('请等当前操作完成再截长图。', true);
        return;
      }
      const controller = new AbortController();
      scrolling = controller;
      phase = 'long';
      const bar = add(root, 'div', 'tip progress');
      const state = add(bar, 'span', '', '正在准备长图…');
      state.role = 'status';
      const stop = btn(bar, '取消 · Esc', () => controller.abort());
      document.addEventListener(
        'visibilitychange',
        () => {
          if (document.hidden) controller.abort();
        },
        { signal: controller.signal }
      );
      bg.style.display = 'none';
      stop.focus({ preventScroll: true });
      try {
        const result = await omniLongShot({
          box,
          origin,
          signal: controller.signal,
          progress: (page, total, hide) => {
            bar.style.visibility = hide ? 'hidden' : 'visible';
            if (!hide) state.textContent = '截取长图　' + page + ' / ' + total;
          },
          capture: () => msg({ action: 'capture' }),
        });
        if (abort.signal.aborted) return;
        if (strip) strip.width = strip.height = 1;
        strip = result.canvas;
        stripBlob = null;
        clipped = result.clipped;
        if (!tabs.querySelector('[data-name=long]')) {
          const button = btn(tabs, '长图', () => select('long'));
          button.dataset.name = 'long';
          button.prepend(symbol('long'));
        }
        bg.style.display = '';
        select('long');
        say(
          clipped
            ? '已达到长图上限，仅保留前段。可从后续内容继续框选。'
            : '已截到页面底部。可以滚动查看或保存长图。'
        );
      } catch (error) {
        if (!abort.signal.aborted)
          say(
            controller.signal.aborted ? '长图已取消，原选区仍保留。' : error.message,
            !controller.signal.aborted
          );
      } finally {
        controller.abort();
        scrolling = null;
        phase = 'show';
        bar.remove();
        bg.style.display = '';
        p.focus({ preventScroll: true });
      }
    }
    const describe = () => {
      const message = {
        shot: data.size + '　·　点击截图切换实际大小',
        long:
          strip &&
          strip.width + ' × ' + strip.height + ' px　·　' + (clipped ? '已达截取上限' : '滚动查看长图'),
        rows: rows.length + ' 行 × ' + cols.filter(Boolean).length + ' 列　·　点单元格编辑，勾选需要的列',
        images: '已选 ' + chosen().length + ' / ' + images.length + ' 张　·　点图复制，勾选后打包',
        links: links.length + ' 个链接　·　点击网址在新标签页打开',
        text: text.length + ' 个字符　·　可直接修改',
        ocr: '由 Windows 本机识别，请核对文字',
        grid: '根据文字位置推测的表格　·　请核对、编辑后使用',
      };
      meta.replaceChildren();
      add(meta, 'span', '', message[active]);
      add(meta, 'span', 'spacer');
      if (active === 'shot' || active === 'long') {
        const scroll = btn(meta, active === 'shot' ? '向下截长图' : '重新截取', scrollCapture, 'ghost');
        scroll.prepend(symbol('long'));
        scroll.title = '沿选区宽度，从上边缘向下截取至页底。最多 16 屏、16,000 像素高或 1,600 万像素。';
      }
      if (active === 'shot' || active === 'ocr') {
        const languages = add(meta, 'select');
        languages.ariaLabel = '识别语言';
        for (const [v, label] of [
          ['', '系统语言'],
          ['zh', '中文'],
          ['en', '英文'],
        ]) {
          const option = add(languages, 'option', '', label);
          option.value = v;
        }
        languages.value = language;
        languages.onchange = () => {
          language = languages.value;
        };
        const read = btn(
          meta,
          recognizing ? '识别中…' : '识别文字',
          async () => {
            if (recognizing) return;
            recognizing = true;
            read.disabled = true;
            read.textContent = '识别中…';
            try {
              const response = await msg({
                action: 'ocr',
                shot: await dataURL(await getShot()),
                lang: language,
              });
              if (abort.signal.aborted) return;
              if (!response.ok) throw Error(response.error || '无法识别。');
              if (!response.text?.trim()) throw Error('没有识别到文字，请尝试其他语言或更清晰的选区。');
              ocrText = response.text;
              if (!tabs.querySelector('[data-name=ocr]')) {
                const button = btn(tabs, 'OCR', () => select('ocr'));
                button.dataset.name = 'ocr';
              }
              tabs.querySelector('[data-name=grid]')?.remove();
              gridRows = response.rows?.length ? response.rows : null;
              if (gridRows) {
                gridCols = allColumns(gridRows);
                const grid = btn(tabs, '识别表格', () => select('grid'));
                grid.dataset.name = 'grid';
                grid.prepend(symbol('rows'));
              }
              select(gridRows ? 'grid' : 'ocr');
            } catch (e) {
              say(e.message, true);
            } finally {
              recognizing = false;
              describe();
            }
          },
          'ghost'
        );
        read.disabled = recognizing;
      }
      if ((active === 'rows' || active === 'grid') && cols.includes(false))
        btn(
          meta,
          '全选列',
          () => {
            cols.fill(true);
            select(active);
          },
          'ghost'
        );
      if (active === 'images' && selected.includes(false))
        btn(
          meta,
          '全选图片',
          () => {
            selected.fill(true);
            select('images');
          },
          'ghost'
        );
    };
    // This rail only moves on tab changes or a resize, never during a selection drag.
    function placeGlass() {
      const current = tabs.querySelector('[aria-pressed=true]');
      if (!current) return;
      const { offsetLeft: x, offsetTop: y, offsetWidth: w, offsetHeight: h } = current;
      for (const [key, value] of Object.entries({ x, y, w, h }))
        tabs.style.setProperty('--' + key, value + 'px');
    }
    const resize = new ResizeObserver(placeGlass);
    resize.observe(tabs);
    abort.signal.addEventListener('abort', () => resize.disconnect(), { once: true });
    function select(name) {
      active = name;
      const scanned = gridRows && (name === 'grid' || name === 'ocr');
      rows = scanned ? gridRows : data.rows;
      cols = scanned ? gridCols : webCols;
      if (name === 'grid') name = 'rows';
      preview.replaceChildren();
      bottom.replaceChildren();
      preview.scrollTop = preview.scrollLeft = 0;
      preview.dataset.mode = name;
      preview.classList.remove('zoom');
      describe();
      for (const b of tabs.children) b.setAttribute('aria-pressed', String(b.dataset.name === active));
      placeGlass();
      tabs.classList.add('slide');
      if (name === 'shot' || name === 'long') {
        const photo = name === 'shot' ? shot : strip;
        photo.className = 'shot';
        photo.ariaLabel = name === 'shot' ? '选区截图' : '网页长图';
        photo.tabIndex = 0;
        photo.setAttribute('role', 'button');
        photo.setAttribute('aria-pressed', 'false');
        photo.onclick = () => {
          photo.style.setProperty('--pixels', photo.width / window.devicePixelRatio + 'px');
          photo.setAttribute('aria-pressed', String(preview.classList.toggle('zoom')));
        };
        photo.onkeydown = (e) => {
          if (e.key === ' ' || e.key === 'Enter') {
            e.preventDefault();
            photo.click();
          }
        };
        preview.append(photo);
      } else if (name === 'images') {
        const g = add(preview, 'div', 'gallery');
        const loading = add(g, 'div', 'pending', '正在提取图片…');
        data
          .prepare()
          .then(() => {
            if (!g.isConnected) return;
            loading.remove();
            images.forEach((item, i) => {
              const fig = add(g, 'figure'),
                b = btn(fig, '', () => write('images', item.data));
              const img = add(b, 'img');
              img.src = item.url ??= URL.createObjectURL(item.data);
              img.alt = item.name;
              b.title = '复制 ' + item.name;
              const bar = add(fig, 'figcaption');
              checkbox(bar, item.mode, selected, i, describe);
              const save = btn(bar, '', () => download(item.data, item.name), 'ghost');
              save.append(symbol('save'));
              save.ariaLabel = '保存 ' + item.name;
            });
          })
          .catch((err) => {
            loading.textContent = err.message;
          });
      } else if (name === 'rows') {
        const table = add(preview, 'table'),
          head = add(table, 'tr');
        cols.forEach((_, i) => {
          let k = i + 1,
            title = '';
          while (k > 0) {
            k--;
            title = String.fromCharCode(65 + (k % 26)) + title;
            k = Math.floor(k / 26);
          }
          checkbox(add(head, 'th'), title, cols, i, () => {
            for (const tr of Array.from(table.rows).slice(1)) tr.cells[i].classList.toggle('dim', !cols[i]);
            describe();
          });
        });
        for (const r of rows) {
          const tr = add(table, 'tr');
          cols.forEach((show, i) => {
            const td = add(tr, 'td', show ? '' : 'dim', r[i] || '');
            td.title = r[i] || '';
            td.contentEditable = 'plaintext-only';
            td.spellcheck = false;
            td.onfocus = () => {
              td.dataset.before = td.textContent;
            };
            td.oninput = () => {
              r[i] = td.title = td.textContent.slice(0, 4096);
            };
            td.onkeydown = (e) => {
              if (e.isComposing) return;
              if (e.key === 'Enter') {
                e.preventDefault();
                td.blur();
              }
              if (e.key === 'Escape') {
                td.textContent = r[i] = td.title = td.dataset.before;
                td.blur();
              }
            };
          });
        }
      } else if (name === 'links') {
        for (const [title, url] of links) {
          const entry = add(preview, 'div', 'url');
          add(entry, 'span', '', title);
          const a = add(entry, 'a', '', url);
          a.href = url;
          a.target = '_blank';
          a.rel = 'noopener noreferrer';
        }
      } else {
        const area = add(preview, 'textarea');
        area.ariaLabel = '识别的文字';
        area.value = name === 'ocr' ? ocrText : text;
        area.oninput = () => {
          if (name === 'ocr') ocrText = area.value;
          else text = area.value;
          describe();
        };
      }
      const ext = {
        shot: 'png',
        long: 'png',
        rows: 'csv',
        images: 'zip',
        links: 'md',
        text: 'txt',
        ocr: 'txt',
      }[name];
      btn(bottom, '保存 ' + ext.toUpperCase(), async () => {
        try {
          if (name === 'images') await data.prepare();
          if (abort.signal.aborted) return;
          const blob =
            name === 'shot' || name === 'long'
              ? await (name === 'shot' ? getShot() : getLong())
              : name === 'images'
                ? await omniZip(chosen().map((i) => ({ name: i.name, blob: i.data })))
                : new Blob(
                    [
                      name === 'rows'
                        ? engine.csv(sheet())
                        : name === 'links'
                          ? engine.md(links)
                          : name === 'ocr'
                            ? ocrText
                            : text,
                    ],
                    { type: 'text/plain;charset=utf-8' }
                  );
          download(blob, 'OmniCopy-' + (name === 'long' ? 'long-' : '') + Date.now() + '.' + ext);
          say('已请求下载，请查看浏览器下载记录。');
        } catch (e) {
          say(e.message, true);
        }
      }).prepend(symbol('save'));
      if (name === 'rows')
        btn(bottom, '保存 XLSX', async () => {
          try {
            download(
              await omniWorkbook(sheet(), active !== 'grid' && data.header),
              'OmniCopy-' + Date.now() + '.xlsx'
            );
            say('已导出 Excel 工作簿。');
          } catch (e) {
            say('导出失败，请尝试 CSV。', true);
          }
        }).prepend(symbol('save'));
      add(bottom, 'span', 'spacer');
      if (!privateTab) {
        const keep = btn(bottom, '加入收集夹', () => collect(keep, name), 'collect');
        keep.prepend(symbol('collect'));
        keep.title = '仅保存当前标签中选中的内容和站点域名。数据留在本机，直至手动删除。';
      }
      const labels = { shot: '截图', rows: '表格', links: 'Markdown', text: '文字', ocr: '识别文字' };
      if (name === 'long') {
        btn(bottom, '复制长图', () => write('shot', getLong()), 'primary').prepend(symbol('copy'));
        say('');
        return;
      }
      if (name === 'links') btn(bottom, '复制网址', () => write('url'));
      if (name !== 'images') btn(bottom, '复制' + labels[name], () => write(name)).prepend(symbol('copy'));
      const smart = btn(bottom, '智能粘贴', () => activate(false), 'primary');
      smart.prepend(symbol('smart'));
      smart.title = '需要 Windows 助手，按目标窗口自动切换粘贴格式';
      if (!busy) say('');
    }
    for (const [id, label, count] of options) {
      const b = btn(tabs, label + (count ? ' ' + count : ''), () => select(id));
      b.dataset.name = id;
      b.prepend(symbol(id));
    }
    select(active);
    p.tabIndex = -1;
    p.focus({ preventScroll: true });
    if (quick) activate(true);
    listen(bg, 'click', (e) => {
      if (e.target === bg) close();
    });
    listen(p, 'keydown', (e) => {
      e.stopPropagation();
      if (tabs.contains(e.target) && ['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) {
        const choices = [...tabs.children];
        const index = choices.indexOf(e.target);
        const next =
          e.key === 'Home'
            ? 0
            : e.key === 'End'
              ? choices.length - 1
              : (index + (e.key === 'ArrowLeft' ? -1 : 1) + choices.length) % choices.length;
        e.preventDefault();
        choices[next].focus();
        choices[next].click();
      }
      if (e.key === 'Tab') {
        const controls = [
            ...p.querySelectorAll('button:enabled,input,a,select,textarea,.shot,[contenteditable]'),
          ],
          i = controls.indexOf(root.activeElement);
        if (e.shiftKey && i <= 0) {
          e.preventDefault();
          controls.at(-1).focus();
        }
        if (!e.shiftKey && i === controls.length - 1) {
          e.preventDefault();
          controls[0].focus();
        }
      }
    });
  }
})();

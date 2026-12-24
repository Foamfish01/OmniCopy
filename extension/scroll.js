// Isolated content script. Only an explicit "向下截长图" starts scrolling.
// Keep one decoded viewport and one bounded output canvas in memory.
(() => {
  const maxFrames = 16,
    maxHeight = 16000,
    maxPixels = 16000000;
  function delay(ms, signal) {
    return new Promise((resolve, reject) => {
      if (signal.aborted) return reject(signal.reason);
      const stop = () => {
        clearTimeout(timer);
        reject(signal.reason);
      };
      const timer = setTimeout(() => {
        signal.removeEventListener('abort', stop);
        resolve();
      }, ms);
      signal.addEventListener('abort', stop, { once: true });
    });
  }
  // Preserve inline properties (including !important) and any unrelated page edits.
  function temporary(element, styles, undo) {
    const style = element.style;
    const hadStyle = element.hasAttribute('style');
    for (const [property, value] of Object.entries(styles)) {
      const before = style.getPropertyValue(property),
        priority = style.getPropertyPriority(property);
      style.setProperty(property, value, 'important');
      undo.push(() => {
        if (style.getPropertyValue(property) !== value || style.getPropertyPriority(property) !== 'important')
          return;
        style.setProperty(property, before, priority);
        if (!hadStyle && !style.length) element.removeAttribute('style');
      });
    }
  }
  function adjustBars(box, undo) {
    // Restrict inspection to one traversal. Reset sticky bars to their normal flow
    // and suppress floating navigation rather than baking it into every frame.
    const nodes = document.body.getElementsByTagName('*'),
      changes = [];
    for (let i = 0; i < Math.min(nodes.length, 12000) && changes.length < 256; i++) {
      const el = nodes[i];
      const position = getComputedStyle(el).position;
      if (position !== 'fixed' && position !== 'sticky') continue;
      const r = el.getBoundingClientRect();
      if (!r.width || !r.height || r.right <= box.x || r.left >= box.x + box.width) continue;
      if (position === 'sticky') {
        changes.push([el, { position: 'relative', top: 'auto', bottom: 'auto' }]);
      } else if (r.height <= innerHeight * 0.45 || r.width < innerWidth * 0.33) {
        changes.push([el, { visibility: 'hidden' }]);
      }
    }
    for (const [el, styles] of changes) temporary(el, styles, undo);
  }
  async function longShot({ box, origin, signal, progress, capture }) {
    const root = document.scrollingElement;
    const { x, y, w, h, url } = origin;
    const viewport = Math.min(h, root?.clientHeight || h);
    const right = Math.min(box.x + box.width, document.documentElement.clientWidth || w);
    if (!root || !document.body || right <= box.x || viewport < 50 || root.scrollHeight <= viewport + y + 1)
      throw Error('下方没有更多页面内容。长图适用于可纵向滚动的普通网页。');
    const top = y + box.y,
      undo = [];
    const changed = () => Error('页面位置或尺寸发生了变化。请等页面稳定后重新框选。');
    function check(expected) {
      signal.throwIfAborted();
      if (document.hidden) throw Error('已切换标签页，长图已取消。');
      if (
        location.href !== url ||
        innerWidth !== w ||
        innerHeight !== h ||
        Math.abs(scrollX - x) > 1 ||
        Math.abs(scrollY - expected) > 1
      )
        throw changed();
    }
    check(y);
    const output = document.createElement('canvas');
    let done = false;
    try {
      temporary(
        root,
        { 'scroll-behavior': 'auto', 'scroll-snap-type': 'none', 'overflow-anchor': 'none' },
        undo
      );
      if (root !== document.body)
        temporary(document.body, { 'scroll-behavior': 'auto', 'scroll-snap-type': 'none' }, undo);
      adjustBars(box, undo);
      const height = root.scrollHeight;
      const end = Math.min(height, y + viewport * maxFrames);
      let pages = Math.min(maxFrames, Math.ceil((end - y) / viewport));
      let cursor = top,
        offset = 0,
        sx,
        sy,
        context,
        left,
        clipped = false;
      for (let n = 1; n <= maxFrames && cursor < end; n++) {
        const target = n === 1 ? y : Math.min(cursor, height - viewport);
        progress(n, pages, false);
        window.scrollTo({ left: x, top: target, behavior: 'instant' });
        // Stay below the browser's captureVisibleTab rate limit, including the initial crop.
        await delay(570, signal);
        check(target);
        progress(n, null, true);
        await delay(45, signal);
        check(target);
        if (height !== root.scrollHeight) throw changed();
        const reply = await capture();
        check(target);
        if (!reply?.data)
          throw Error(
            reply?.error?.includes('MAX_CAPTURE')
              ? '截图请求过于频繁，请稍后再试。'
              : reply?.error || '无法读取页面。'
          );
        const frame = new Image();
        frame.src = reply.data;
        try {
          await frame.decode();
          check(target);
          if (height !== root.scrollHeight) throw changed();
          if (n === 1) {
            sx = frame.naturalWidth / w;
            sy = frame.naturalHeight / h;
            left = Math.round(box.x * sx);
            output.width = Math.max(1, Math.round(right * sx) - left);
            const desired = Math.round(height * sy) - Math.round(top * sy);
            output.height = Math.min(
              desired,
              Math.round(end * sy) - Math.round(top * sy),
              maxHeight,
              Math.floor(maxPixels / output.width)
            );
            clipped = output.height < desired;
            if (!output.height) throw Error('无法截取这块区域，请缩小选区宽度。');
            pages = Math.min(pages, Math.ceil((Math.round(box.y * sy) + output.height) / (viewport * sy)));
            context = output.getContext('2d', { alpha: false });
            if (!context) throw Error('长图过大，请缩小选区。');
          }
          if (sx !== frame.naturalWidth / w || sy !== frame.naturalHeight / h) throw changed();
          // Work in physical pixel coordinates. The last viewport often overlaps
          // the previous one, so copy only the rows not already in the canvas.
          const from = Math.max(0, Math.round(top * sy) + offset - Math.round(scrollY * sy));
          const next = Math.min(end, scrollY + viewport);
          const rows = Math.min(
            output.height - offset,
            frame.naturalHeight - from,
            Math.round(next * sy) - Math.round(top * sy) - offset
          );
          if (rows <= 0 || next <= cursor) throw changed();
          context.drawImage(frame, left, from, output.width, rows, 0, offset, output.width, rows);
          offset += rows;
          cursor = next;
          if (offset >= output.height) break;
        } finally {
          frame.removeAttribute('src');
        }
      }
      if (!context || Math.abs(output.height - offset) > 1) throw changed();
      // A fractional zoom may round scrollHeight one physical pixel above the
      // painted bottom edge. Never leave an opaque black line in the result.
      if (offset < output.height)
        context.drawImage(output, 0, offset - 1, output.width, 1, 0, offset, output.width, 1);
      done = true;
      return { canvas: output, clipped };
    } finally {
      if (!done) output.width = output.height = 1;
      window.scrollTo({ left: x, top: y, behavior: 'instant' });
      for (const restore of undo.reverse()) restore();
    }
  }
  globalThis.omniLongShot = longShot;
})();

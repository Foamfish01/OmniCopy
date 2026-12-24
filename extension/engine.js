// Runs in the isolated world of the active tab. No network or clipboard access.
(() => {
  const norm = (s) =>
    (s ?? '')
      .replace(/[\s\u0000-\u001f]+/g, ' ')
      .trim()
      .slice(0, 4096);
  const unique = (values) => [...new Set(values.filter(Boolean))];
  const urlOf = (s) => {
    if (typeof s !== 'string' || s.length > 8192 || !/^https?:/i.test(s)) return '';
    try {
      const u = new URL(s);
      return /^https?:$/.test(u.protocol) && !u.username && !u.password ? u.href : '';
    } catch {
      return '';
    }
  };
  const pricePattern = /(?:[¥￥£€$]\s*\d[\d,.]*|\d[\d,.]*\s*(?:元|USD|CNY|RMB|EUR|GBP|JPY))(?![a-z])/i;
  // Cells beginning with spreadsheet operators are always treated as text.
  function safe(value) {
    const s = norm(value).replace(/^[\u200b-\u200f\ufeff]+/, '');
    return /^[=+@\-＝＋－＠]/.test(s) && !/^-?\d+(\.\d+)?$/.test(s) ? "'" + s : s;
  }
  const tsv = (rows) => rows.map((r) => r.map(safe).join('\t')).join('\r\n');
  const csv = (rows) =>
    '\ufeff' +
    rows.map((r) => r.map((v) => '"' + safe(v).replaceAll('"', '""') + '"').join(',')).join('\r\n');
  const md = (rows) =>
    rows.map(([label, url]) => '[' + norm(label).replace(/[\\[\]]/g, '\\$&') + '](<' + url + '>)').join('\n');
  const escapeHTML = (s) =>
    String(s).replace(
      /[&<>"']/g,
      (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]
    );
  const html = (rows) =>
    '<table>' +
    rows
      .map((r) => '<tr>' + r.map((c) => '<td>' + escapeHTML(safe(c)) + '</td>').join('') + '</tr>')
      .join('') +
    '</table>';
  function collect(box) {
    const right = box.x + box.width,
      bottom = box.y + box.height;
    const hit = (r) => r.right > box.x && r.left < right && r.bottom > box.y && r.top < bottom;
    const inside = (r) =>
      hit(r) &&
      (Math.min(right, r.right) - Math.max(box.x, r.left)) *
        (Math.min(bottom, r.bottom) - Math.max(box.y, r.top)) >
        r.width * r.height * 0.42;
    const visible = (el) => {
      const r = el.getBoundingClientRect();
      if (!r.width || !r.height || !inside(r)) return false;
      if (el.checkVisibility && !el.checkVisibility({ opacityProperty: true, visibilityProperty: true }))
        return false;
      const top = document.elementFromPoint(
        (Math.max(r.left, box.x) + Math.min(r.right, right)) / 2,
        (Math.max(r.top, box.y) + Math.min(r.bottom, bottom)) / 2
      );
      return !top || top === el || el.contains(top) || top.contains(el) || top.closest('a')?.contains(el);
    };
    const links = new Map(),
      images = [],
      lines = [],
      tables = new Map(),
      parts = [];
    const cells = 'td,th,[role=cell],[role=gridcell],[role=columnheader],[role=rowheader]';
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT, {
      acceptNode(n) {
        if (n.nodeType === 3) return n.nodeValue.trim() ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_REJECT;
        if (
          n.matches(
            'script,style,template,noscript,input,textarea,select,option,iframe,[hidden],[contenteditable="true"]'
          )
        )
          return NodeFilter.FILTER_REJECT;
        // Prune offscreen list rows before measuring thousands of text ranges.
        if (/^(LI|TR|ARTICLE|SECTION|P|DIV)$/.test(n.tagName) && n.childElementCount > 0) {
          const rect = n.getBoundingClientRect();
          if (
            rect.width &&
            rect.height &&
            !hit(rect) &&
            n.scrollHeight <= n.clientHeight + 2 &&
            n.scrollWidth <= n.clientWidth + 2
          )
            return NodeFilter.FILTER_REJECT;
        }
        return n.matches('img,a[href],' + cells) ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_SKIP;
      },
    });
    const range = document.createRange();
    // Whole ranges are cheap. Only bisect ranges that cross an edge of the selection.
    function clippedText(node, first, end) {
      range.setStart(node, first);
      range.setEnd(node, end);
      const rect = range.getBoundingClientRect();
      if (!hit(rect)) return '';
      if (rect.left >= box.x && rect.top >= box.y && rect.right <= right && rect.bottom <= bottom)
        return node.nodeValue.slice(first, end);
      if (end - first <= 1) return inside(rect) ? node.nodeValue.slice(first, end) : '';
      let mid = first + Math.floor((end - first) / 2);
      if (mid < end && /[\uDC00-\uDFFF]/.test(node.nodeValue[mid])) mid++;
      if (mid >= end) return inside(rect) ? node.nodeValue.slice(first, end) : '';
      return clippedText(node, first, mid) + clippedText(node, mid, end);
    }
    let n,
      seen = 0,
      truncated = false;
    while ((n = walker.nextNode())) {
      if (++seen > 60000 || parts.length > 1000 || lines.length > 1500) {
        truncated = true;
        break;
      }
      if (n.nodeType === 3) {
        const p = n.parentElement;
        if (!p || p.isContentEditable) continue;
        range.selectNodeContents(n);
        const r = range.getBoundingClientRect();
        if (
          !hit(r) ||
          (p.checkVisibility && !p.checkVisibility({ opacityProperty: true, visibilityProperty: true }))
        )
          continue;
        const rects = [...range.getClientRects()].filter(hit);
        if (!rects.length) continue;
        const clipped = r.left < box.x || r.top < box.y || r.right > right || r.bottom > bottom;
        if (clipped && n.length > 250000) {
          truncated = true;
          continue;
        }
        const value = clipped ? clippedText(n, 0, n.length) : n.nodeValue;
        const s = norm(value);
        const probe = rects[0];
        const cover = document.elementFromPoint(
          (Math.max(probe.left, box.x) + Math.min(probe.right, right)) / 2,
          (Math.max(probe.top, box.y) + Math.min(probe.bottom, bottom)) / 2
        );
        if (s && (!cover || p.contains(cover) || cover.contains(p) || cover.closest('a')?.contains(p))) {
          lines.push(s);
          parts.push({ el: p, s });
        }
      } else if (visible(n)) {
        if (n.matches(cells)) {
          const table = n.closest('table,[role=table],[role=grid]'),
            row = n.closest('tr,[role=row]');
          if (!row || !table) continue;
          if (!tables.has(table)) tables.set(table, new Map());
          const trs = tables.get(table);
          if (!trs.has(row)) trs.set(row, []);
          trs.get(row).push(n);
        } else if (n.matches('a[href]')) {
          const url = urlOf(n.href);
          if (url && url.length <= 4096) {
            const title = norm(n.title || n.innerText || n.querySelector('img')?.alt);
            if (!links.get(url) || n.title) links.set(url, title || url);
          }
        } else {
          const src = n.currentSrc || n.src,
            r = n.getBoundingClientRect();
          if (!src || !n.naturalWidth || r.width < 15 || r.height < 15) continue;
          if (images.length === 36) {
            truncated = true;
            continue;
          }
          if (n.closest('button') && !n.alt && r.width < 32) continue;
          images.push({ el: n, source: src, src: urlOf(src), name: n.alt || n.title || '', r });
        }
      }
    }
    const anchors = [...links].map(([url, title]) => [title, url]);
    let rows = [],
      kind = '文字';
    const table = [...tables.values()].sort((a, b) => b.size - a.size)[0];
    const first = table?.values().next().value;
    if (first && (table.size > 1 || first.length > 1)) {
      // Preserve the positions of merged cells as blanks instead of shifting values left.
      const occupied = [];
      for (const [idx, cells] of [...table.values()].entries()) {
        const row = [];
        let column = 0;
        for (const cell of cells) {
          while (occupied[column] > idx) column++;
          if (column >= 128) {
            truncated = true;
            break;
          }
          const across = Math.min(
            128 - column,
            Math.max(1, cell.colSpan || Number(cell.getAttribute('aria-colspan')) || 1)
          );
          const down =
            cell.rowSpan === 0
              ? table.size
              : Math.max(1, cell.rowSpan || Number(cell.getAttribute('aria-rowspan')) || 1);
          const value = norm(cell.innerText);
          for (let k = 0; k < across; k++) {
            row[column] = k === 0 ? value : '';
            occupied[column] = idx + down;
            column++;
          }
        }
        rows.push(row);
      }
      const width = Math.max(...rows.map((row) => row.length));
      rows = rows.map((row) => Array.from({ length: width }, (_, i) => row[i] || ''));
      kind = '原表格';
    } else {
      const records = [],
        used = new Set();
      for (const img of images) {
        let el = img.el.parentElement;
        for (let d = 0; el && d < 8 && el !== document.body; d++, el = el.parentElement) {
          if (el.querySelectorAll('img').length > 5) break;
          const bits = parts.filter((p) => el.contains(p.el));
          const inCard = images.filter((i) => el.contains(i.el));
          if (inCard.length > 1) break;
          const related = unique([el.closest('a[href]'), ...el.querySelectorAll('a[href]')]).filter((a) =>
            links.has(a.href)
          );
          const anchor = related[0],
            titleLink = related.find((a) => a.innerText.trim());
          const url = (titleLink || anchor)?.href || '';
          const text = bits.map((v) => v.s).join(' ');
          const price = text.match(pricePattern)?.[0] || '';
          const semantic = el.matches('article,li,[role=listitem],[data-omnicopy-card]');
          if (!price && !semantic && !el.matches('[class*="card" i],[class*="product" i]')) continue;
          const name = norm(
            bits.find((v) => v.el.closest('[data-title]'))?.s ||
              titleLink?.title ||
              bits.find((p) => p.el.closest('h1,h2,h3,h4,h5,h6'))?.s ||
              bits.find((p) => !pricePattern.test(p.s) && p.el.closest('a[href]'))?.s ||
              img.name ||
              (titleLink && links.get(url)?.replace(pricePattern, '')) ||
              bits.find((p) => !pricePattern.test(p.s))?.s
          );
          if (!name || used.has(el)) break;
          used.add(el);
          records.push([name, price, url, img.src]);
          break;
        }
      }
      // Many catalogues have a repeated row with a heading and price but no image.
      if (!records.length && anchors.length) {
        const cards = new Map();
        for (const { el, s } of parts) {
          const card = el.closest('article,li,[role=listitem],[data-omnicopy-card]');
          if (!card) continue;
          if (!cards.has(card)) cards.set(card, { bits: [] });
          const record = cards.get(card);
          record.bits.push(s);
          const href = el.closest('a[href]')?.href;
          if (!record.url && links.has(href)) record.url = href;
        }
        for (const { url, bits } of cards.values()) {
          if (!url) continue;
          const price = bits.join(' ').match(pricePattern)?.[0];
          if (price) records.push([links.get(url), price, url, '']);
        }
        if (records.length < anchors.length / 2) records.length = 0;
      }
      if (records.length) {
        const heads = ['标题', '价格', '链接', '图片地址'];
        const keep = heads.map((_, i) => records.some((row) => row[i]));
        rows = [heads, ...records].map((row) => row.filter((_, i) => keep[i]));
        kind = '图文卡片';
      } else if (anchors.length) {
        rows = [['标题', '链接'], ...anchors];
        kind = '链接列表';
      } else if (images.length) {
        rows = [['图片', '地址'], ...images.map((i, k) => [i.name || '图片 ' + (k + 1), i.src])];
        kind = '图片列表';
      } else rows = lines.map((s) => [s]);
    }
    const sources = new Set();
    const distinct = images.filter((item) => {
      const key = item.source;
      if (sources.has(key)) return false;
      sources.add(key);
      return true;
    });
    return {
      rows,
      header:
        kind === '原表格'
          ? first.every((cell) =>
              cell.matches(
                'th:not([scope=row],[scope=rowgroup],[role=rowheader]),[role=columnheader],thead td'
              )
            )
          : kind !== '文字',
      links: anchors,
      images: distinct,
      text: lines.join('\n').slice(0, 100000),
      kind,
      truncated,
    };
  }
  globalThis.OmniEngine = { collect, safe, tsv, csv, md, html, escapeHTML };
})();

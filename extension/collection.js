(() => {
  const $ = (selector) => document.querySelector(selector);
  const list = $('#list'),
    preview = $('#preview'),
    search = $('#search');
  const labels = { rows: '表格', links: '链接', images: '图片', shot: '截图', text: '文字' };
  const selected = new Set(),
    urls = new Map();
  let records = [],
    visible = [],
    groups = [],
    filter = 'all',
    revision = 0;
  const typeOf = (entry) => (entry.kind === 'shot' ? 'images' : entry.kind);
  const element = (parent, tag, content, cls) => {
    const el = document.createElement(tag);
    if (content !== undefined) el.textContent = content;
    if (cls) el.className = cls;
    parent.append(el);
    return el;
  };
  const say = (message, error = false) => {
    $('#status').textContent = message;
    $('#status').classList.toggle('error', error);
  };
  const fail = (error) => say(error.message || '操作未完成，请稍后重试。', true);
  const chosen = () => visible.filter((item) => selected.has(item.id));
  const describe = (item) => {
    const { kind, data } = item;
    if (kind === 'rows') return data.length + ' 行表格';
    if (kind === 'links') return data.length + ' 个链接';
    if (kind === 'text') return data.length + ' 字';
    return data.length + ' 张' + labels[kind];
  };

  // Keep a separate ordinal for repeated header names. A missing or unrecognized header
  // never consumes the first record. Such rows align by position, including OCR results.
  function merge(entries, links, options) {
    const names = [],
      columns = new Map();
    const parts = entries.map((item) => {
      const hasHeader = !links && (options.header === 'yes' || (options.header === 'auto' && item.header));
      const headings = links ? ['标题', '链接'] : hasHeader ? item.data[0] : null;
      const rows = hasHeader ? item.data.slice(1) : item.data;
      const occurrences = new Map();
      const map = headings?.map((raw, col) => {
        const title = raw.trim() || '列 ' + (col + 1);
        const n = (occurrences.get(title) || 0) + 1;
        occurrences.set(title, n);
        const key = JSON.stringify([title, n]);
        if (!columns.has(key)) {
          columns.set(key, names.length);
          names.push(title);
        }
        return columns.get(key);
      });
      return { item, rows, map };
    });
    let width = names.length,
      count = 0;
    for (const { rows, map } of parts) {
      count += rows.length;
      for (const row of rows)
        width = Math.max(width, map ? names.length + Math.max(0, row.length - map.length) : row.length);
    }
    if (width > 256 || width * count > 250000)
      throw Error('表头差异较大。请选择表头相近的项目，或改用「保留全部原始行」。');
    const namedColumns = names.length;
    while (names.length < width) names.push('列 ' + (names.length + 1));
    if (options.source) names.push('来源站点');
    const output = [names],
      seen = new Set();
    for (const { item, rows, map } of parts) {
      for (const input of rows) {
        const row = Array(width).fill('');
        input.forEach((value, col) => {
          const target = map ? (map[col] ?? namedColumns + col - map.length) : col;
          row[target] = value;
        });
        if (options.unique) {
          const key = links ? row[1] : JSON.stringify(row);
          if (seen.has(key)) continue;
          seen.add(key);
        }
        if (options.source) row.push(item.site);
        output.push(row);
      }
    }
    return { data: output, removed: count - output.length + 1 };
  }
  function build(items) {
    const options = {
      source: $('#source').checked,
      header: $('#header').value,
      unique: $('#unique').checked,
    };
    const parts = [];
    for (const kind of ['rows', 'links', 'text', 'images']) {
      const inputs = items.filter((item) => typeOf(item) === kind);
      if (!inputs.length) continue;
      if (kind === 'rows' || kind === 'links') {
        const { data, removed } = merge(inputs, kind === 'links', options);
        parts.push({ kind, data, removed, label: labels[kind] + ' · ' + (data.length - 1) + ' 行' });
      } else if (kind === 'text') {
        const data = [];
        for (const item of inputs) {
          if (data.length) data.push('\r\n\r\n');
          if (options.source) data.push(item.site + '\r\n');
          data.push(item.data);
        }
        const length = data.reduce((n, run) => n + run.length, 0);
        parts.push({ kind, data, length, label: '文字 · ' + length + ' 字' });
      } else {
        const data = [];
        for (const item of inputs) {
          for (const [index, blob] of item.data.entries()) {
            const source = options.source ? '-' + item.site.replace(/[^\w.-]/g, '').slice(0, 80) : '';
            const name = String(data.length + 1).padStart(3, '0') + '-' + labels[item.kind] + source + '.png';
            data.push({ name, blob, thumb: item.previews?.[index] || blob });
          }
        }
        parts.push({ kind, data, label: '图片 · ' + data.length + ' 张' });
      }
    }
    return parts;
  }
  function draw(group) {
    const section = element(preview, 'section');
    element(section, 'h3', group.label + (group.removed ? '　已去重 ' + group.removed + ' 行' : ''));
    if (group.kind === 'images') {
      const photos = element(section, 'div', undefined, 'photos');
      for (const { name, thumb } of group.data.slice(0, 30)) {
        const img = element(photos, 'img');
        img.loading = 'lazy';
        img.alt = name;
        img.title = name;
        if (!urls.has(thumb)) urls.set(thumb, URL.createObjectURL(thumb));
        img.src = urls.get(thumb);
      }
      if (group.data.length > 30) element(section, 'p', '预览前 30 张，打包时包含全部所选图片。', 'note');
    } else if (group.kind === 'text') {
      let start = '';
      for (const run of group.data) {
        start += run.slice(0, 6000 - start.length);
        if (start.length >= 6000) break;
      }
      element(section, 'pre', start);
      if (group.length > 6000) element(section, 'p', '预览前 6,000 字，导出时保留全文。', 'note');
    } else {
      const table = element(element(section, 'div', undefined, 'sheet'), 'table');
      const lines = Math.min(101, Math.max(3, Math.floor(2400 / Math.max(1, group.data[0].length))));
      for (const [index, row] of group.data.slice(0, lines).entries()) {
        const tr = element(table, 'tr');
        for (const value of row) element(tr, index ? 'td' : 'th', value).title = value;
      }
      if (group.data.length > lines)
        element(section, 'p', '预览前 ' + (lines - 1) + ' 行，导出时保留全部合并结果。', 'note');
    }
  }
  function resetUrls() {
    for (const url of urls.values()) URL.revokeObjectURL(url);
    urls.clear();
  }
  function update() {
    const items = chosen(),
      kinds = new Set(items.map(typeOf));
    const hasTable = kinds.has('rows'),
      tabular = hasTable || kinds.has('links');
    $('#all').disabled = !visible.length;
    $('#all').checked = !!visible.length && visible.length === items.length;
    $('#all').indeterminate = !!items.length && items.length < visible.length;
    $('#remove').disabled = !items.length;
    $('#summary').textContent = '已选 ' + items.length + ' / ' + visible.length + ' 项';
    $('#header-option').hidden = !hasTable;
    $('#unique-option').hidden = !tabular;
    $('#source-option').hidden = !items.length;
    $('#unique-option').title = '表格按整行、链接按网址去重，保留第一次出现的来源。';
    preview.replaceChildren();
    resetUrls();
    say('');
    groups = [];
    try {
      groups = build(items);
      if (!items.length) element(preview, 'p', '勾选项目后，在这里核对内容。', 'empty');
      for (const group of groups) draw(group);
    } catch (error) {
      fail(error);
    }
    const only = groups.length === 1 && groups[0];
    $('#copy').hidden = !only || only.kind === 'images';
    $('#csv').hidden = !only || !tabular;
    $('#archive').disabled = !groups.length;
    $('#archive').classList.toggle('primary', !only || only.kind === 'images');
    $('#export').hidden = !only || only.kind === 'images';
    $('#export').textContent = only.kind === 'text' ? '合并 TXT' : '合并 XLSX';
    $('#copy').textContent = tabular ? '复制表格' : '复制文字';
  }
  function render() {
    const term = search.value.trim().toLowerCase();
    visible = records.filter((item) => {
      if (filter !== 'all' && typeOf(item) !== filter) return false;
      if (!term || item.site.toLowerCase().includes(term)) return true;
      if (item.kind === 'text') return item.data.toLowerCase().includes(term);
      if (typeOf(item) === 'images') return false;
      return item.data.some((row) => row.some((cell) => cell.toLowerCase().includes(term)));
    });
    const total = records.reduce((n, row) => n + row.bytes, 0);
    const usage = total < 1048576 ? Math.ceil(total / 1024) + ' KiB' : (total / 1048576).toFixed(1) + ' MiB';
    $('#capacity').textContent =
      records.length +
      ' / ' +
      OmniShelf.limits.items +
      ' 项　·　已用 ' +
      usage +
      ' / ' +
      OmniShelf.limits.bytes / 1048576 +
      ' MiB';
    $('#empty').hidden = !!records.length;
    $('.workspace').hidden = $('.rail').hidden = !records.length;
    for (const button of document.querySelectorAll('[data-filter]'))
      button.setAttribute('aria-pressed', String(button.dataset.filter === filter));
    list.replaceChildren();
    if (!visible.length) element(list, 'p', '没有匹配的项目', 'empty');
    for (const item of visible) {
      const row = element(list, 'label');
      const box = element(row, 'input');
      box.type = 'checkbox';
      box.checked = selected.has(item.id);
      box.onchange = () => {
        if (box.checked) selected.add(item.id);
        else selected.delete(item.id);
        update();
      };
      const body = element(row, 'span');
      const first = item.header && item.data.length > 1 ? 1 : 0;
      const caption =
        item.kind === 'text'
          ? item.data.trim().slice(0, 90)
          : typeOf(item) === 'images'
            ? describe(item)
            : item.data[first].join(' · ').slice(0, 90);
      element(body, 'span', caption || describe(item)).title = caption;
      const date = new Date(item.created);
      const when =
        date.toDateString() === new Date().toDateString()
          ? date.toLocaleTimeString('zh-CN', { hour: '2-digit', minute: '2-digit' })
          : date.toLocaleDateString('zh-CN', { month: 'numeric', day: 'numeric' });
      const detail = [typeOf(item) === 'images' ? '' : describe(item), item.site, when];
      element(body, 'span', detail.filter(Boolean).join(' · '), 'detail').title =
        item.site + ' · ' + date.toLocaleString('zh-CN');
    }
    update();
  }
  async function refresh() {
    const current = ++revision;
    const next = await OmniShelf.list();
    if (current !== revision) return;
    const old = new Set(records.map((record) => record.id));
    const retained = new Set(next.map((record) => record.id));
    for (const id of selected) if (!retained.has(id)) selected.delete(id);
    for (const record of next) if (!old.has(record.id)) selected.add(record.id);
    records = next;
    if (!records.length) {
      filter = 'all';
      search.value = '';
    }
    render();
  }
  $('#all').onchange = () => {
    for (const item of visible) {
      if ($('#all').checked) selected.add(item.id);
      else selected.delete(item.id);
    }
    render();
  };
  search.oninput = render;
  $('.rail').onclick = (event) => {
    if (event.target.dataset.filter) {
      filter = event.target.dataset.filter;
      render();
    }
  };
  $('.options').onchange = update;
  function confirmDelete(items, all) {
    const ids = items.map((item) => item.id);
    if (!ids.length) return;
    const dialog = $('#confirm');
    $('#confirm-title').textContent = all ? '清空收集夹？' : '删除所选项目？';
    $('#question').textContent = '将永久删除 ' + ids.length + ' 项本机内容。此操作无法撤销。';
    dialog.returnValue = '';
    dialog.onclose = async () => {
      if (dialog.returnValue !== 'delete') return;
      try {
        await OmniShelf.remove(ids);
        await refresh();
        say('已删除 ' + ids.length + ' 项。');
      } catch (error) {
        fail(error);
      }
    };
    dialog.showModal();
  }
  $('#remove').onclick = () => confirmDelete(chosen(), false);
  $('#clear').onclick = () => confirmDelete(records, true);
  function save(blob, suffix) {
    const link = document.createElement('a');
    link.download = 'OmniCopy-' + Date.now() + '.' + suffix;
    link.href = URL.createObjectURL(blob);
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 30000);
  }
  const plain = (text) => new Blob(Array.isArray(text) ? text : [text], { type: 'text/plain;charset=utf-8' });
  async function fileFor(group) {
    if (group.kind === 'text') return { name: '文字.txt', blob: plain(group.data) };
    return { name: labels[group.kind] + '.xlsx', blob: await omniWorkbook(group.data) };
  }
  let busy = false;
  $('.controls').onclick = async (event) => {
    const button = event.target.closest('button');
    if (!button || busy || !groups.length) return;
    const snapshot = groups,
      first = groups[0];
    busy = true;
    button.disabled = true;
    try {
      if (button.id === 'copy') {
        await navigator.clipboard.writeText(
          first.kind === 'text' ? first.data.join('') : OmniEngine.tsv(first.data)
        );
        say('已复制。');
        return;
      }
      if (button.id === 'archive') {
        const files = [];
        for (const group of snapshot) {
          if (group.kind === 'images') files.push(...group.data);
          else files.push(await fileFor(group));
        }
        save(await omniZip(files), 'zip');
      } else if (button.id === 'csv') save(plain(OmniEngine.csv(first.data)), 'csv');
      else {
        const file = await fileFor(first);
        save(file.blob, first.kind === 'text' ? 'txt' : 'xlsx');
      }
      say('已请求下载，请查看浏览器下载记录。');
    } catch (error) {
      fail(error);
    } finally {
      busy = false;
      button.disabled = button.id === 'archive' && !groups.length;
    }
  };
  const changes = new BroadcastChannel(OmniShelf.channel);
  changes.onmessage = () => refresh().catch(fail);
  window.addEventListener('pageshow', () => refresh().catch(fail));
  window.addEventListener('pagehide', resetUrls);
})();

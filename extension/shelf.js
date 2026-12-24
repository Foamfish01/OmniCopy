// Executed only by the service worker and the extension's private collection page.
// No collection read operation is exposed to the content script.
(() => {
  const limits = { items: 120, bytes: 64 * 1024 * 1024, cells: 100000 };
  const channel = 'omnicopy-collection';
  function transact(mode, run) {
    return new Promise((resolve, reject) => {
      if (chrome.extension.inIncognitoContext) throw Error('隐身窗口不能使用收集夹。');
      const open = indexedDB.open(channel, 1);
      open.onupgradeneeded = () => {
        open.result.createObjectStore('entries', { keyPath: 'id', autoIncrement: true });
        open.result.createObjectStore('sizes');
      };
      open.onerror = () => reject(Error('无法打开本机收集夹，请检查浏览器存储设置。'));
      open.onsuccess = () => {
        const db = open.result;
        const tx = db.transaction(['entries', 'sizes'], mode);
        let result;
        tx.onabort = () => reject(Error('浏览器存储空间不足或操作中断，请导出后释放空间。'));
        tx.oncomplete = () => {
          if (mode === 'readwrite') {
            const changes = new BroadcastChannel(channel);
            changes.postMessage('refresh');
            changes.close();
          }
          resolve(result?.result);
        };
        try {
          result = run(tx.objectStore('entries'), tx.objectStore('sizes'), (message) => {
            reject(Error(message));
            tx.abort();
          });
        } catch (e) {
          reject(e);
          tx.abort();
        } finally {
          db.close();
        }
      };
    });
  }
  const list = () => transact('readonly', (entries) => entries.getAll());
  // Clear only the records that were shown in the confirmation dialog.
  const remove = (ids) =>
    transact('readwrite', (entries, sizes) => {
      for (const id of ids) {
        entries.delete(id);
        sizes.delete(id);
      }
    });
  function png(url) {
    const prefix = 'data:image/png;base64,';
    if (typeof url !== 'string' || !url.startsWith(prefix + 'iVBORw0KGgo')) throw Error('无效的图片。');
    const bytes = atob(url.slice(prefix.length));
    const out = new Uint8Array(bytes.length);
    for (let i = 0; i < bytes.length; i++) out[i] = bytes.charCodeAt(i);
    return new Blob([out], { type: 'image/png' });
  }
  // Thirty full-size long captures can exceed a gigabyte once decoded. Keep only
  // small previews in the gallery and preserve each original Blob for export.
  async function thumbnail(blob) {
    const header = new DataView(await blob.slice(0, 24).arrayBuffer());
    const w = header.getUint32(16),
      h = header.getUint32(20);
    if (!w || !h || w * h > 16000000) throw Error('图片尺寸无效。');
    const scale = Math.min(380 / w, 310 / h);
    if (scale >= 1) return null;
    const canvas = new OffscreenCanvas(
      Math.max(1, Math.round(w * scale)),
      Math.max(1, Math.round(h * scale))
    );
    const bitmap = await createImageBitmap(blob, { resizeWidth: canvas.width, resizeHeight: canvas.height });
    try {
      canvas.getContext('2d').drawImage(bitmap, 0, 0);
      return await canvas.convertToBlob({ type: 'image/webp', quality: 0.86 });
    } finally {
      bitmap.close();
    }
  }
  async function add({ kind, data, header }, site) {
    const entry = { site, kind, created: Date.now(), header: header === true };
    let bytes = 0,
      cells = 0;
    if (kind === 'images' || kind === 'shot') {
      if (
        !Array.isArray(data) ||
        !data.length ||
        data.length > 36 ||
        data.reduce((n, v) => n + v.length, 0) > 24 * 1024 * 1024
      )
        throw Error('图片过大，请减少图片数量或直接下载。');
      entry.data = data.map(png);
      bytes = entry.data.reduce((n, file) => n + file.size, 0);
      if (bytes > 17 * 1024 * 1024) throw Error('图片超过 17 MB，请减少所选图片或直接下载。');
      entry.previews = [];
      for (const blob of entry.data) {
        const small = await thumbnail(blob);
        entry.previews.push(small);
        bytes += small?.size || 0;
      }
    } else {
      if (kind === 'text') {
        if (typeof data !== 'string' || !data.trim()) throw Error('没有可收集的文字。');
      } else if (kind === 'rows' || kind === 'links') {
        if (
          !Array.isArray(data) ||
          !data.length ||
          data.some(
            (row) =>
              !Array.isArray(row) ||
              !row.length ||
              row.length > 128 ||
              row.some((cell) => typeof cell !== 'string' || cell.length > 32767) ||
              (kind === 'links' && (row.length !== 2 || !/^https?:\/\//i.test(row[1])))
          )
        )
          throw Error('无法保存这些行。请检查列数和单元格长度。');
        cells = data.reduce((n, row) => n + row.length, 0);
      } else throw Error('未知内容类型。');
      bytes = new TextEncoder().encode(JSON.stringify(data)).length;
      if (bytes > 2 * 1024 * 1024) throw Error('内容超过 2 MB，请缩小范围或直接下载。');
      entry.data = data;
    }
    entry.bytes = bytes;
    // Check budgets and insert in one transaction, including when two tabs save at once.
    return transact('readwrite', (entries, sizes, fail) => {
      const check = sizes.getAll();
      check.onsuccess = () => {
        const records = check.result;
        if (
          records.length >= limits.items ||
          records.reduce((n, r) => n + r.bytes, bytes) > limits.bytes ||
          records.reduce((n, r) => n + r.cells, cells) > limits.cells
        ) {
          fail('收集夹已达容量上限。请打开收集夹，导出并删除不需要的项目。');
          return;
        }
        const put = entries.add(entry);
        put.onsuccess = () => sizes.add({ bytes, cells }, put.result);
      };
    });
  }
  globalThis.OmniShelf = { list, remove, add, channel, limits };
})();

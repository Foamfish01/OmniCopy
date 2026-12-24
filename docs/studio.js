(() => {
  'use strict';
  const $ = (selector) => document.querySelector(selector);
  const canvas = $('#preview'),
    sheet = $('.sheet'),
    viewport = $('.viewport');
  const notice = $('#notice'),
    items = $('#items'),
    modes = ['vertical', 'horizontal'];
  const edges = ['top', 'bottom', 'left', 'right'];
  const maxPixels = 32_000_000,
    maxSide = 16_384,
    maxImages = 24;
  const reset = { top: 0, bottom: 0, left: 0, right: 0 };
  const empty = () => ({ layers: [], active: 0, vertical: true, gap: 0 });
  let state = empty(),
    layout,
    timer,
    drawing,
    drag,
    queued = 0;
  let masking = false,
    zoom = false,
    busy = false;
  const undo = [],
    redo = [];
  const pressed = (el, on) => el.setAttribute('aria-pressed', String(on));
  const cap = (n, max) => Math.min(max, Math.max(0, n));

  function say(message, duration = 3000) {
    clearTimeout(timer);
    notice.textContent = message;
    notice.hidden = !message;
    if (duration)
      timer = setTimeout(() => {
        notice.hidden = true;
      }, duration);
  }
  function setBusy(value) {
    busy = value;
    $('.editor').inert = $('.outputs').inert = $('.welcome').inert = value;
  }

  // Snapshots share decoded images. Only metadata changes when editing a layer.
  function commit(next) {
    undo.push(state);
    if (undo.length > 50) undo.shift();
    redo.length = 0;
    state = next;
    update();
  }
  function step(from, to) {
    if (!from.length || busy || drag || drawing) return;
    to.push(state);
    state = from.pop();
    update();
  }
  function resetAll() {
    undo.length = redo.length = 0;
    state = empty();
    masking = zoom = false;
    update();
    say('');
  }
  const width = (layer) => layer.img.naturalWidth - layer.left - layer.right;
  const height = (layer) => layer.img.naturalHeight - layer.top - layer.bottom;
  function positions(gap) {
    const { layers, vertical } = state;
    const cross = Math.max(...layers.map(vertical ? width : height));
    let offset = 0;
    const boxes = layers.map((layer) => {
      const w = width(layer),
        h = height(layer);
      const x = vertical ? Math.floor((cross - w) / 2) : offset;
      const y = vertical ? offset : Math.floor((cross - h) / 2);
      offset += (vertical ? h : w) + gap;
      return { x, y, w, h, layer };
    });
    const w = vertical ? cross : offset - gap,
      h = vertical ? offset - gap : cross;
    return { boxes, w, h, valid: w <= maxSide && h <= maxSide && w * h <= maxPixels };
  }
  // Masks are stored in source pixel coordinates, independent of position and scale.
  function paintLayer(ctx, layer, x, y, w, h) {
    const sw = width(layer),
      sh = height(layer);
    ctx.clearRect(x, y, w, h);
    ctx.drawImage(layer.img, layer.left, layer.top, sw, sh, x, y, w, h);
    ctx.fillStyle = '#0f1621';
    for (const mask of layer.masks) {
      const left = Math.floor((cap(mask.left - layer.left, sw) * w) / sw);
      const top = Math.floor((cap(mask.top - layer.top, sh) * h) / sh);
      const right = Math.ceil((cap(mask.right - layer.left, sw) * w) / sw);
      const bottom = Math.ceil((cap(mask.bottom - layer.top, sh) * h) / sh);
      if (right > left && bottom > top) ctx.fillRect(x + left, y + top, right - left, bottom - top);
    }
  }
  function compose(target, w, h) {
    target.width = w;
    target.height = h;
    const ctx = target.getContext('2d');
    if (!ctx || ctx.isContextLost?.()) throw Error('画布超出浏览器可用内存，请减少图片数量。');
    ctx.fillStyle = '#fff';
    ctx.fillRect(0, 0, w, h);
    const px = (n) => Math.round((n * w) / layout.w),
      py = (n) => Math.round((n * h) / layout.h);
    for (const box of layout.boxes) {
      const x = px(box.x),
        y = py(box.y),
        bw = px(box.x + box.w) - x,
        bh = py(box.y + box.h) - y;
      if (bw && bh) paintLayer(ctx, box.layer, x, y, bw, bh);
    }
  }
  function preview() {
    queued = 0;
    if (!layout) return;
    const { w, h } = layout;
    const dpr = devicePixelRatio || 1;
    const fit = Math.min((viewport.clientWidth - 34) / w, (viewport.clientHeight - 36) / h, 1);
    const scale = zoom ? 1 / dpr : Math.max(fit, 0.0001);
    sheet.style.width = Math.max(1, w * scale) + 'px';
    sheet.style.height = Math.max(1, h * scale) + 'px';
    const ratio = zoom ? 1 : Math.min(1, scale * dpr, Math.sqrt(3_000_000 / (w * h)));
    compose(canvas, Math.max(1, Math.round(w * ratio)), Math.max(1, Math.round(h * ratio)));
  }
  function schedulePreview() {
    if (!queued) queued = requestAnimationFrame(preview);
  }
  new ResizeObserver(schedulePreview).observe(viewport);
  function updateLayout(gap = state.gap) {
    layout = positions(gap);
    if (!layout.valid) zoom = false;
    $('#dimensions').textContent = layout.w + ' × ' + layout.h + ' px';
    $('#dimensions').classList.toggle('over', !layout.valid);
    $('#hint').textContent = !layout.valid
      ? '请裁小到 3200 万像素以内，单边最长 16384 px'
      : masking
        ? '拖动覆盖隐私，按 Esc 退出遮挡'
        : '点击图片选中对应图层';
    $('#save-png').disabled = $('#copy').disabled = $('#zoom').disabled = !layout.valid;
    viewport.classList.toggle('masking', masking);
    pressed($('#redact'), masking);
    pressed($('#zoom'), zoom);
    $('#zoom').textContent = zoom ? '适应' : '1∶1';
    $('#gap').value = gap + ' px';
    schedulePreview();
  }
  function drawList() {
    items.replaceChildren();
    state.layers.forEach((layer, index) => {
      const li = $('#item').content.firstElementChild.cloneNode(true);
      li.dataset.index = index;
      li.querySelector('b').textContent = layer.name;
      li.querySelector('small').textContent =
        width(layer) + ' × ' + height(layer) + (layer.masks.length ? ' · 已遮挡' : '');
      const thumb = li.querySelector('canvas');
      const scale = Math.min(76 / width(layer), 76 / height(layer));
      const w = Math.max(1, Math.round(scale * width(layer))),
        h = Math.max(1, Math.round(scale * height(layer)));
      paintLayer(thumb.getContext('2d'), layer, (76 - w) >> 1, (76 - h) >> 1, w, h);
      li.querySelector('.select').title = layer.name;
      li.querySelector('.select').onclick = () => select(index);
      li.querySelector('.before').disabled = index === 0;
      li.querySelector('.before').onclick = () => move(index, index - 1);
      li.querySelector('.after').disabled = index === state.layers.length - 1;
      li.querySelector('.after').onclick = () => move(index, index + 1);
      li.querySelector('.remove').onclick = () => {
        const layers = state.layers.filter((_, i) => index !== i);
        if (!layers.length) {
          $('#clear').click();
          return;
        }
        const active = state.active > index ? state.active - 1 : Math.min(state.active, layers.length - 1);
        commit({ ...state, layers, active });
      };
      items.append(li);
    });
  }
  function select(index) {
    state = { ...state, active: index };
    const layer = state.layers[index];
    for (const [i, li] of [...items.children].entries()) {
      li.classList.toggle('chosen', i === index);
      li.querySelector('.select').setAttribute('aria-current', String(i === index));
    }
    const active = items.children[index];
    if (active.offsetTop < items.scrollTop) items.scrollTop = active.offsetTop;
    const bottom = active.offsetTop + active.offsetHeight;
    if (bottom > items.scrollTop + items.clientHeight) items.scrollTop = bottom - items.clientHeight;
    $('#trim-name').textContent = '第 ' + (index + 1) + ' 张裁边 · px';
    $('#restore').disabled = edges.every((edge) => layer[edge] === 0);
    for (const edge of edges) {
      const field = $('#' + edge);
      field.value = layer[edge];
      field.max = layer[edge] + (edge === 'left' || edge === 'right' ? width(layer) : height(layer)) - 1;
    }
  }
  function update() {
    const count = state.layers.length;
    $('#rubber').hidden = true;
    drawing = null;
    $('.editor').hidden = $('.outputs').hidden = !count;
    $('.welcome').hidden = !!count;
    if (!count) {
      layout = null;
      items.replaceChildren();
      canvas.width = canvas.height = 1;
      return;
    }
    $('#count').textContent = '图片 · ' + count;
    $('#undo').disabled = !undo.length;
    $('#redo').disabled = !redo.length;
    $('#space').value = state.gap;
    $('#dedup').disabled = count < 2;
    modes.forEach((mode, i) => pressed($('#' + mode), state.vertical === (i === 0)));
    drawList();
    select(state.active);
    updateLayout();
  }

  // Decoding never sends a file or a path over the network. Revoke object URLs immediately.
  async function openImage(input, remaining) {
    const img = new Image();
    img.decoding = 'async';
    const file = input instanceof File;
    if (file) {
      if (input.size > 25 * 1024 * 1024) throw Error('单张图片最大 25 MB');
      const bytes = new Uint8Array(await input.slice(0, 12).arrayBuffer());
      const matches = (s, i = 0) => [...s].every((c, n) => bytes[i + n] === c.charCodeAt(0));
      if (
        !(matches('\x89PNG\r\n\x1a\n') || matches('\xff\xd8\xff') || (matches('RIFF') && matches('WEBP', 8)))
      )
        throw Error('仅支持 PNG、JPEG 和 WebP');
    }
    const url = file ? URL.createObjectURL(input) : input.src;
    try {
      await new Promise((resolve, reject) => {
        img.onload = resolve;
        img.onerror = () => reject(Error('图片无法读取'));
        img.src = url;
      });
      if (!img.naturalWidth || !img.naturalHeight || Math.max(img.naturalWidth, img.naturalHeight) > maxSide)
        throw Error('图片单边最长 16384 px');
      if (img.naturalWidth * img.naturalHeight > remaining) throw Error('图片总量超过 3200 万像素');
      try {
        await img.decode();
      } catch {
        throw Error('图片无法读取');
      }
      return { ...reset, name: input.name || '粘贴的图片', img, masks: [] };
    } finally {
      if (file) URL.revokeObjectURL(url);
    }
  }
  async function add(inputs) {
    if (!inputs.length || busy || drawing || drag || $('#confirm').open) return;
    setBusy(true);
    const layers = state.layers.slice(),
      start = layers.length;
    const failures = [];
    let used = layers.reduce((n, layer) => n + layer.img.naturalWidth * layer.img.naturalHeight, 0);
    try {
      for (const [i, input] of inputs.entries()) {
        if (layers.length >= maxImages) {
          failures.push('最多 24 张');
          break;
        }
        say('正在读取 ' + (i + 1) + ' / ' + inputs.length, 0);
        try {
          const layer = await openImage(input, maxPixels - used);
          const pixels = layer.img.naturalWidth * layer.img.naturalHeight;
          used += pixels;
          layers.push(layer);
        } catch (error) {
          failures.push(error.message);
        }
      }
      if (layers.length > start) {
        // Keep undo history when adding images, but do not retain deleted source buffers.
        const live = new Set(layers.map((layer) => layer.img));
        if (undo.some((s) => s.layers.some((l) => !live.has(l.img)))) undo.length = 0;
        const next = { ...state, layers, active: start };
        zoom = masking = false;
        if (start) commit(next);
        else {
          state = next;
          update();
        }
      }
      const skipped = inputs.length - layers.length + start;
      say(failures.length ? '跳过 ' + skipped + ' 张，' + [...new Set(failures)].join('，') : '', 4800);
    } finally {
      setBusy(false);
    }
  }
  const sample = () =>
    add([
      { name: '晴日海湾', src: 'art/bay.svg' },
      { name: '落日沙丘', src: 'art/dune.svg' },
      { name: '松林来信', src: 'art/forest.svg' },
    ]);
  $('#browse').onclick = $('#add').onclick = () => $('#files').click();
  $('#files').onchange = (e) => {
    add([...e.target.files]);
    e.target.value = '';
  };
  $('#sample').onclick = sample;
  window.addEventListener('paste', (event) => {
    const files = [...(event.clipboardData?.files || [])];
    if (files.length) {
      event.preventDefault();
      add(files);
    }
  });
  window.addEventListener('dragover', (event) => {
    event.preventDefault();
    if (event.dataTransfer.types.includes('Files') && !busy) $('#drop').hidden = false;
  });
  window.addEventListener('dragleave', (e) => {
    if (!e.relatedTarget) $('#drop').hidden = true;
  });
  window.addEventListener('drop', (event) => {
    event.preventDefault();
    $('#drop').hidden = true;
    add([...event.dataTransfer.files]);
  });
  $('#clear').onclick = () => {
    $('#confirm').returnValue = '';
    $('#confirm').showModal();
  };
  $('#confirm').onclose = () => {
    if ($('#confirm').returnValue === 'clear') resetAll();
  };

  function move(from, to) {
    if (from === to || to < 0 || to >= state.layers.length) return;
    const layers = state.layers.slice();
    layers.splice(to, 0, ...layers.splice(from, 1));
    commit({ ...state, layers, active: to });
  }
  items.onpointerdown = (event) => {
    if (!event.target.closest('.handle') || event.button !== 0 || drag) return;
    event.preventDefault();
    const from = Number(event.target.closest('li').dataset.index);
    drag = { id: event.pointerId, from, to: from };
    items.setPointerCapture(drag.id);
    document.body.classList.add('sorting');
  };
  items.onpointermove = (e) => {
    if (drag?.id !== e.pointerId) return;
    const rect = items.getBoundingClientRect();
    if (e.clientY < rect.top + 17) items.scrollTop -= 11;
    if (e.clientY > rect.bottom - 17) items.scrollTop += 11;
    const y = Math.max(rect.top + 2, Math.min(e.clientY, rect.bottom - 2));
    const over = document.elementFromPoint(rect.left + 30, y)?.closest('li');
    if (!over || !items.contains(over)) return;
    items.children[drag.to].classList.remove('target');
    drag.to = Number(over.dataset.index);
    over.classList.add('target');
  };
  function stopDrag(e) {
    if (drag?.id !== e.pointerId) return;
    const { from, to } = drag;
    drag = null;
    items.querySelector('.target')?.classList.remove('target');
    document.body.classList.remove('sorting');
    if (e.type === 'pointerup') move(from, to);
  }
  items.onpointerup = items.onlostpointercapture = items.onpointercancel = stopDrag;
  modes.forEach(
    (mode, i) =>
      ($('#' + mode).onclick = () => {
        if (state.vertical !== (i === 0)) commit({ ...state, vertical: i === 0 });
      })
  );
  $('#space').oninput = (event) => updateLayout(event.target.valueAsNumber);
  $('#space').onchange = (e) => commit({ ...state, gap: e.target.valueAsNumber });
  function edit(values) {
    const layers = state.layers.slice(),
      index = state.active;
    layers[index] = { ...layers[index], ...values };
    commit({ ...state, layers });
  }
  $('#restore').onclick = () => edit(reset);
  for (const edge of edges) {
    const field = $('#' + edge);
    field.onchange = () => {
      const n = Math.round(cap(field.valueAsNumber || 0, Number(field.max)));
      field.value = n;
      if (n !== state.layers[state.active][edge]) edit({ [edge]: n });
    };
    field.onkeydown = (event) => {
      if (event.key === 'Enter') field.blur();
    };
  }
  $('#undo').onclick = () => step(undo, redo);
  $('#redo').onclick = () => step(redo, undo);
  $('#zoom').onclick = () => {
    zoom = !zoom;
    updateLayout();
  };
  $('#redact').onclick = () => {
    masking = !masking;
    updateLayout();
  };
  window.addEventListener('keydown', (e) => {
    if (busy || $('#confirm').open || !layout || drag) return;
    if (e.key === 'Escape') {
      masking = false;
      drawing = null;
      $('#rubber').hidden = true;
      updateLayout();
    }
    if ((e.ctrlKey || e.metaKey) && e.target.type !== 'number') {
      const key = e.key.toLowerCase();
      if (key === 'z' || key === 'y') {
        e.preventDefault();
        key === 'z' && !e.shiftKey ? step(undo, redo) : step(redo, undo);
      }
    }
  });
  function point(e) {
    const box = canvas.getBoundingClientRect();
    return {
      x: cap(((e.clientX - box.left) * layout.w) / box.width, layout.w),
      y: cap(((e.clientY - box.top) * layout.h) / box.height, layout.h),
    };
  }
  canvas.onpointerdown = (e) => {
    if (e.button !== 0 || drawing) return;
    const { x, y } = point(e);
    if (!masking) {
      const index = layout.boxes.findIndex(
        (box) => x >= box.x && x < box.x + box.w && y >= box.y && y < box.y + box.h
      );
      if (index >= 0) select(index);
      return;
    }
    drawing = { x, y, id: e.pointerId };
    canvas.setPointerCapture(e.pointerId);
  };
  canvas.onpointermove = (e) => {
    if (drawing?.id !== e.pointerId) return;
    const { x, y } = point(e);
    const rubber = $('#rubber');
    rubber.hidden = false;
    Object.assign(rubber.style, {
      left: (100 * Math.min(drawing.x, x)) / layout.w + '%',
      top: (100 * Math.min(drawing.y, y)) / layout.h + '%',
      width: (100 * Math.abs(drawing.x - x)) / layout.w + '%',
      height: (100 * Math.abs(drawing.y - y)) / layout.h + '%',
    });
  };
  function finishMask(e) {
    if (drawing?.id !== e.pointerId) return;
    const { x, y } = point(e),
      start = drawing;
    drawing = null;
    $('#rubber').hidden = true;
    if (e.type !== 'pointerup' || Math.abs(start.x - x) < 1 || Math.abs(start.y - y) < 1) return;
    const layers = layout.boxes.map(({ x: px, y: py, w, h, layer }) => {
      const left = layer.left + Math.floor(cap(Math.min(start.x, x) - px, w));
      const right = layer.left + Math.ceil(cap(Math.max(start.x, x) - px, w));
      const top = layer.top + Math.floor(cap(Math.min(start.y, y) - py, h));
      const bottom = layer.top + Math.ceil(cap(Math.max(start.y, y) - py, h));
      if (left >= right || top >= bottom) return layer;
      return { ...layer, masks: [...layer.masks, { left, top, right, bottom }] };
    });
    if (layers.some((layer, i) => layer !== state.layers[i])) commit({ ...state, layers });
  }
  canvas.onpointerup = canvas.onlostpointercapture = canvas.onpointercancel = finishMask;

  // Rotate horizontal strips into the same coordinate system as vertical ones.
  // Hash a sparse sample of each line first, then verify all original pixels.
  function strip(layer, length, tail, sparse) {
    const vertical = state.vertical;
    const across = vertical ? width(layer) : height(layer);
    const along = vertical ? height(layer) : width(layer);
    const start = tail ? along - length : 0;
    const temp = document.createElement('canvas');
    const count = sparse ? Math.min(across, 64) : across;
    temp.width = count;
    temp.height = length;
    try {
      const ctx = temp.getContext('2d', { willReadFrequently: true });
      ctx.imageSmoothingEnabled = false;
      if (vertical)
        ctx.drawImage(layer.img, layer.left, layer.top + start, across, length, 0, 0, count, length);
      else {
        ctx.transform(0, 1, 1, 0, 0, 0);
        ctx.drawImage(layer.img, layer.left + start, layer.top, length, across, 0, 0, length, count);
      }
      const pixels = new Uint32Array(ctx.getImageData(0, 0, count, length).data.buffer);
      if (!sparse) return pixels;
      const hashes = new Uint32Array(length);
      for (let i = 0; i < length; i++) {
        let hash = 2166136261;
        for (let k = i * count; k < (i + 1) * count; k++) hash = Math.imul(hash ^ pixels[k], 16777619);
        hashes[i] = hash;
      }
      return hashes;
    } finally {
      temp.width = temp.height = 1;
    }
  }
  function overlap(first, next) {
    const across = state.vertical ? width : height,
      along = state.vertical ? height : width;
    const size = across(first);
    if (size !== across(next) || size < 16 || first.masks.length || next.masks.length) return 0;
    const n = Math.min(along(first), along(next), 4096, Math.floor(2_000_000 / size));
    if (n < 16) return 0;
    const a = strip(first, n, true, true),
      b = strip(next, n, false, true);
    // Prefix function. A second plausible match usually means a repeated list or pattern.
    const prefix = new Uint32Array(n);
    function advance(matched, key) {
      while (matched && b[matched] !== key) matched = prefix[matched - 1];
      return matched + Number(b[matched] === key);
    }
    for (let i = 1; i < n; i++) prefix[i] = advance(prefix[i - 1], b[i]);
    let length = 0;
    for (const key of a) length = advance(length, key);
    if (length < 16 || length >= along(first) || length >= along(next) || prefix[length - 1] >= 16) return 0;
    const unique = new Set(b.subarray(0, length));
    if (unique.size < Math.max(10, length * 0.12)) return 0;
    const bottom = strip(first, length, true, false),
      top = strip(next, length, false, false);
    return bottom.every((pixel, i) => pixel === top[i]) ? length : 0;
  }
  $('#dedup').onclick = async () => {
    if (busy || state.layers.length < 2) return;
    setBusy(true);
    const layers = state.layers.slice();
    const edge = state.vertical ? 'top' : 'left';
    let removed = 0;
    try {
      for (let i = 1; i < layers.length; i++) {
        say('正在比对第 ' + i + ' 处接缝…', 0);
        await new Promise((resolve) => requestAnimationFrame(resolve));
        const amount = overlap(layers[i - 1], layers[i]);
        if (amount) {
          layers[i] = { ...layers[i], [edge]: layers[i][edge] + amount };
          removed += amount;
        }
      }
      if (removed) {
        commit({ ...state, layers });
        say('已裁掉 ' + removed + ' px 重叠，检查接缝后再保存。');
      } else say('未找到可靠重叠。请检查顺序、图片宽高，或手动裁边。', 4500);
    } catch {
      say('当前图片无法自动比对，请手动裁边。');
    } finally {
      setBusy(false);
    }
  };

  async function png() {
    if (!layout?.valid) throw Error('输出尺寸过大，请先裁边或减少图片。');
    const out = document.createElement('canvas');
    try {
      compose(out, layout.w, layout.h);
      return await new Promise((resolve, reject) =>
        out.toBlob(
          (blob) => (blob ? resolve(blob) : reject(Error('导出失败，请减少图片数量。'))),
          'image/png'
        )
      );
    } finally {
      out.width = out.height = 1;
    }
  }
  async function output(copy) {
    if (!layout || busy) return;
    setBusy(true);
    say('正在生成 PNG…', 0);
    try {
      if (copy) {
        try {
          if (!navigator.clipboard?.write || !window.ClipboardItem) throw Error('unavailable');
          // Pass the promise while the click still has user activation.
          await navigator.clipboard.write([new ClipboardItem({ 'image/png': png() })]);
          say('已复制图片');
        } catch {
          say('浏览器无法复制图片，请点击「保存 PNG」。');
        }
      } else {
        const blob = await png();
        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = 'OmniCopy-' + Date.now() + '.png';
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 30000);
        say('已生成 PNG，请查看浏览器下载记录。');
      }
    } catch (error) {
      say(error.message);
    } finally {
      setBusy(false);
    }
  }
  $('#save-png').onclick = () => output(false);
  $('#copy').onclick = () => output(true);
  function loadSample() {
    if (!state.layers.length && location.hash === '#sample') sample();
  }
  window.addEventListener('hashchange', loadSample);
  loadSample();
})();

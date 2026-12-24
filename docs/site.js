(() => {
  const $ = (selector) => document.querySelector(selector);
  const $$ = (selector) => [...document.querySelectorAll(selector)];
  const tiles = $('.tiles');
  const cards = $$('.tiles a');
  const tabs = $$('[data-tab]');
  const output = $('.result');
  const count = $('#count');
  const copy = $('.copy');
  const data = cards.map((a) => ({
    img: a.querySelector('img'),
    link: a.href,
    title: a.querySelector('b').textContent,
    price: a.querySelector('em').textContent.slice(1),
  }));
  let selected = [0, 1, 2],
    mode = 'sheet',
    drag = null;
  const chosen = () => selected.map((i) => data[i]);
  const add = (parent, tag, text) => {
    const el = document.createElement(tag);
    if (text) el.textContent = text;
    parent.append(el);
    return el;
  };
  function save(blob, name) {
    const link = document.createElement('a');
    link.href = URL.createObjectURL(blob);
    link.download = name;
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 10000);
  }
  const columns = ['海报名称', '价格 / 元', '商品页'];
  const rows = () => [columns, ...chosen().map((d) => [d.title, d.price, d.link])];
  function shot() {
    const canvas = add(output, 'canvas');
    canvas.width = selected.length * 320 + 20;
    canvas.height = 414;
    const g = canvas.getContext('2d');
    g.fillStyle = 'white';
    g.fillRect(0, 0, canvas.width, canvas.height);
    for (const [i, d] of chosen().entries()) {
      g.drawImage(d.img, 20 + i * 320, 20, 300, 350);
      g.font = 'bold 20px "Microsoft YaHei", sans-serif';
      g.fillStyle = '#101936';
      g.fillText(d.title, 20 + i * 320, 400);
      g.font = '20px Arial';
      g.fillText('¥' + d.price, 274 + i * 320, 400);
    }
  }
  function render() {
    cards.forEach((a, i) => a.setAttribute('aria-pressed', String(selected.includes(i))));
    tabs.forEach((b) => b.setAttribute('aria-pressed', String(b.dataset.tab === mode)));
    output.replaceChildren();
    count.textContent = '已选 ' + selected.length + ' 张海报';
    copy.querySelector('span').textContent = {
      sheet: '复制表格',
      shot: '复制截图',
      urls: '复制链接',
      files: '保存图片包',
    }[mode];
    copy.querySelector('use').setAttribute('href', mode === 'files' ? '#dl' : '#copy');
    if (mode === 'sheet') {
      const table = add(output, 'table'),
        head = add(table, 'thead'),
        line = add(head, 'tr');
      columns.forEach((name) => add(line, 'th', name));
      const body = add(table, 'tbody');
      chosen().forEach((d) => {
        const tr = add(body, 'tr');
        add(tr, 'td', d.title);
        add(tr, 'td', d.price);
        const a = add(add(tr, 'td'), 'a', '查看海报');
        a.href = d.img.src;
        a.target = '_blank';
        a.rel = 'noopener';
      });
    } else if (mode === 'shot') shot();
    else if (mode === 'files') {
      const gallery = add(output, 'div');
      gallery.className = 'gallery';
      chosen().forEach((d) => {
        const file = add(gallery, 'a');
        file.download = d.title + '.svg';
        file.href = d.img.src;
        const img = add(file, 'img');
        img.src = d.img.src;
        img.alt = d.title;
        file.append(file.download);
      });
    } else {
      const list = add(output, 'div');
      list.className = 'urls';
      chosen().forEach((d) => {
        const link = add(list, 'a', d.title + '　' + new URL(d.link).hash);
        link.href = d.link;
      });
    }
  }
  function toggle(i) {
    if (selected.includes(i)) {
      if (selected.length === 1) {
        count.textContent = '至少保留一张海报';
        return;
      }
      selected = selected.filter((v) => v !== i);
    } else selected = [...selected, i].sort();
    render();
  }
  tabs.forEach(
    (b) =>
      (b.onclick = () => {
        mode = b.dataset.tab;
        render();
      })
  );
  cards.forEach((a, i) => {
    a.onclick = (e) => {
      e.preventDefault();
      if (!e.detail) toggle(i);
    };
    a.onkeydown = (e) => {
      if (e.key === ' ') {
        e.preventDefault();
        toggle(i);
      }
    };
  });
  tiles.onpointerdown = (e) => {
    const start = cards.indexOf(e.target.closest('a'));
    if (e.button !== 0 || start === -1 || drag) return;
    tiles.setPointerCapture(e.pointerId);
    drag = {
      start,
      id: e.pointerId,
      moved: false,
      old: selected,
      edges: cards.map((card) => card.getBoundingClientRect().right),
    };
  };
  tiles.onpointermove = (e) => {
    if (!drag || drag.id !== e.pointerId) return;
    const hit = drag.edges.findIndex((right) => right >= e.clientX);
    const end = hit < 0 ? 2 : hit;
    if (end !== drag.start) drag.moved = true;
    if (drag.moved && drag.end !== end) {
      drag.end = end;
      selected = cards
        .map((a, i) => i)
        .filter((i) => i >= Math.min(end, drag.start) && i <= Math.max(end, drag.start));
      render();
    }
  };
  tiles.onpointerup = (e) => {
    if (drag && e.pointerId === drag.id) {
      if (!drag.moved) toggle(drag.start);
      drag = null;
    }
  };
  tiles.onpointercancel = () => {
    if (drag) {
      selected = drag.old;
      drag = null;
      render();
    }
  };
  copy.onclick = async () => {
    const text = rows()
      .map((r) => r.join('\t'))
      .join('\r\n');
    const urls = chosen()
      .map((d) => d.link)
      .join('\n');
    try {
      if (mode === 'files') {
        const items = await Promise.all(
          chosen().map(async (d) => {
            const res = await fetch(d.img.src);
            if (!res.ok) throw Error('Image unavailable');
            return { name: d.title + '.svg', blob: await res.blob() };
          })
        );
        save(await omniZip(items), 'OmniCopy-posters.zip');
        count.textContent = '已请求下载 ZIP';
        return;
      }
      if (mode === 'shot') {
        const blob = new Promise((ok, fail) =>
          output.querySelector('canvas').toBlob((v) => (v ? ok(v) : fail()))
        );
        await navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]);
      } else await navigator.clipboard.writeText(mode === 'sheet' ? text : urls);
      count.textContent = '已复制，试着粘贴吧';
    } catch {
      if (mode === 'files') {
        count.textContent = '请点各张图片单独下载';
        return;
      }
      if (mode === 'shot')
        output.querySelector('canvas').toBlob((b) => {
          if (b) save(b, 'posters.png');
        });
      else if (mode === 'sheet') save(await omniWorkbook(rows()), 'OmniCopy.xlsx');
      else save(new Blob([urls]), 'OmniCopy.txt');
      count.textContent = '无法复制，已改为下载';
    }
  };
  $$('[data-address]').forEach(
    (b) =>
      (b.onclick = async () => {
        const s = b.dataset.address;
        try {
          await navigator.clipboard.writeText(s);
          $('#address-note').textContent = '已复制，请粘贴到地址栏打开。';
        } catch {
          $('#address-note').textContent = s;
        }
      })
  );
  const movie = $('#movie'),
    video = movie.querySelector('video');
  $('#watch').onclick = () => {
    movie.showModal();
    if (!video.hidden) {
      video.currentTime = 0;
      video.play().catch(() => {});
    }
  };
  video.querySelector('source').addEventListener('error', () => {
    video.hidden = true;
    const fallback = movie.querySelector('img');
    fallback.src = 'art/demo.gif';
    fallback.hidden = false;
  });
  movie.querySelector('button').onclick = () => movie.close();
  movie.addEventListener('click', (e) => {
    if (e.target !== movie) return;
    const r = movie.getBoundingClientRect();
    if (e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom) movie.close();
  });
  movie.addEventListener('close', () => video.pause());
  const viewer = $('#native-view');
  const views = $$('[data-screen]');
  const motion = matchMedia('(prefers-reduced-motion: reduce)');
  views.forEach(
    (button) =>
      (button.onclick = () => {
        const name = button.dataset.screen;
        if (button.getAttribute('aria-pressed') === 'true') return;
        views.forEach((b) => b.setAttribute('aria-pressed', String(button === b)));
        viewer.dataset.view = name;
        viewer.alt = button.querySelector('b').textContent + '。' + button.querySelector('span').textContent;
        viewer.src = 'art/' + name + '.png';
        $('#native-original').href = viewer.src;
        if (!motion.matches)
          viewer.animate(
            [
              { opacity: 0.35, transform: 'translateY(5px)' },
              { opacity: 1, transform: 'none' },
            ],
            { duration: 220, easing: 'ease-out' }
          );
      })
  );
  $('.screens').addEventListener('keydown', (event) => {
    const delta = { ArrowUp: -1, ArrowLeft: -1, ArrowDown: 1, ArrowRight: 1 }[event.key];
    if (!delta) return;
    event.preventDefault();
    const index = Array.from(views).indexOf(event.target);
    const next = views[(index + delta + views.length) % views.length];
    next.focus();
    next.click();
  });
  render();
})();

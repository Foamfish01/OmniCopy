// Usage: npm install and npm run test:browser. Temporary profile only, no real clipboard writes.
const { chromium } = require('playwright-core');
const { resolve, join } = require('node:path');
const os = require('node:os');
const fs = require('node:fs');
const http = require('node:http');
const assert = require('node:assert/strict');
const root = resolve(__dirname, '..');
const source = process.env.OMNI_TEST_EXTENSION || join(root, 'extension');
const image = fs.readFileSync(join(source, 'icons', '128.png'));
const fixture = (port) =>
  '<!doctype html><meta charset="utf-8"><style>*{box-sizing:border-box}body{font:18px Arial;padding:30px;margin:0}article{display:inline-block;width:165px;padding:12px}img{display:block}table{border-collapse:collapse}td,th{padding:15px;border:1px solid #555}</style>' +
  [1, 2, 3]
    .map(
      (n) =>
        '<article><a href="/item/' +
        n +
        '"><img width="128" height="128" alt="海报 ' +
        n +
        '" src="' +
        (n === 3 ? 'http://localhost:' + port : '') +
        '/pic/' +
        n +
        '.png"><h3>海报 ' +
        n +
        '</h3></a><p>¥' +
        n +
        '9</p></article>'
    )
    .join('') +
  '<table><tr><th>Item</th><th>Value</th></tr><tr><td>=3+3</td><td>42</td></tr></table><div style="display:none">private</div><p id="text">Only text</p>';
async function main() {
  const tmp = fs.mkdtempSync(join(os.tmpdir(), 'omnicopy-'));
  const ext = join(tmp, 'extension');
  fs.cpSync(source, ext, { recursive: true });
  // A DevTools synthetic keypress cannot grant activeTab. Grant capture only in this throwaway copy.
  const manifest = JSON.parse(fs.readFileSync(join(ext, 'manifest.json')));
  assert.equal(manifest.host_permissions, undefined);
  assert.deepEqual(manifest.permissions.sort(), [
    'activeTab',
    'clipboardWrite',
    'nativeMessaging',
    'scripting',
  ]);
  manifest.host_permissions = ['<all_urls>'];
  fs.writeFileSync(join(ext, 'manifest.json'), JSON.stringify(manifest));
  const server = http.createServer((req, res) => {
    if (req.url.startsWith('/pic/')) {
      res.writeHead(200, { 'Content-Type': 'image/png' });
      return res.end(image);
    }
    res.writeHead(200, { 'Content-Type': 'text/html;charset=utf-8' });
    res.end(fixture(server.address().port));
  });
  await new Promise((done) => server.listen(0, '127.0.0.1', done));
  let ctx;
  try {
    ctx = await chromium.launchPersistentContext(join(tmp, 'profile'), {
      timeout: 25000,
      headless: true,
      executablePath: process.env.OMNI_CHROMIUM || chromium.executablePath(),
      args: [
        '--headless=new',
        '--disable-extensions-except=' + ext,
        '--load-extension=' + ext,
        '--disable-background-networking',
      ],
      viewport: { width: 1200, height: 820 },
      deviceScaleFactor: 1.25,
      acceptDownloads: true,
    });
    const worker = ctx.serviceWorkers()[0] || (await ctx.waitForEvent('serviceworker'));
    assert.match(worker.url(), /hhjeheiehpnodliafmmfbofncibgbmgc/);
    const p = ctx.pages()[0];
    p.setDefaultTimeout(7000);
    p.on('pageerror', (e) => console.error('Page error', e));
    await p.goto('http://127.0.0.1:' + server.address().port);
    const call = (command, arg) =>
      worker.evaluate(
        async ([cmd, param]) => {
          const tab = (await chrome.tabs.query({ active: true }))[0];
          if (cmd === 'start') {
            return await chrome.scripting.executeScript({
              target: { tabId: tab.id },
              files: ['engine.js', 'zip.js', 'scroll.js', 'capture.js'],
            });
          }
          const r = await chrome.scripting.executeScript({
            target: { tabId: tab.id },
            args: [cmd, param ?? null],
            func: (command, arg) => {
              const shadow = chrome.dom.openOrClosedShadowRoot(document.documentElement.lastElementChild);
              if (command === 'read')
                return shadow?.querySelector(arg)?.value || shadow?.querySelector(arg)?.innerText || '';
              if (command === 'click') {
                const b = [...shadow.querySelectorAll('button')].find((x) => x.textContent.startsWith(arg));
                if (!b) throw Error('Missing button: ' + arg);
                b.click();
                return true;
              }
              if (command === 'inspect') {
                const owner = document.documentElement.lastElementChild;
                owner.style.setProperty('display', 'none', 'important');
                const clip = OmniEngine.collect(arg);
                owner.style.setProperty('display', 'block', 'important');
                return {
                  rows: clip.rows,
                  header: clip.header,
                  links: clip.links,
                  images: clip.images.length,
                  text: clip.text,
                  tsv: OmniEngine.tsv(clip.rows),
                  csv: OmniEngine.csv(clip.rows),
                  md: OmniEngine.md(clip.links),
                };
              }
              if (command === 'mockGrid') {
                // Test only the UI contract here. The real Windows recognizer has its own native tests.
                const send = chrome.runtime.sendMessage;
                chrome.runtime.sendMessage = (msg) => {
                  if (msg.action !== 'ocr') return send.call(chrome.runtime, msg);
                  chrome.runtime.sendMessage = send;
                  return Promise.resolve({
                    ok: true,
                    text: 'Tea 9',
                    rows: [
                      ['Item', 'Cost'],
                      ['Tea', '9'],
                    ],
                  });
                };
                [...shadow.querySelectorAll('.meta button')]
                  .find((b) => b.textContent === '识别文字')
                  .click();
                return true;
              }
              if (command === 'rectText') {
                const p = document.querySelector('#long'),
                  range = document.createRange();
                range.setStart(p.firstChild, 5);
                range.setEnd(p.firstChild, 13);
                const owner = document.documentElement.lastElementChild;
                owner.style.setProperty('display', 'none', 'important');
                const partial = OmniEngine.collect(range.getBoundingClientRect());
                owner.style.setProperty('display', 'block', 'important');
                return partial.text;
              }
              if (command === 'uncheck') {
                shadow.querySelector('figure input').click();
                return true;
              }
              if (command === 'edit') {
                const cell = shadow.querySelector('tr:nth-child(3) td:first-child');
                cell.focus();
                cell.textContent = arg;
                cell.dispatchEvent(new Event('input'));
                cell.blur();
                shadow.querySelector('th:nth-child(2) input').click();
                return true;
              }
              if (command === 'pixels') {
                const image = shadow.querySelector('.shot');
                image.click();
                const width = parseFloat(getComputedStyle(image).width) * window.devicePixelRatio;
                image.click();
                return width;
              }
              if (command === 'shot') {
                const i = shadow.querySelector('.shot');
                return [i.width, i.height];
              }
              if (command === 'samples') {
                const i = shadow.querySelector('.shot');
                return arg.map((y) =>
                  Array.from(
                    i.getContext('2d').getImageData(Math.floor(i.width / 2), Math.floor(y), 1, 1).data
                  ).slice(0, 3)
                );
              }
              if (command === 'state') return !!shadow?.querySelector('.mask');
            },
          });
          return r[0].result;
        },
        [command, arg]
      );
    if (process.env.OMNI_TEST_EXTENSION) {
      const options = await ctx.newPage();
      await options.goto(new URL('help.html', worker.url()).href);
      await options.locator('#test').click();
      await options.locator('#status').filter({ hasText: '连接正常' }).waitFor({ timeout: 8000 });
      console.log('Packaged extension health check passed');
      await options.close();
      await p.bringToFront();
    }
    await call('start');
    assert.equal(await call('state'), true);
    const box = { x: 28, y: 28, width: 330, height: 272 };
    const drag = async (b) => {
      await p.mouse.move(b.x, b.y);
      await p.mouse.down();
      await p.mouse.move(b.x + b.width, b.y + b.height, { steps: 8 });
      await p.mouse.up();
    };
    await drag(box);
    const waitFor = async (selector) => {
      for (let i = 0; i < 110; i++) {
        if (await call('read', selector)) return;
        await p.waitForTimeout(75);
      }
      throw Error('Missing ' + selector + ' / ' + (await call('read', '.panel')));
    };
    await waitFor('.tabs');
    await p.waitForFunction(() =>
      [...document.fonts].some((face) => face.family === 'OmniCopyMi' && face.status === 'loaded')
    );
    console.log('Preview', await call('read', '.tabs'));
    await p.waitForTimeout(150);
    const size = await call('shot');
    assert.ok(Math.abs((await call('pixels')) - size[0]) < 1, '1:1 preview is in physical pixels');
    const factor = size[0] / box.width;
    assert.ok(
      (Math.abs(factor - 1.25) < 0.01 || factor === 1) && Math.abs(size[1] - box.height * factor) <= 1,
      JSON.stringify(size)
    );
    await call('click', '表格');
    const table = await call('read', 'table');
    assert.ok(table.includes('海报 1') && table.includes('海报 2') && !table.includes('海报 3'), table);
    assert.ok(table.includes('¥19') && table.includes('¥29'));
    const download = async (button) => {
      const next = p.waitForEvent('download');
      await call('click', button);
      const d = await next;
      return fs.readFileSync(await d.path());
    };
    const collect = async () => {
      await call('click', '加入收集夹');
      await waitFor('.status.ok');
      assert.match(await call('read', '.status'), /加入本机收集夹/);
    };
    assert.equal(await worker.evaluate(async () => (await OmniShelf.list()).length), 0);
    const csv = (await download('保存 CSV')).toString();
    assert.ok(csv.includes('海报 1') && csv.includes('/item/2') && !csv.includes('/item/3'));
    await call('edit', 'Revised');
    const xlsx = await download('保存 XLSX');
    assert.ok(xlsx.includes('xl/worksheets/sheet1.xml') && xlsx.includes('Revised'));
    if (process.env.OMNI_TEST_OUT) fs.writeFileSync(join(process.env.OMNI_TEST_OUT, 'cards.xlsx'), xlsx);
    const edited = (await download('保存 CSV')).toString();
    assert.ok(edited.includes('Revised') && !edited.includes('¥19') && !edited.includes('价格'));
    await collect();
    await call('click', '全选列');
    await call('click', '图片');
    const zip = await download('保存 ZIP');
    assert.equal(zip.readUInt32LE(0), 0x04034b50);
    assert.equal(zip.readUInt16LE(zip.length - 12), 2);
    if (process.env.OMNI_TEST_OUT) fs.writeFileSync(join(process.env.OMNI_TEST_OUT, 'images.zip'), zip);
    await call('uncheck');
    const subset = await download('保存 ZIP');
    assert.equal(subset.readUInt16LE(subset.length - 12), 1);
    await collect();
    await call('click', '全选图片');
    await call('click', '链接');
    assert.ok((await call('read', '.url')).includes('/item/1'));
    await collect();
    await call('click', '文字');
    assert.ok(!(await call('read', 'textarea')).includes('private'));
    await collect();
    console.log('Screenshot crop, card bounds, CSV, ZIP, links, visible text OK');
    await call('click', '截图');
    await collect();
    await call('mockGrid');
    await waitFor('table');
    assert.match(await call('read', 'table'), /Tea/);
    assert.ok((await download('保存 XLSX')).includes('Cost'));
    await call('click', 'OCR');
    assert.equal(await call('read', 'textarea'), 'Tea 9');
    await call('click', '表格');
    assert.match(await call('read', 'table'), /Revised/);
    console.log('OCR response fixture: grid export and web table separation OK');
    const rect = await p.locator('table').boundingBox();
    const native = await call('inspect', rect);
    assert.deepEqual(native.rows, [
      ['Item', 'Value'],
      ['=3+3', '42'],
    ]);
    assert.equal(native.tsv, "Item\tValue\r\n'=3+3\t42");
    const t = await call('inspect', await p.locator('#text').boundingBox());
    assert.equal(t.text, 'Only text');
    await p.evaluate(() => {
      const el = document.createElement('section');
      el.innerHTML =
        '<table id="merged"><tr><th rowspan="2">City</th><th colspan="2">Year</th></tr><tr><th>2025</th><th>2026</th></tr><tr><td>Oak</td><td>10</td><td>12</td></tr></table><div id="long" style="font:16px monospace"></div>';
      document.body.append(el);
      el.querySelector('#long').textContent = 'Skip Selected tail ' + 'hello '.repeat(2200);
    });
    const merged = await call('inspect', await p.locator('#merged').boundingBox());
    assert.deepEqual(merged.rows, [
      ['City', 'Year', ''],
      ['', '2025', '2026'],
      ['Oak', '10', '12'],
    ]);
    assert.equal(await call('rectText'), 'Selected');
    await p.evaluate(() => {
      const el = document.createElement('section');
      el.innerHTML =
        '<div id="aria" role="grid" style="display:grid;width:300px">' +
        '<div role="row"><span role="columnheader">Name</span> <span role="columnheader">Cost</span></div>' +
        '<div role="row"><span role="rowheader">Tea</span> <span role="gridcell">33</span></div></div>' +
        '<div id="catalog"><article><a href="/a">Rose</a><p>¥21</p></article>' +
        '<article><a href="/b">Mint</a><p>¥23</p></article></div>';
      document.body.prepend(el);
    });
    const grid = await call('inspect', await p.locator('#aria').boundingBox());
    assert.equal(grid.header, true);
    assert.deepEqual(grid.rows, [
      ['Name', 'Cost'],
      ['Tea', '33'],
    ]);
    const cards = await call('inspect', await p.locator('#catalog').boundingBox());
    assert.deepEqual(
      cards.rows.map((r) => r.slice(0, 2)),
      [
        ['标题', '价格'],
        ['Rose', '¥21'],
        ['Mint', '¥23'],
      ]
    );
    await p.evaluate(() => document.querySelector('#aria').parentElement.remove());
    console.log('Native and merged tables, CSV formula escaping, partial long text OK');
    if (
      process.env.GITHUB_ACTIONS === 'true' &&
      process.env.RUNNER_ENVIRONMENT === 'github-hosted' &&
      process.env.OMNICOPY_DISPOSABLE_CLIPBOARD === 'yes'
    ) {
      await call('click', '表格');
      await call('click', '复制表格');
      await p.waitForTimeout(500);
      assert.match(await call('read', '.status'), /已复制/);
      await call('click', '智能粘贴');
      for (let i = 0; i < 50; i++) {
        if ((await call('read', '.status')).includes('已就绪')) break;
        await p.waitForTimeout(140);
      }
      assert.match(await call('read', '.status'), /已就绪/);
      console.log('Chrome extension to installed native messaging host: passed');
    }
    await call('click', '重选');
    await p.waitForTimeout(600);
    assert.equal(await call('state'), true);
    await drag({ x: 361, y: 30, width: 167, height: 270 });
    await waitFor('.tabs');
    await call('click', '图片');
    await waitFor('.gallery figcaption');
    assert.match(await call('read', '.gallery'), /屏幕裁图/);
    await p.keyboard.press('Escape');
    await p.waitForFunction(() => ![...document.fonts].some((face) => face.family === 'OmniCopyMi'));
    assert.equal(await p.locator('html > div').count(), 0);
    console.log('Reselect, cross-origin fallback, Esc teardown OK');
    const pageURL = new URL('collection.html', worker.url()).href;
    const shelf = await ctx.newPage();
    shelf.setDefaultTimeout(10000);
    const issues = [];
    shelf.on('pageerror', (e) => issues.push(e.message));
    await shelf.goto(pageURL);
    await shelf.waitForSelector('#list label:nth-child(5)');
    assert.equal(await shelf.locator('#list label').count(), 5);
    assert.equal(await shelf.locator('.photos img').count(), 2);
    const saveGroup = async (selector) => {
      const next = shelf.waitForEvent('download');
      await shelf.click(selector);
      const file = await next;
      return fs.readFileSync(await file.path());
    };
    const mixed = await saveGroup('#archive');
    assert.equal(mixed.readUInt16LE(mixed.length - 12), 5);
    for (const key of ['表格.xlsx', '链接.xlsx', '文字.txt', '001-图片.png', '002-截图.png'])
      assert.ok(mixed.includes(key), key);
    assert.ok(!mixed.includes('¥19</t>') && mixed.includes('Revised'));
    await shelf.click('[data-filter=rows]');
    const firstRows = await saveGroup('#export');
    assert.ok(firstRows.includes('Revised') && !firstRows.includes('¥19') && !firstRows.includes('价格'));
    await shelf.click('#clear');
    await shelf.click('button[value=cancel]');
    assert.equal(await shelf.locator('#list label').count(), 1);
    await shelf.click('[data-filter=all]');
    await shelf.click('#clear');
    await shelf.click('button[value=delete]');
    await shelf.waitForSelector('#empty');
    // A second document reorders the table columns. Site metadata must not include
    // its query string or fragment. Selected content must remain literal.
    for (const second of [false, true]) {
      await p.bringToFront();
      await p.goto(
        'http://127.0.0.1:' + server.address().port + (second ? '/b' : '/a') + '?secret=token#fragment'
      );
      if (second)
        await p.evaluate(() => {
          const table = document.querySelector('table');
          table.innerHTML =
            '<tr><th>Value</th><th>Item</th></tr><tr><td>42</td><td>=3+3</td></tr>' +
            '<tr><td>77</td><td>&lt;img src=x onerror=alert(1)&gt;</td></tr>';
        });
      const bounds = await p.locator('table').boundingBox();
      await p.waitForTimeout(640);
      await call('start');
      await drag(bounds);
      await waitFor('.tabs');
      await call('click', '表格');
      await collect();
      if (!second) await p.keyboard.press('Escape');
    }
    await call('click', '收集夹');
    await shelf.waitForSelector('#list label:nth-child(2)');
    await shelf.reload();
    await shelf.waitForSelector('#preview table');
    assert.equal(await shelf.locator('#preview tr').count(), 4);
    assert.equal(await shelf.locator('#preview img').count(), 0);
    assert.deepEqual(await shelf.locator('#preview th').allTextContents(), ['Item', 'Value']);
    await shelf.check('#unique');
    await shelf.check('#source');
    assert.equal(await shelf.locator('#preview tr').count(), 3);
    assert.deepEqual(await shelf.locator('#preview tr:last-child td').allTextContents(), [
      '<img src=x onerror=alert(1)>',
      '77',
      '127.0.0.1',
    ]);
    const joined = await saveGroup('#export');
    assert.ok(joined.includes('来源站点') && joined.includes('=3+3') && joined.includes('&lt;img'));
    assert.ok(!joined.includes('<f>') && !joined.includes('secret=token') && !joined.includes('#fragment'));
    const aggregate = (await saveGroup('#csv')).toString();
    assert.ok(aggregate.includes("'=3+3") && aggregate.includes('127.0.0.1'));
    if (process.env.OMNI_TEST_OUT) {
      fs.writeFileSync(join(process.env.OMNI_TEST_OUT, 'collected.xlsx'), joined);
      await shelf.screenshot({ path: join(process.env.OMNI_TEST_OUT, 'collection.png') });
    }
    await shelf.selectOption('#header', 'no');
    assert.equal(await shelf.locator('#preview tr').count(), 6);
    await shelf.selectOption('#header', 'auto');
    for (const width of [350, 768, 1024, 1440]) {
      await shelf.setViewportSize({ width, height: 800 });
      assert.equal(await shelf.evaluate(() => document.documentElement.scrollWidth), width);
    }
    await shelf.fill('#search', '77');
    assert.equal(await shelf.locator('#list label').count(), 1);
    await shelf.click('#remove');
    await shelf.click('button[value=delete]');
    await shelf.waitForSelector('#list .empty');
    await shelf.fill('#search', '');
    assert.equal(await shelf.locator('#list label').count(), 1);
    await shelf.click('#clear');
    await shelf.click('button[value=delete]');
    await shelf.waitForSelector('#empty');
    assert.equal(await worker.evaluate(async () => (await OmniShelf.list()).length), 0);
    assert.deepEqual(issues, []);
    await shelf.close();
    await p.bringToFront();
    await p.keyboard.press('Escape');
    const quota = await worker.evaluate(async () => {
      // Simulate the incognito sender flag even where the browser does not
      // grant the ephemeral test extension access to private windows.
      const [current] = await chrome.tabs.query({ active: true });
      const sender = {
        id: chrome.runtime.id,
        frameId: 0,
        url: current.url,
        tab: { ...current, incognito: true },
      };
      const blocked = await respond(
        { action: 'collect', entry: { kind: 'text', data: 'discard' } },
        sender
      ).then(
        () => false,
        (error) => /隐身/.test(error.message)
      );
      const data = Array.from({ length: 600 }, () => Array(100).fill('X'));
      const results = await Promise.allSettled(
        ['a.test', 'b.test'].map((site) => OmniShelf.add({ kind: 'rows', data }, site))
      );
      const saved = await OmniShelf.list();
      await OmniShelf.remove(saved.map((entry) => entry.id));
      return [
        blocked,
        results.filter((r) => r.status === 'fulfilled').length,
        results.filter((r) => r.status === 'rejected' && /容量/.test(r.reason.message)).length,
        saved.length,
      ];
    });
    assert.deepEqual(quota, [true, 1, 1, 1]);
    console.log(
      'Local collection: five kinds, mixed ZIP, multi-page header alignment, filtering, deletion and formula-safe exports OK'
    );
    await p.goto('http://127.0.0.1:' + server.address().port + '/scroll');
    await p.evaluate(() => {
      document.documentElement.style.cssText =
        'scroll-behavior:smooth!important;scroll-snap-type:y proximity';
      document.body.style.cssText = 'margin:0;padding:0';
      document.body.innerHTML =
        '<div style="height:800px;background:#fd3018"></div>' +
        '<div style="height:800px;background:#1582fc"></div>' +
        '<div style="height:900px;background:#13aa57"></div>' +
        '<aside id="fix" style="position:fixed;top:0;left:0;width:100%;height:90px;background:black"></aside>';
      window.scrollTo({ top: 140, behavior: 'instant' });
    });
    const restored = () =>
      p.waitForFunction(
        () =>
          scrollY === 140 &&
          document.documentElement.style.scrollBehavior === 'smooth' &&
          document.documentElement.style.getPropertyPriority('scroll-behavior') === 'important' &&
          document.documentElement.style.scrollSnapType === 'y' &&
          document.getElementById('fix').style.visibility === ''
      );
    await p.waitForTimeout(650);
    await call('start');
    await drag({ x: 80, y: 60, width: 320, height: 200 });
    await waitFor('.tabs');
    const scale = (await call('shot'))[0] / 320;
    await call('click', '向下截长图');
    await p.waitForFunction(() => scrollY > 140);
    await p.keyboard.press('Escape');
    await restored();
    assert.match(await call('read', '.status'), /已取消/);
    assert.deepEqual(await call('shot'), [320 * scale, 200 * scale]);
    await call('click', '向下截长图');
    await waitFor('.tabs [data-name=long]');
    await restored();
    const dimensions = [320 * scale, 2300 * scale];
    assert.deepEqual(await call('shot'), dimensions);
    const red = [253, 48, 24],
      blue = [21, 130, 252],
      green = [19, 170, 87];
    const checks = [0, 200, 596, 604, 680, 780, 1396, 1404, 1650, 2297];
    assert.deepEqual(
      await call(
        'samples',
        checks.map((y) => y * scale)
      ),
      checks.map((y) => (y < 600 ? red : y < 1400 ? blue : green))
    );
    const png = await download('保存 PNG');
    assert.deepEqual([png.readUInt32BE(16), png.readUInt32BE(20)], dimensions);
    await collect();
    const stored = await worker.evaluate(async () => {
      const [entry] = await OmniShelf.list();
      const thumbnail = await createImageBitmap(entry.previews[0]);
      const result = [entry.kind, entry.data[0].size, thumbnail.height];
      thumbnail.close();
      return result;
    });
    assert.deepEqual(stored, ['shot', png.length, 310]);
    await call('click', '重新截取');
    await p.waitForFunction(() => scrollY > 140);
    const switched = await ctx.newPage();
    await switched.goto('http://127.0.0.1:' + server.address().port + '/other');
    await restored();
    await switched.close();
    await p.bringToFront();
    assert.match(await call('read', '.status'), /取消|标签页|重新框选/);
    assert.deepEqual(await call('shot'), dimensions);
    await p.keyboard.press('Escape');
    await p.goto('http://127.0.0.1:' + server.address().port);
    console.log(
      'Scrolling PNG: physical pixels, fixed bar, frame seams, crop, restored styles, cancellation and tab switch OK'
    );
    if (
      process.env.GITHUB_ACTIONS === 'true' &&
      process.env.RUNNER_ENVIRONMENT === 'github-hosted' &&
      process.env.OMNICOPY_DISPOSABLE_CLIPBOARD === 'yes'
    ) {
      await p.waitForTimeout(700);
      await call('start');
      await p.keyboard.down('Control');
      await drag(box);
      await p.keyboard.up('Control');
      await waitFor('.done');
      assert.match(await call('read', '.done'), /智能粘贴已就绪/);
      console.log('Ctrl-drag quick capture passed');
    }
  } finally {
    await ctx?.close();
    server.close();
    if (tmp.startsWith(join(os.tmpdir(), 'omnicopy-')))
      fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 3 });
  }
}
main().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});

// Usage: npm install and npm run test:browser. Temporary profile only, no real clipboard writes.
const { chromium } = require('playwright-core');
const { resolve, join } = require('node:path');
const os = require('node:os');
const fs = require('node:fs');
const http = require('node:http');
const assert = require('node:assert/strict');
const root = resolve(__dirname, '..');
const image = fs.readFileSync(join(root, 'extension', 'icons', '128.png'));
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
  fs.cpSync(process.env.OMNI_TEST_EXTENSION || join(root, 'extension'), ext, { recursive: true });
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
  const ctx = await chromium.launchPersistentContext(join(tmp, 'profile'), {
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
  try {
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
              files: ['engine.js', 'zip.js', 'capture.js'],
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
                shadow.querySelector('.meta button').click();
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
      for (let i = 0; i < 40; i++) {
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
    const csv = (await download('保存 CSV')).toString();
    assert.ok(csv.includes('海报 1') && csv.includes('/item/2') && !csv.includes('/item/3'));
    await call('edit', 'Revised');
    const xlsx = await download('保存 XLSX');
    assert.ok(xlsx.includes('xl/worksheets/sheet1.xml') && xlsx.includes('Revised'));
    if (process.env.OMNI_TEST_OUT) fs.writeFileSync(join(process.env.OMNI_TEST_OUT, 'cards.xlsx'), xlsx);
    const edited = (await download('保存 CSV')).toString();
    assert.ok(edited.includes('Revised') && !edited.includes('¥19') && !edited.includes('价格'));
    await call('click', '全选列');
    await call('click', '图片');
    const zip = await download('保存 ZIP');
    assert.equal(zip.readUInt32LE(0), 0x04034b50);
    assert.equal(zip.readUInt16LE(zip.length - 12), 2);
    if (process.env.OMNI_TEST_OUT) fs.writeFileSync(join(process.env.OMNI_TEST_OUT, 'images.zip'), zip);
    await call('uncheck');
    const subset = await download('保存 ZIP');
    assert.equal(subset.readUInt16LE(subset.length - 12), 1);
    await call('click', '全选图片');
    await call('click', '链接');
    assert.ok((await call('read', '.url')).includes('/item/1'));
    await call('click', '文字');
    assert.ok(!(await call('read', 'textarea')).includes('private'));
    console.log('Screenshot crop, card bounds, CSV, ZIP, links, visible text OK');
    await call('click', '截图');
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
    await ctx.close();
    server.close();
    if (tmp.startsWith(join(os.tmpdir(), 'omnicopy-')))
      fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 3 });
  }
}
main().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});

// Use generated images and a private clipboard mock. Verify the exported pixels, not just the UI.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium } = require('playwright-core');

async function main() {
  const base = process.env.OMNI_SITE || 'https://omnicopy.invalid/';
  const local = process.env.OMNI_SITE ? null : require('../tools/site.cjs');
  const browser = await chromium.launch({
    executablePath: process.env.OMNI_CHROMIUM || chromium.executablePath(),
    headless: true,
  });
  try {
    const p = await browser.newPage({ acceptDownloads: true, reducedMotion: 'reduce' });
    const errors = [];
    p.setDefaultTimeout(8000);
    p.on('pageerror', (error) => {
      errors.push(error.message);
      console.error(error.message);
    });
    p.on('response', (r) => {
      if (r.status() >= 400) errors.push(r.status() + ' ' + r.url());
    });
    await p.route('**/*', async (route) => {
      const req = route.request();
      if (!req.url().startsWith(base) || req.method() !== 'GET') {
        errors.push('Unexpected request ' + req.method() + ' ' + req.url());
        return route.abort();
      }
      if (!local) return route.continue();
      const filename = new URL(req.url()).pathname.slice(1);
      if (!/^[a-z0-9./-]+$/i.test(filename) || filename.includes('..')) return route.abort();
      await route.fulfill({ path: path.join(local, filename) });
    });
    await p.addInitScript(() => {
      Object.defineProperty(navigator, 'clipboard', {
        value: {
          write: async (items) => {
            if (window.deny) throw Error('denied');
            window.saved = await items[0].getType('image/png');
          },
        },
      });
    });
    async function snap(id) {
      if (process.env.OMNI_STUDIO_SHOTS)
        await p.screenshot({
          path: path.join(process.env.OMNI_STUDIO_SHOTS, 'studio-' + id + '.png'),
          fullPage: true,
        });
    }
    async function responsive() {
      for (const width of [320, 390, 768, 800, 1024, 1360]) {
        await p.setViewportSize({ width, height: 860 });
        const overflow = await p.evaluate(() => document.documentElement.scrollWidth);
        assert.equal(overflow, width, 'overflow ' + width);
      }
    }
    const dimensions = p.locator('#dimensions');
    async function expectSize(w, h) {
      const expected = w + ' × ' + h + ' px';
      await p.waitForFunction(
        (value) => document.querySelector('#dimensions').textContent === value,
        expected
      );
    }
    await p.goto(base + 'studio.html');
    await p.evaluate(() => document.fonts.ready);
    await responsive();
    await snap('empty');
    await p.goto(base + 'studio.html#sample');
    await expectSize(720, 2520);
    await responsive();
    await p.click('#horizontal');
    await expectSize(2160, 840);
    await snap('desktop');
    await p.setViewportSize({ width: 390, height: 844 });
    await snap('mobile');
    await p.click('#clear');
    await p.click('#confirm [value=clear]');
    await p.waitForSelector('.welcome');
    await p.setViewportSize({ width: 1280, height: 800 });

    // Create adjacent scroll captures with an exact 20 pixel shared strip.
    const make = (vertical, offset, solid = '') =>
      p.evaluate(
        ({ vertical, offset, solid }) => {
          const c = document.createElement('canvas');
          c.width = vertical ? 120 : 100;
          c.height = vertical ? 100 : 120;
          const ctx = c.getContext('2d');
          for (let i = 0; i < 100; i++) {
            ctx.fillStyle = solid || 'rgb(' + (i + offset) + ',67,149)';
            if (vertical) ctx.fillRect(0, i, c.width, 1);
            else ctx.fillRect(i, 0, 1, c.height);
          }
          return c.toDataURL().split(',')[1];
        },
        { vertical, offset, solid }
      );
    const file = (name, data) => ({ name, mimeType: 'image/png', buffer: Buffer.from(data, 'base64') });
    async function inject(type, data) {
      await p.evaluate(
        ({ type, data }) => {
          const transfer = new DataTransfer();
          const bytes = Uint8Array.from(atob(data), (char) => char.charCodeAt(0));
          transfer.items.add(new File([bytes], 'added.png', { type: 'image/png' }));
          window.dispatchEvent(
            type === 'drop'
              ? new DragEvent(type, { dataTransfer: transfer })
              : new ClipboardEvent(type, { clipboardData: transfer })
          );
        },
        { type, data }
      );
    }
    const pixels = (data, points) =>
      p.evaluate(
        async ({ data, points }) => {
          const blob = data
            ? new Blob([Uint8Array.from(atob(data), (char) => char.charCodeAt(0))], { type: 'image/png' })
            : window.saved;
          const image = await createImageBitmap(blob);
          const c = document.createElement('canvas');
          c.width = image.width;
          c.height = image.height;
          const ctx = c.getContext('2d');
          ctx.drawImage(image, 0, 0);
          image.close();
          return [c.width, c.height, ...points.map(([x, y]) => [...ctx.getImageData(x, y, 1, 1).data])];
        },
        { data, points }
      );
    async function download() {
      const [dl] = await Promise.all([p.waitForEvent('download'), p.click('#save-png')]);
      const data = fs.readFileSync(await dl.path());
      assert.equal(data.toString('ascii', 1, 4), 'PNG');
      return data.toString('base64');
    }
    const one = await make(true, 0),
      two = await make(true, 80);
    await p.setInputFiles('#files', [file('image.png', one), file('damaged.png', 'YmFk')]);
    await expectSize(120, 100);
    assert.match(await p.locator('#notice').textContent(), /跳过 1 张/);
    await inject('paste', two);
    await expectSize(120, 200);
    await p.click('#dedup');
    await expectSize(120, 180);
    const actual = await pixels(await download(), [
      [4, 0],
      [17, 99],
      [9, 100],
      [20, 179],
    ]);
    assert.deepEqual(actual, [120, 180, ...[0, 99, 100, 179].map((y) => [y, 67, 149, 255])]);
    await p.keyboard.press('Control+z');
    await expectSize(120, 200);
    await p.keyboard.press('Control+Shift+z');
    await expectSize(120, 180);
    await p.locator('#bottom').fill('5');
    await p.keyboard.press('Enter');
    await expectSize(120, 175);
    await p.click('#restore');
    await expectSize(120, 200);
    await p.click('#redact');
    const box = await p.locator('#preview').boundingBox();
    await p.mouse.move(box.x + box.width * 0.8, box.y + box.height * 0.65);
    await p.mouse.down();
    await p.mouse.move(box.x + box.width * 0.2, box.y + box.height * 0.35, { steps: 6 });
    await p.mouse.up();
    await p.keyboard.press('Escape');
    const black = [15, 22, 33, 255];
    await p.click('#copy');
    await p.waitForFunction(() => window.saved?.type === 'image/png');
    assert.deepEqual(
      await pixels(null, [
        [60, 95],
        [60, 110],
        [3, 85],
      ]),
      [120, 200, black, black, [85, 67, 149, 255]]
    );
    await p.click('#undo');
    assert.deepEqual(await pixels(await download(), [[60, 95]]), [120, 200, [95, 67, 149, 255]]);
    await p.click('#redo');
    const first = await p.locator('.handle').first().boundingBox();
    const second = await p.locator('.handle').last().boundingBox();
    await p.mouse.move(first.x + 6, first.y + 10);
    await p.mouse.down();
    await p.mouse.move(second.x + 6, second.y + 15, { steps: 6 });
    await p.mouse.up();
    assert.deepEqual(
      await pixels(await download(), [
        [3, 2],
        [60, 7],
        [60, 184],
      ]),
      [120, 200, [82, 67, 149, 255], black, black]
    );
    await p.locator('.remove').last().click();
    await expectSize(120, 100);
    await inject('drop', one);
    await expectSize(120, 200);
    await p.locator('#space').press('ArrowRight');
    await expectSize(120, 201);
    assert.deepEqual(await pixels(await download(), [[30, 100]]), [120, 201, [255, 255, 255, 255]]);
    await p.evaluate(() => {
      window.deny = true;
    });
    await p.click('#copy');
    await p.locator('#notice').filter({ hasText: '保存 PNG' }).waitFor();

    await p.goto(base + 'studio.html?test=horizontal');
    await p.setInputFiles('#files', [
      file('x.png', await make(false, 0)),
      file('y.png', await make(false, 80)),
    ]);
    await p.click('#horizontal');
    await p.click('#dedup');
    await expectSize(180, 120);
    assert.deepEqual(await pixels(await download(), [[100, 17]]), [180, 120, [100, 67, 149, 255]]);
    await p.click('#clear');
    await p.click('#confirm [value=clear]');
    await p.waitForSelector('.welcome');
    const solid = await make(true, 0, '#ff0000');
    await p.setInputFiles('#files', [file('solid-a.png', solid), file('solid-b.png', solid)]);
    await expectSize(120, 200);
    await p.click('#dedup');
    await p.locator('#notice').filter({ hasText: '未找到' }).waitFor();
    assert.equal(await dimensions.textContent(), '120 × 200 px');
    await p.click('#clear');
    await p.click('#confirm [value=clear]');
    await p.waitForSelector('.welcome');
    const tall = await p.evaluate(() => {
      const c = document.createElement('canvas');
      c.width = 2;
      c.height = 9000;
      return c.toDataURL().split(',')[1];
    });
    await p.setInputFiles('#files', [file('tall.png', tall), file('also.png', tall)]);
    await expectSize(2, 18000);
    assert.equal(await p.isDisabled('#save-png'), true);
    await p.click('#horizontal');
    await expectSize(4, 9000);
    assert.equal(await p.isDisabled('#save-png'), false);
    await p.click('#clear');
    await p.click('#confirm [value=clear]');
    await p.waitForSelector('.welcome');
    await p.setInputFiles(
      '#files',
      Array.from({ length: 25 }, (_, i) => file('photo' + i + '.png', one))
    );
    await expectSize(120, 2400);
    assert.equal(await p.locator('#items li').count(), 24);
    assert.match(await p.locator('#notice').textContent(), /最多 24 张/);
    assert.deepEqual(errors, []);
    console.log(
      'Studio OK: six widths, file/paste/drop, both overlaps, ambiguous match, crop, masks, undo/redo, reorder, gap, clipboard and PNG pixels'
    );
  } finally {
    await browser.close();
  }
}
main().catch((error) => {
  console.error(error);
  process.exitCode = 1;
});

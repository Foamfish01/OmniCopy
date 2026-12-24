// The fixture is a local copy of the public site. Do not touch the user's system clipboard.
const { chromium } = require('playwright-core');
const path = require('node:path');
const fs = require('node:fs');
const assert = require('node:assert/strict');

async function main() {
  const base = process.env.OMNI_SITE || 'https://omnicopy.invalid/';
  const output = process.env.OMNI_SITE ? null : require('../tools/site.cjs');
  const browser = await chromium.launch({
    executablePath: process.env.OMNI_CHROMIUM || chromium.executablePath(),
    headless: true,
  });
  try {
    const p = await browser.newPage({ acceptDownloads: true, reducedMotion: 'reduce' });
    const errors = [];
    p.on('pageerror', (e) => errors.push(e.message));
    p.on('response', (r) => {
      if (r.status() >= 400) errors.push(r.status() + ' ' + r.url());
    });
    if (!process.env.OMNI_SITE)
      await p.route(base + '**', async (route) => {
        const url = new URL(route.request().url());
        const filename = url.pathname.slice(1) || 'index.html';
        if (!/^[a-z0-9./-]+$/i.test(filename) || filename.includes('..')) return route.abort();
        await route.fulfill({ path: path.join(output, filename) });
      });
    await p.addInitScript(() => {
      Object.defineProperty(navigator, 'clipboard', {
        value: {
          writeText: async (text) => {
            window.copied = text;
          },
          write: async (items) => {
            window.copied = (await items[0].getType('image/png')).type;
          },
        },
      });
    });
    await p.goto(base, { waitUntil: 'load' });
    await p.waitForSelector('.result table');
    await p.evaluate(() => document.fonts.ready);
    assert.ok(
      await p.evaluate(() =>
        [...document.fonts].some((face) => face.family === 'OmniMi' && face.status === 'loaded')
      ),
      'MiSans web font loaded'
    );
    const modes = ['sheet', 'shot', 'files', 'urls'];
    for (const width of [320, 375, 600, 768, 912, 1024, 1440]) {
      await p.setViewportSize({ width, height: 840 });
      for (const mode of modes) {
        await p.click('[data-tab="' + mode + '"]');
        assert.equal(
          await p.evaluate(() => document.documentElement.scrollWidth),
          width,
          width + ' px overflow: ' + mode
        );
      }
    }
    assert.equal(await p.locator('.try-studio').getAttribute('href'), 'studio.html#sample');
    for (const view of ['setup', 'desktop', 'markup', 'scroll', 'collection', 'batch']) {
      await p.click('[data-screen="' + view + '"]');
      await p.locator('#native-view').evaluate((img) => img.decode());
      assert.equal(
        await p
          .locator('#native-original')
          .getAttribute('href')
          .then((url) => url.split('/').pop()),
        view + '.png'
      );
      assert.ok(await p.locator('#native-view').evaluate((img) => img.naturalWidth >= 1080));
    }
    await p.keyboard.press('ArrowDown');
    assert.equal(await p.locator('[data-screen=collection]').getAttribute('aria-pressed'), 'true');
    await p.click('#watch');
    await p.waitForFunction(() => document.querySelector('video').currentTime > 0.05, null, {
      timeout: 12000,
    });
    await p.keyboard.press('Escape');
    await p.waitForFunction(
      () => !document.querySelector('dialog').open && document.querySelector('video').paused
    );
    await p.click('[data-tab=sheet]');
    const first = await p.locator('#bay').boundingBox();
    const second = await p.locator('#dune').boundingBox();
    await p.mouse.move(first.x + 10, first.y + 10);
    await p.mouse.down();
    await p.mouse.move(second.x + 10, second.y + 10, { steps: 8 });
    await p.mouse.up();
    assert.equal(await p.locator('.result tbody tr').count(), 2);
    await p.click('.copy');
    const table = await p.evaluate(() => window.copied);
    assert.ok(table.includes('晴日海湾') && table.includes('落日沙丘') && !table.includes('松林来信'));
    await p.click('#bay a');
    assert.equal(await p.locator('.result tbody tr').count(), 1);
    await p.click('[data-tab=shot]');
    await p.click('.copy');
    await p.waitForFunction(() => window.copied === 'image/png');
    await p.click('[data-tab=files]');
    const [zip] = await Promise.all([p.waitForEvent('download'), p.click('.copy')]);
    const bytes = fs.readFileSync(await zip.path());
    assert.equal(bytes.readUInt16LE(bytes.length - 12), 1);
    await p.click('[data-tab=urls]');
    await p.click('.copy');
    assert.equal(await p.evaluate(() => window.copied), base + '#dune');
    await p.click('[data-address^="edge:"]');
    assert.equal(await p.evaluate(() => window.copied), 'edge://extensions/');
    await p.evaluate(() => {
      navigator.clipboard.writeText = async () => {
        throw Error('denied');
      };
    });
    await p.click('[data-tab=sheet]');
    const [xlsx] = await Promise.all([p.waitForEvent('download'), p.click('.copy')]);
    assert.ok(fs.readFileSync(await xlsx.path()).includes('xl/worksheets/sheet1.xml'));
    await p.goto(base + 'privacy.html');
    assert.match(await p.locator('main').innerText(), /桌面框选/);
    assert.deepEqual(errors, []);
    console.log(
      'Site OK: 7 widths, 4 modes, video, gesture, clipboard mock, PNG, ZIP, XLSX fallback, privacy'
    );
  } finally {
    await browser.close();
  }
}
main().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});

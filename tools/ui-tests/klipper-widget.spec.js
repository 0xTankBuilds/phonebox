// The Klipper printer widget: each printer's state from /api/klipper (the demo serves a Snapmaker U1 with four tool heads
// partway through a print and a Voron that finished), the time left counted down from when the agent read it, the finish
// time, and the compact view a small widget switches to.
const { test, expect } = require('@playwright/test');

const config = (widgets, display = { language: 'en' }) => ({
  night: { enabled: false }, rules: [], shortcuts: [], display,
  pages: [{ id: 'one', title: 'One', widgets }],
});
const big = (options = {}) => [{ id: 'kp', type: 'klipper', x: 0, y: 0, w: 6, h: 6, options }];

async function open(page, cfg) {
  await page.goto('/panel/');
  await page.evaluate((c) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  }, cfg);
  await page.reload();
}

test('every printer gets a card with its progress, time left, finish time, layer, file, tool heads and temperatures', async ({ page }) => {
  await open(page, config(big()));
  const all = page.locator('.w-klipper .kp-card');
  await expect(all).toHaveCount(2);
  const u1 = all.nth(0);
  await expect(u1).toBeVisible();
  await expect(u1.locator('.kp-name')).toHaveText('Snapmaker U1');
  await expect(u1.locator('.kp-status')).toHaveText('Printing · 37%');
  await expect(u1.locator('.kp-bar > i').first()).toHaveAttribute('style', /width: 37%/);
  // 9840 s read 3 s ago: 2 h 44 min (rounded) are left
  await expect(u1.locator('.kp-time b')).toHaveText(/^2 h 4[34] min left$/);
  await expect(u1.locator('.kp-time span')).toHaveText(/^done at (\w{3} )?\d\d:\d\d$/);
  await expect(u1.locator('.kp-info')).toHaveText('Layer 77/208 · Christmas Tree Keychain');
  // four heads, each with its filament's colour; the one in use is outlined
  await expect(u1.locator('.kp-tool')).toHaveCount(4);
  await expect(u1.locator('.kp-tool.active')).toHaveText(/T1\s*221\/220°/);
  await expect(u1.locator('.kp-tool').nth(2).locator('.kp-swatch')).toHaveAttribute('style', /background: rgb\(231, 47, 29\)/);
  await expect(u1.locator('.kp-temps')).toHaveText(/Bed 35\/35°\s*Chamber 33°/);
  await expect(u1.locator('.kp-mini')).toBeHidden();

  const voron = all.nth(1);
  await expect(voron.locator('.kp-status')).toHaveText('Finished');
  await expect(voron.locator('.kp-time')).toHaveCount(0);
  await expect(voron.locator('.kp-info')).toHaveText('Cable clips');
  // one tool head: no chips, just "Nozzle"
  await expect(voron.locator('.kp-tool')).toHaveCount(0);
  await expect(voron.locator('.kp-temps')).toHaveText(/Nozzle 48°\s*Bed 41°/);
});

test('the printer option shows one printer, and the options hide the file name and the temperatures', async ({ page }) => {
  await open(page, config(big({ printer: 'voron', file: false, temps: false })));
  const all = page.locator('.w-klipper .kp-card');
  await expect(all).toHaveCount(1);
  await expect(all.locator('.kp-name')).toHaveText('Voron');
  await expect(all.locator('.kp-info')).toHaveCount(0);
  await expect(all.locator('.kp-temps')).toHaveCount(0);
  await open(page, config(big({ printer: 'Nope' })));
  await expect(page.locator('.w-klipper .empty')).toHaveText('No printer with this name');
});

test('a 3 × 2 tile shows the compact view, and a 2 × 2 tile the smallest one', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await open(page, config([
    { id: 'tile', type: 'klipper', x: 0, y: 0, w: 3, h: 2, options: { printer: 'Snapmaker U1' } },
    { id: 'tiny', type: 'klipper', x: 3, y: 0, w: 2, h: 2, options: { printer: 'Snapmaker U1' } },
    { id: 'wide', type: 'klipper', x: 5, y: 0, w: 4, h: 3, options: { printer: 'Snapmaker U1' } },
  ]));
  const [tile, tiny, wide] = [0, 1, 2].map((i) => page.locator('.w-klipper').nth(i));
  await expect(tile.locator('.kp-mini')).toBeVisible();
  await expect(tile.locator('.kp-mini-pct')).toHaveText('37%');
  await expect(tile.locator('.kp-mini-left')).toHaveText(/^2 h 4[34] min$/);
  await expect(tile.locator('.kp-mini-sub')).toHaveText(/^done at (\w{3} )?\d\d:\d\d\s*221\/220°$/);
  await expect(tile.locator('.kp-tools')).toBeHidden();
  await expect(tile.locator('.kp-status')).toBeHidden();
  // 2 × 2: no finish line, the time left under the percentage
  await expect(tiny.locator('.kp-mini-pct')).toBeVisible();
  await expect(tiny.locator('.kp-mini-sub')).toBeHidden();
  // 4 × 3 keeps the full view
  await expect(wide.locator('.kp-mini')).toBeHidden();
  await expect(wide.locator('.kp-time')).toBeVisible();
});

test('a poll that brings nothing new leaves the cards as they are', async ({ page }) => {
  // the render key holds the minute: start early in one, so the 6.5 s wait cannot cross into the next
  await page.clock.install({ time: new Date(2026, 5, 15, 12, 0, 5) });
  await open(page, config(big()));
  const card = page.locator('.w-klipper .kp-card').first();
  await expect(card).toBeVisible();
  await card.evaluate((e) => { e.dataset.kept = '1'; });
  // the widget asks every 5 s; the demo's answer differs only in its times
  await page.waitForTimeout(6500);
  await expect(page.locator('.w-klipper .kp-card[data-kept="1"]')).toHaveCount(1);
});

test('a row that does not fit is left out whole, the temperatures first', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await open(page, config([{ id: 'all', type: 'klipper', x: 0, y: 0, w: 6, h: 4, options: {} }]));
  const u1 = page.locator('.w-klipper .kp-card').nth(0);
  await expect(u1.locator('.kp-time')).toBeVisible();
  await expect(u1.locator('.kp-temps')).toBeHidden();
  // rows go in a fixed order, the temperatures first, then the info line, then the tool heads: how many go depends on
  // the fonts (Linux's are a little taller), the order does not
  const shown = await u1.evaluate((card) => ['kp-temps', 'kp-info', 'kp-tools'].map((c) => {
    const row = card.querySelector('.' + c);
    return !!row && row.checkVisibility();
  }));
  for (let i = 1; i < shown.length; i++) if (shown[i - 1]) expect(shown[i]).toBe(true);
  // nothing is cut in half: every card's rows fit in it
  for (const c of await page.locator('.w-klipper .kp-card').all()) {
    expect(await c.evaluate((e) => e.scrollHeight - e.clientHeight)).toBeLessThanOrEqual(1);
  }
});

test('it speaks the panel language', async ({ page }) => {
  await open(page, config(big(), { language: 'tr' }));
  const all = page.locator('.w-klipper .kp-card');
  await expect(all.nth(0).locator('.kp-status')).toHaveText('Yazdırıyor · 37%');
  await expect(all.nth(0).locator('.kp-info')).toHaveText(/^Katman 77\/208/);
  await expect(all.nth(1).locator('.kp-status')).toHaveText('Bitti');
});

test('the widget follows the saved settings: off, and printers renamed', async ({ page }) => {
  await open(page, { ...config(big()), klipper: { enabled: false, printers: [{ name: 'Snapmaker U1', host: '192.168.1.50', port: 7125 }] } });
  await expect(page.locator('.w-klipper .empty')).toHaveText('Turn on Klipper printers in Settings › General');
  await open(page, { ...config(big({ printer: 'Bench' })), klipper: { enabled: true, printers: [{ name: 'Bench', host: '192.168.1.50', port: 7125 }] } });
  await expect(page.locator('.w-klipper .kp-name')).toHaveText('Bench');
});

// Settings › General › Klipper printers: the API key is write-only, so the page offers to remove a saved one
async function openSettings(page, printers) {
  await page.goto('/panel/style.css');
  await page.evaluate((k) => { localStorage.clear(); localStorage.setItem('pb-demo-config', JSON.stringify({ display: { language: 'en', theme: 'default' }, pages: [], klipper: k })); },
    { enabled: true, printers });
  await page.goto('/settings/#general');
}

test('Remove the saved key sends an empty key, and typing then clearing the field keeps it removed', async ({ page }) => {
  await openSettings(page, [{ name: 'U1', host: '192.168.1.50', port: 7125, apiKeySet: true }]);
  const row = page.locator('#klipperPrinters .klipper-printer');
  await expect(row.locator('input[type=password]')).toHaveAttribute('placeholder', '••••••••');
  expect(await page.evaluate(() => 'apiKey' in cfg.klipper.printers[0])).toBe(false); // left out: the agent keeps it
  await row.locator('.klipper-remove-key').click();
  expect(await page.evaluate(() => cfg.klipper.printers[0].apiKey)).toBe('');
  await expect(row.locator('.klipper-remove-key')).toHaveCount(0);
  await expect(row.locator('input[type=password]')).toHaveAttribute('placeholder', 'API key (optional)');
  await row.locator('input[type=password]').fill('x');
  await page.locator('#klipperAdd').click(); // redraws the printer list while a replacement key is typed
  await page.locator('#klipperPrinters .klipper-printer').first().locator('input[type=password]').fill('');
  expect(await page.evaluate(() => cfg.klipper.printers[0].apiKey)).toBe('');
  // reloading via Apply JSON strips non-enumerable properties; render restores pending removal
  await page.evaluate(() => { cfg = JSON.parse(JSON.stringify(cfg)); renderKlipper(); });
  await page.locator('#klipperPrinters .klipper-printer').first().locator('input[type=password]').fill('z');
  await page.locator('#klipperPrinters .klipper-printer').first().locator('input[type=password]').fill('');
  expect(await page.evaluate(() => cfg.klipper.printers[0].apiKey)).toBe('');
  expect(await page.evaluate(() => JSON.stringify(cfg.klipper.printers[0]))).not.toContain('removing');

  // same for OctoPrint printers
  await page.evaluate(() => {
    cfg.octoPrint = { enabled: true, printers: [{ name: 'MK4', host: '192.168.1.60', port: 80, apiKeySet: true }] };
    renderOctoPrint();
  });
  const opRow = () => page.locator('#octoprintPrinters .octoprint-printer').first();
  await opRow().getByRole('button', { name: 'Remove the saved key' }).click();
  expect(await page.evaluate(() => cfg.octoPrint.printers[0].apiKey)).toBe('');
  await opRow().locator('input[type=password]').fill('y');
  await page.locator('#octoprintAdd').click();
  await opRow().locator('input[type=password]').fill('');
  expect(await page.evaluate(() => cfg.octoPrint.printers[0].apiKey)).toBe('');
  await page.evaluate(() => { cfg = JSON.parse(JSON.stringify(cfg)); renderOctoPrint(); });
  await opRow().locator('input[type=password]').fill('w');
  await opRow().locator('input[type=password]').fill('');
  expect(await page.evaluate(() => cfg.octoPrint.printers[0].apiKey)).toBe('');
  expect(await page.evaluate(() => JSON.stringify(cfg.octoPrint.printers[0]))).not.toContain('removing');
});

test('without a saved key there is nothing to remove', async ({ page }) => {
  await openSettings(page, [{ name: 'U1', host: '192.168.1.50', port: 7125 }]);
  await expect(page.locator('#klipperPrinters .klipper-printer')).toHaveCount(1);
  await expect(page.locator('#klipperPrinters .klipper-remove-key')).toHaveCount(0);
});

test('four printers in a 4 × 3 widget each keep their name, state and bar, and the list scrolls', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  const printers = ['A', 'B', 'C', 'D'].map((name, i) => ({ name, host: '192.168.1.' + (50 + i), port: 7125 }));
  await open(page, { ...config([{ id: 'four', type: 'klipper', x: 0, y: 0, w: 4, h: 3, options: {} }]), klipper: { enabled: true, printers } });
  const cards = page.locator('.w-klipper .kp-card');
  await expect(cards).toHaveCount(4);
  for (const c of await cards.all()) {
    // nothing is cut in half: the rows a card keeps fit in it
    expect(await c.evaluate((e) => e.scrollHeight - e.clientHeight)).toBeLessThanOrEqual(1);
    await c.scrollIntoViewIfNeeded();
    await expect(c.locator('.kp-name')).toBeInViewport({ ratio: 1 });
  }
});

test('a Test answer for an address changed meanwhile is not shown, and an edited row shows no live state', async ({ page }) => {
  await openSettings(page, [{ name: 'U1', host: '192.168.1.50', port: 7125 }]);
  const row = page.locator('#klipperPrinters .klipper-printer');
  await page.evaluate(() => {
    const original = window.fetch;
    window.releaseTest = null;
    window.fetch = (url, ...rest) => String(url).includes('/api/klipper/test')
      ? new Promise((resolve) => { window.releaseTest = () => resolve(original(url, ...rest)); })
      : original(url, ...rest);
  });
  await row.getByRole('button', { name: 'Test' }).click();
  await expect.poll(() => page.evaluate(() => typeof window.releaseTest)).toBe('function');
  await row.locator('input[aria-label="IP address"], input[placeholder="IP address"]').first().fill('192.168.1.60');
  await page.evaluate(() => window.releaseTest());
  await page.waitForTimeout(300);
  await expect(row.locator('.klipper-state')).toHaveText('');
  // the live refresh (every 3 s) still reads the saved printer: it leaves the edited row alone
  await page.waitForTimeout(3500);
  await expect(row.locator('.klipper-state')).toHaveText('');
});

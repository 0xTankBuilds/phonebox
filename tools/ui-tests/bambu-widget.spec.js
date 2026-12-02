// The Bambu Lab printer widget: each printer's state and report from /api/bambu (the demo serves an X2D halfway through a
// print and an A1 that finished), the time left counted down from when the printer sent it, and the finish time.
const { test, expect } = require('@playwright/test');

const config = (options = {}, display = { language: 'en' }) => ({
  night: { enabled: false }, rules: [], shortcuts: [], display,
  pages: [{ id: 'one', title: 'One', widgets: [{ id: 'bb', type: 'bambu', x: 0, y: 0, w: 6, h: 6, options }] }],
});

async function open(page, cfg) {
  await page.goto('/panel/');
  await page.evaluate((c) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  }, cfg);
  await page.reload();
}

const cards = (page) => page.locator('.w-bambu .bb-card');

test('every printer gets a card with its progress, time left, finish time, layer, file and temperatures', async ({ page }) => {
  await open(page, config());
  await expect(cards(page)).toHaveCount(2);
  const x2d = cards(page).nth(0);
  await expect(x2d).toBeVisible();
  await expect(x2d.locator('.bb-name')).toHaveText('X2D');
  await expect(x2d.locator('.bb-status')).toHaveText('Printing · 42%');
  await expect(x2d.locator('.bb-bar > i')).toHaveAttribute('style', /width: 42%/);
  // 97 minutes sent 30 seconds ago: a minute and a half have not passed, so 1 h 36 min (rounded) are left
  await expect(x2d.locator('.bb-time b')).toHaveText(/^1 h 3[67] min left$/);
  await expect(x2d.locator('.bb-time span')).toHaveText(/^done at (\w{3} )?\d\d:\d\d$/);
  await expect(x2d.locator('.bb-info')).toHaveText('Layer 118/284 · Planetary gearbox v3');
  await expect(x2d.locator('.bb-temps')).toHaveText(/Nozzle 220\/220°\s*Bed 60\/60°\s*Chamber 38°/);
  const a1 = cards(page).nth(1);
  await expect(a1.locator('.bb-status')).toHaveText('Finished');
  await expect(a1.locator('.bb-time')).toHaveCount(0);
  await expect(a1.locator('.bb-info')).toHaveText('Cable clips');
});

test('the printer option shows one printer, and the options hide the file name and the temperatures', async ({ page }) => {
  await open(page, config({ printer: 'a1', file: false, temps: false }));
  await expect(cards(page)).toHaveCount(1);
  await expect(cards(page).locator('.bb-name')).toHaveText('A1');
  await expect(cards(page).locator('.bb-info')).toHaveCount(0);
  await expect(cards(page).locator('.bb-temps')).toHaveCount(0);
  await open(page, config({ printer: 'Nope' }));
  await expect(page.locator('.w-bambu .empty')).toHaveText('No printer with this name');
});

test('it speaks the panel language', async ({ page }) => {
  await open(page, config({}, { language: 'tr' }));
  await expect(cards(page).nth(0).locator('.bb-status')).toHaveText('Yazdırıyor · 42%');
  await expect(cards(page).nth(0).locator('.bb-info')).toHaveText(/^Katman 118\/284/);
  await expect(cards(page).nth(1).locator('.bb-status')).toHaveText('Bitti');
});

test('a changed certificate and another failure of the secure connection get their own lines', async ({ page }) => {
  // the demo's own /api/bambu is replaced: the page's fetch is wrapped once the demo has installed its own
  await page.addInitScript(() => {
    const native = window.fetch.bind(window);
    let demo = null;
    const answer = { enabled: true, printers: [
      { name: 'X2D', state: 'error', errorKind: 'pinChanged', updated: null, job: null },
      { name: 'A1', state: 'error', errorKind: 'tls', updated: null, job: null },
    ] };
    const wrapped = (input, init) => new URL(String(input), location.href).pathname.endsWith('/api/bambu')
      ? Promise.resolve(new Response(JSON.stringify(answer), { headers: { 'Content-Type': 'application/json' } }))
      : demo(input, init);
    Object.defineProperty(window, 'fetch', { configurable: true, get: () => (demo ? wrapped : native), set: (f) => { demo = f; } });
  });
  await open(page, config());
  await expect(cards(page)).toHaveCount(2);
  await expect(cards(page).nth(0).locator('.st-error')).toHaveText("The printer's certificate is not the pinned one. Press Test in Settings again.");
  await expect(cards(page).nth(1).locator('.st-error')).toHaveText(/^A secure connection to the printer could not be made/);
});

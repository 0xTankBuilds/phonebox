// A key's picture follows the settings while the panel stays open (#1346): a picture uploaded, replaced or removed on
// the computer reaches the key at the next settings read. The browser keeps every image it decoded by its address for
// as long as the page lives, whatever the agent answers, so the same address would keep showing the old picture.
const { test, expect } = require('@playwright/test');

const svg = (size, fill) => `<svg xmlns="http://www.w3.org/2000/svg" width="${size}" height="${size}" viewBox="0 0 10 10"><rect width="10" height="10" fill="${fill}"/></svg>`;
// what the agent serves for the key: the upload first, the program's own icon once the upload is removed
const UPLOAD = svg(256, '#e11d48'), PROGRAM = svg(32, '#2563eb');

async function open(page, shortcut, widget = {}) {
  const served = { picture: UPLOAD, requests: [] };
  await page.route((url) => url.pathname.endsWith('/agent/api/shortcuts/icon'), (route) => {
    const q = new URL(route.request().url()).searchParams;
    served.requests.push(q.get('upload'));
    if (q.get('upload') === 'true' && served.picture !== UPLOAD) return route.fulfill({ status: 404, body: '' });
    route.fulfill({ contentType: 'image/svg+xml', body: served.picture });
  });
  await page.addInitScript((config) => localStorage.setItem('pb-demo-config', config), JSON.stringify({
    night: { enabled: false }, rules: [], shortcuts: [shortcut],
    pages: [{ id: 'icon-test', title: 'Keys', widgets: [{ id: 'b0', type: 'button', x: 0, y: 0, w: 4, h: 6, options: { id: shortcut.id, ...widget } }] }],
  }));
  await page.goto('/panel/');
  return served;
}

/** Changes the shortcut the way the agent's config does after an upload changed, as the settings page's save would. */
const settingsChanged = (page, change) => page.evaluate((c) => {
  const cfg = JSON.parse(localStorage.getItem('pb-demo-config'));
  Object.assign(cfg.shortcuts[0], c);
  localStorage.setItem('pb-demo-config', JSON.stringify(cfg));
  localStorage.setItem('pb-demo-version', JSON.stringify(JSON.parse(localStorage.getItem('pb-demo-version') || '1') + 1));
}, change);

const naturalWidth = (img) => img.evaluate((el) => el.complete ? el.naturalWidth : 0);

test('a removed upload makes way for the program\'s own icon without reloading the panel', async ({ page }) => {
  const served = await open(page, { id: 'prog', label: 'Program', icon: '🖥️', color: '#6b7280', iconRev: 11, iconUpload: true });
  const img = page.locator('[data-id="icon-test"] .key .k-icon img');
  await expect.poll(() => naturalWidth(img)).toBe(256);
  served.picture = PROGRAM;
  // the agent's answer after the upload was removed: the program's own icon, with that icon's revision
  await settingsChanged(page, { iconRev: 22, iconUpload: false });
  await expect.poll(() => naturalWidth(img), { timeout: 10_000 }).toBe(32);
  await expect(page.locator('[data-id="icon-test"] .key .k-icon')).not.toHaveClass(/k-icon-up/);
});

test('a replaced upload shows the new picture without reloading the panel', async ({ page }) => {
  const served = await open(page, { id: 'art', label: 'Artwork', icon: '🎨', color: '#6b7280', iconRev: 11, iconUpload: true });
  const img = page.locator('[data-id="icon-test"] .key .k-icon img');
  await expect.poll(() => naturalWidth(img)).toBe(256);
  served.picture = svg(128, '#16a34a');
  await settingsChanged(page, { iconRev: 33, iconUpload: true });
  await expect.poll(() => naturalWidth(img), { timeout: 10_000 }).toBe(128);
});

test('a filled Big button whose upload was removed shows the program\'s own icon, not the old picture', async ({ page }) => {
  const served = await open(page, { id: 'prog', label: 'Program', icon: '🖥️', color: '#6b7280', iconRev: 11, iconUpload: true }, { cover: true });
  const key = page.locator('[data-id="icon-test"] .key');
  await expect(key).toHaveClass(/k-cover/);
  served.picture = PROGRAM;
  await settingsChanged(page, { iconRev: 22, iconUpload: false });
  await expect(key).not.toHaveClass(/k-cover/, { timeout: 10_000 });
  await expect.poll(() => naturalWidth(key.locator('.k-icon img')), { timeout: 10_000 }).toBe(32);
});

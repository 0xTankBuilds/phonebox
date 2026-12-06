const { test, expect } = require('@playwright/test');

// The app's own update over the paired link (#1274): on a phone that is not on USB, the status line's update notice
// becomes a button that asks the Android bridge to fetch the app from the agent. The bridge is faked here, before
// main.js builds it, so it comes from an init script; the demo's state carries the pending update.
async function panel(page, { route, bridge = true, version = '0.0.1', update = {} }) {
  await page.addInitScript(({ route, bridge, version, update }) => {
    window.__demoUpdate = { latest: '9.9.9', app: true, agent: false, wifiApk: true, ...update };
    window.__updates = 0;
    window.Android = { transport: () => route };
    if (version) window.Android.version = () => version;
    if (bridge) window.Android.updateApp = () => { window.__updates++; };
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'home', title: 'Home', enabled: true, widgets: [{ id: 'c', type: 'clock', x: 0, y: 0, w: 12, h: 6, options: {} }] }] }));
  }, { route, bridge, version, update });
  await page.goto('/panel/');
  await expect(page.locator('.status')).toBeVisible();
  return page.locator('.status .upd');
}

test('over Wi-Fi a tap on the update notice asks the phone to update itself', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  const upd = await panel(page, { route: 'wifi' });
  // rich() draws the ⬆ as an icon, so the text starts with its space
  await expect(upd).toHaveText(' 9.9.9: tap to update');
  await expect(upd).toHaveClass(/tap/);
  await upd.click();
  await expect.poll(() => page.evaluate(() => window.__updates)).toBe(1);
  // a keyboard works it too, like a button
  await expect(upd).toHaveAttribute('role', 'button');
  await upd.focus();
  await page.keyboard.press('Enter');
  await page.keyboard.press(' ');
  await expect.poll(() => page.evaluate(() => window.__updates)).toBe(3);

  // the phone's progress replaces the notice while it lasts, and a failure says what to do
  await page.evaluate(() => window.onAppUpdate('downloading'));
  await expect(upd).toHaveText(' Getting the update from the computer…');
  await page.evaluate(() => window.onAppUpdate('confirm'));
  await expect(upd).toHaveText(' Confirm the install on the screen');
  await page.evaluate(() => window.onAppUpdate('idle'));             // back from the installer's dialog
  await expect(upd).toHaveText(' 9.9.9: tap to update');
  await page.evaluate(() => window.onAppUpdate('failed'));
  await expect(page.locator('#toast')).toContainText('The app update failed');
  expect(errors).toEqual([]);
});

test('a pinned panel and an APK the computer is still fetching say what to do', async ({ page }) => {
  const upd = await panel(page, { route: 'wifi' });
  await page.evaluate(() => window.onAppUpdate('pinned'));
  await expect(page.locator('#toast')).toContainText('Unpin the panel to update');
  await expect(upd).toHaveText(' 9.9.9: tap to update');
  await page.evaluate(() => window.onAppUpdate('preparing'));
  await expect(page.locator('#toast')).toContainText('Tap again in a minute');
  await expect(upd).toHaveText(' 9.9.9: tap to update');
});

test('the notice follows this phone’s own version, not the last phone that spoke to the agent', async ({ page, context }) => {
  // this phone is current while another one is not: no app notice at all
  await panel(page, { route: 'wifi', version: '9.9.9' });
  await expect(page.locator('.status .upd')).toHaveCount(0);
  // ... and with an agent update pending too, the plain notice
  const agent = await panel(await context.newPage(), { route: 'wifi', version: '9.9.9', update: { agent: true } });
  await expect(agent).toHaveText(' 9.9.9 available');
  await expect(agent).not.toHaveClass(/tap/);
  // this phone is older while the last one to speak was current
  const older = await panel(await context.newPage(), { route: 'wifi', version: '9.9.8', update: { app: false, agent: true } });
  await expect(older).toHaveText(' 9.9.9: tap to update');
});

test('without the agent’s APK or the app’s bridge call it still says to plug in USB, and USB keeps the plain notice', async ({ page, context }) => {
  // a release without SHA256SUMS, or an agent without the path
  const noApk = await panel(page, { route: 'wifi', update: { wifiApk: null } }); // undefined would not survive addInitScript's JSON
  await expect(noApk).toHaveText(' 9.9.9: plug in USB to update');
  await expect(noApk).not.toHaveClass(/tap/);

  const oldApp = await panel(await context.newPage(), { route: 'wifi', bridge: false });
  await expect(oldApp).toHaveText(' 9.9.9: plug in USB to update');
  await expect(oldApp).not.toHaveClass(/tap/);

  const usb = await panel(await context.newPage(), { route: 'usb' });
  await expect(usb).toHaveText(' 9.9.9 available');
  await expect(usb).not.toHaveClass(/tap/);
});

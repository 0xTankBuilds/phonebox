// The Website status widget: each site's state, status code or response time from /api/websites (the demo makes the
// results up in the settings' order: the first two sites are up, the third answers 502), the sites a widget lists, what it
// says when the section is off, and "autoHide": the widget gives its place away while every site it shows is up.
const { test, expect } = require('@playwright/test');

const site = (name) => ({ name, url: 'https://' + name.toLowerCase().replace(/ /g, '-') + '.example' });
const config = (widgets, websites = { enabled: true, sites: [site('Home Assistant'), site('Jellyfin'), site('Blog')] }, display = { language: 'en' }) => ({
  night: { enabled: false }, rules: [], shortcuts: [], display, websites,
  pages: [{ id: 'one', title: 'One', widgets }],
});
const widget = (options = {}, size = { w: 6, h: 4 }) => [{ id: 'ws', type: 'websites', x: 0, y: 0, ...size, options }];

async function open(page, cfg) {
  await page.goto('/panel/');
  await page.evaluate((c) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  }, cfg);
  await page.reload();
}

test('every site gets a row with its state; a site that is down shows its code and why, and the title counts it', async ({ page }) => {
  await open(page, config(widget()));
  const rows = page.locator('.w-websites .ws-row');
  await expect(rows).toHaveCount(3);
  await expect(rows.nth(0).locator('.ws-name')).toHaveText('Home Assistant');
  await expect(rows.nth(0)).toHaveClass(/ws-up/);
  await expect(rows.nth(0).locator('.ws-detail')).toHaveText('84 ms');
  await expect(rows.nth(2)).toHaveClass(/ws-down/);
  await expect(rows.nth(2).locator('.ws-detail')).toHaveText('502 · unexpected status');
  await expect(page.locator('.w-websites .w-sub')).toHaveText('1 down');
  // the address never reaches the panel
  await expect(page.locator('.w-websites')).not.toContainText('.example');
});

test('a widget shows only the sites it lists, by name or id, and can leave the response times out', async ({ page }) => {
  await open(page, config(widget({ sites: 'jellyfin, home-assistant', times: false })));
  const rows = page.locator('.w-websites .ws-row');
  await expect(rows).toHaveCount(2);
  await expect(rows.locator('.ws-name')).toHaveText(['Home Assistant', 'Jellyfin']);
  await expect(rows.nth(0).locator('.ws-detail')).toHaveText('200');
});

test('an entry is a site id before it is a name, as the agent picks them', async ({ page }) => {
  // "Home Server" gets the id home-server, the site named "home-server" gets home-server-2
  const sites = { enabled: true, sites: [{ ...site('Home Server'), id: 'home-server' }, { ...site('home-server'), id: 'home-server-2' }] };
  await open(page, config(widget({ sites: 'home-server' }), sites));
  await expect(page.locator('.w-websites .ws-name')).toHaveText(['Home Server']);
  await open(page, config(widget({ sites: 'home-server-2' }), sites));
  await expect(page.locator('.w-websites .ws-name')).toHaveText(['home-server']);
});

test('with the section off, or no sites, the widget says where to set it up', async ({ page }) => {
  await open(page, config(widget(), { enabled: false, sites: [site('Blog')] }));
  await expect(page.locator('.w-websites .empty')).toHaveText('Turn on Website status in Settings › General');
  await open(page, config(widget(), { enabled: true, sites: [] }));
  await expect(page.locator('.w-websites .empty')).toHaveText('No sites. Add them in Settings › General › Website status');
});

test('with autoHide the widget is hidden while every site it shows is up, and comes back when one is down', async ({ page }) => {
  // two sites: both up in the demo
  await open(page, config([...widget({ autoHide: true }), { id: 'c', type: 'clock', x: 6, y: 0, w: 6, h: 4 }],
    { enabled: true, sites: [site('Home Assistant'), site('Jellyfin')] }));
  await expect(page.locator('.w-clock')).toBeVisible();
  await expect(page.locator('.w-websites')).toBeHidden();
  // a third site that is down: the widget shows again
  await open(page, config(widget({ autoHide: true })));
  await expect(page.locator('.w-websites')).toBeVisible();
  await expect(page.locator('.w-websites .ws-down')).toHaveCount(1);
  // without autoHide it stays when all are up
  await open(page, config(widget(), { enabled: true, sites: [site('Home Assistant'), site('Jellyfin')] }));
  await expect(page.locator('.w-websites .ws-up')).toHaveCount(2);
});

test('it speaks the panel language', async ({ page }) => {
  await open(page, config(widget(), undefined, { language: 'it' }));
  await expect(page.locator('.w-websites .w-title')).toContainText('Siti web');
  await expect(page.locator('.w-websites .ws-down .ws-detail')).toHaveText('502 · stato inatteso');
  await expect(page.locator('.w-websites .w-sub')).toHaveText('1 giù');
});

test('a short widget scrolls the rows and keeps a down site readable without colour', async ({ page }) => {
  await open(page, config(widget({}, { w: 6, h: 1 })));
  await expect(page.locator('.w-websites .ws-list')).toHaveCSS('overflow-y', 'auto');
  await expect(page.locator('.w-websites .ws-down .ws-detail')).toBeVisible();
});

test('the demo gives colliding fallback ids distinct numbers, as the agent does', async ({ page }) => {
  await open(page, config(widget({ sites: 'home-server-2' }), { enabled: true, sites: [site('Home Server'), site('home-server')] }));
  await expect(page.locator('.w-websites .ws-name')).toHaveText('home-server');
});

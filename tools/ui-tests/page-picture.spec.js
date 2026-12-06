const { test, expect } = require('@playwright/test');

// A page's own picture for its photo background (#1328): the source "A picture for this page" draws one uploaded
// picture, dimmed and blurred, instead of the Photo frame's pictures. The demo passes a page's pictureRev through
// like the agent's ToPublic (for a page whose source is "image" only); the picture itself is mocked here.
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64');
const PAGE = (photoBg, extra = {}) => ({ id: 'bg', title: 'Background', enabled: true, photoBg, ...extra, widgets: [
  { id: 'note', type: 'note', x: 0, y: 0, w: 6, h: 6, options: { text: 'Background sample' } } ] });

async function show(page, pages) {
  await page.goto('/panel/style.css');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 }, pages }));
  }, pages);
  await page.goto('/panel/');
  await expect(page.locator('.w-note').first()).toBeVisible();
}

test('a page with its own picture draws it once, dimmed and blurred, from its revision', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  const asked = [];
  await page.route('**/agent/api/wallpaper*', (route) => { asked.push(route.request().url()); route.fulfill({ body: PNG, contentType: 'image/png' }); });
  // a revision past 2^53, as text: as a JavaScript number two pictures could share an address
  await show(page, [PAGE({ enabled: true, dim: 60, blur: 6, source: 'image' }, { pictureRev: '9019088123725100162' })]);
  await expect(page.locator('.page-bg')).toHaveCount(1);
  await expect(page.locator('.page-bg-img')).toHaveCount(1); // one picture, no crossfading pair
  const img = page.locator('.page-bg-img.on');
  await expect(img).toBeVisible();
  expect(await img.getAttribute('src')).toBe('/agent/api/wallpaper?page=bg&v=9019088123725100162');
  expect(await page.locator('.page-bg-dim').evaluate((n) => getComputedStyle(n).backgroundColor)).toBe('rgba(0, 0, 0, 0.6)');
  expect(await page.locator('.page-bg').evaluate((n) => n.style.getPropertyValue('--pb-blur'))).toBe('6px');
  expect(await img.evaluate((n) => getComputedStyle(n).filter)).toBe('blur(6px)');
  // the Photo frame's pictures are never asked for this page
  expect(asked.every((u) => u.includes('page=bg'))).toBe(true);
  expect(errors).toEqual([]);
});

test('a page set to its own picture but without one keeps the wallpaper', async ({ page }) => {
  let photos = 0;
  await page.route('**/agent/api/photos*', (route) => { photos++; route.continue(); });
  await show(page, [PAGE({ enabled: true, source: 'image' })]);
  await expect(page.locator('.page-bg')).toHaveCount(0);
  await page.waitForTimeout(1500);
  expect(photos).toBe(0);
});

test('the blur also softens the Photo frame pictures, and out-of-range values are clamped', async ({ page }) => {
  await show(page, [PAGE({ enabled: true, blur: 50, dim: 500 })]);
  await expect(page.locator('.page-bg-img')).toHaveCount(2);
  expect(await page.locator('.page-bg').evaluate((n) => n.style.getPropertyValue('--pb-blur'))).toBe('20px');
  expect(await page.locator('.page-bg-dim').evaluate((n) => n.style.getPropertyValue('--pb-dim'))).toBe('0.9');
});

test('settings: the source and blur are saved with the page; a new page asks for a save first', async ({ page }) => {
  await show(page, [PAGE({ enabled: true, dim: 45 })]);
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#pages');
  const source = page.locator('#peHead select[aria-label="Picture"]');
  await expect(source).toHaveValue('photos');
  const blur = page.locator('#peHead input[type="range"][aria-label="Blur"]');
  await blur.evaluate((el) => { el.value = '8'; el.dispatchEvent(new Event('input', { bubbles: true })); });
  await source.selectOption('image');
  // a saved page: the picture can be chosen at once
  await expect(page.locator('#peHead button', { hasText: 'Choose a picture…' })).toBeVisible();
  await expect(page.locator('#peHead')).toContainText('without one the page keeps the wallpaper');
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  const saved = await page.evaluate(async () => (await (await fetch('/api/settings')).json()).pages[0].photoBg);
  expect(saved).toEqual({ enabled: true, dim: 45, blur: 8, source: 'image' });

  // a page that was never saved has no id the agent knows: the upload waits for a save
  await page.evaluate(() => { cfg.pages.push({ id: '', title: 'New', enabled: true, widgets: [], photoBg: { enabled: true, dim: 45, blur: 0, source: 'image' } });
    selPage = cfg.pages.length - 1; renderPages(); });
  await expect(page.locator('#peHead')).toContainText('Save the settings once before choosing a picture for a new page.');
  await expect(page.locator('#peHead button', { hasText: 'Choose a picture…' })).toHaveCount(0);
});

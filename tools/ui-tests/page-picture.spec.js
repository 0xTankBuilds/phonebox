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

test('the crop places and zooms the page picture, and out-of-range values are clamped', async ({ page }) => {
  await page.route('**/agent/api/wallpaper*', (route) => route.fulfill({ body: PNG, contentType: 'image/png' }));
  await show(page, [PAGE({ enabled: true, source: 'image', blur: 6, cropX: 20, cropY: 500, cropZoom: 200 }, { pictureRev: '1' })]);
  const img = page.locator('.page-bg-img.on');
  await expect(img).toBeVisible();
  const css = await img.evaluate((n) => { const s = getComputedStyle(n); return [s.objectPosition, s.transform, s.filter]; });
  // the blur is divided by the zoom, which enlarges it again: 6 px on screen
  expect(css).toEqual(['20% 100%', 'matrix(2, 0, 0, 2, 0, 0)', 'blur(3px)']);
});

test('settings: clicking the thumbnail opens the crop, which is kept only when applied and starts over with a new picture', async ({ page }) => {
  // a picture three times as wide as it is high: wider than the panel, so at 100 % it moves sideways only
  const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="400"><rect width="1200" height="400" fill="teal"/></svg>';
  await show(page, [PAGE({ enabled: true, dim: 45, blur: 0, source: 'image' })]);
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#pages');
  // the demo answers fetch inside the page and serves no picture: these two addresses are answered here
  await page.evaluate((svg) => {
    const demoFetch = window.fetch;
    window.fetch = async (url, options) => String(url).startsWith('/api/wallpaper?page=') ? new Response(new Blob([svg], { type: 'image/svg+xml' }))
      : String(url).startsWith('/api/settings/wallpaper?page=') ? Response.json({}) : demoFetch(url, options);
    pagePics.clear(); renderPageEditor();
  }, svg);
  const crop = () => page.evaluate(() => { const { cropX, cropY, cropZoom } = cfg.pages[0].photoBg; return { cropX, cropY, cropZoom }; });
  const frame = page.locator('#picCrop');
  const drag = async (dx, dy) => {
    const b = await frame.boundingBox();
    await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2);
    await page.mouse.down(); await page.mouse.move(b.x + b.width / 2 + dx, b.y + b.height / 2 + dy, { steps: 4 }); await page.mouse.up();
  };
  await page.locator('#pagePicCrop').click();
  await drag(60, 40);
  await page.locator('#modalClose').click(); // Cancel keeps the page as it was
  expect((await crop()).cropX).toBeUndefined();
  await expect(page.locator('#picCropApply')).toHaveCount(0);
  await expect(page.locator('#save')).toBeDisabled();

  await page.locator('#pagePicCrop').click();
  await drag(60, 40);
  await page.locator('#picCropApply').click();
  const moved = await crop();
  expect(moved.cropX).toBeLessThan(50); // dragged to the right: more of the left side
  expect(moved.cropY).toBe(50); // nothing outside the frame above or below
  expect(moved.cropZoom).toBe(100);

  await page.locator('#pagePicCrop').click();
  await page.locator('#modalBody input[type="range"]').fill('200');
  await drag(0, 5000); // past the top edge
  await page.locator('#picCropApply').click();
  expect(await crop()).toMatchObject({ cropY: 0, cropZoom: 200 });
  expect(await page.locator('#pagePicCrop img').evaluate((n) => n.style.transform)).toBe('scale(2)');
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  expect(await page.evaluate(async () => (await (await fetch('/api/settings')).json()).pages[0].photoBg.cropZoom)).toBe(200);

  await page.locator('#pagePicRow input[type="file"]').setInputFiles({ name: 'new.png', mimeType: 'image/png', buffer: PNG });
  await expect.poll(crop).toEqual({ cropX: 50, cropY: 50, cropZoom: 100 });
});

// The Now playing widget's Align option: Start (the default) keeps the cover, the track and the buttons on the reading
// side; Center puts the cover with the track, a shorter progress bar, and the buttons with the volume row, in the
// middle of the card.
const { test, expect } = require('@playwright/test');

async function open(page, options, w = 12, h = 6) {
  await page.setViewportSize({ width: 900, height: 420 });
  await page.goto('/panel/');
  await page.evaluate(({ options, w, h }) => {
    const cfg = JSON.parse(localStorage.getItem('pb-demo-config') || 'null') || {};
    localStorage.setItem('pb-demo-config', JSON.stringify({ ...cfg, rules: [], shortcuts: cfg.shortcuts || [], pages: [
      { id: 'home', title: 'Home', icon: '', enabled: true, widgets: [{ id: 'media', type: 'media', x: 0, y: 0, w, h, options }] }] }));
  }, { options, w, h });
  await page.reload();
  await expect(page.locator('.w-media .m-controls')).toBeVisible();
}

/** How far the middle of the cover-and-track group, of the progress bar and of the button row are from the middle of
 * the card, in px, and the bar's share of the card's width. */
const offsets = (page) => page.locator('.w-media').evaluate((w) => {
  const mid = (r) => (r.left + r.right) / 2;
  const span = (els) => { const r = els.map((e) => e.getBoundingClientRect()).filter((x) => x.width > 0); return { left: Math.min(...r.map((x) => x.left)), right: Math.max(...r.map((x) => x.right)) }; };
  const card = mid(w.getBoundingClientRect());
  const top = span([w.querySelector('.art-wrap'), w.querySelector('.m-text')]);
  const controls = span([...w.querySelector('.m-controls').children]);
  const bar = w.querySelector('.m-progress').getBoundingClientRect();
  return { top: Math.abs(mid(top) - card), controls: Math.abs(mid(controls) - card), bar: Math.abs(mid(bar) - card),
    barShare: bar.width / w.getBoundingClientRect().width };
});

test('Align Center puts the cover with the track and the buttons in the middle of the card', async ({ page }) => {
  await open(page, { align: 'center' });
  await expect(page.locator('.w-media')).toHaveClass(/media-centered/);
  const o = await offsets(page);
  expect(o.top).toBeLessThanOrEqual(2);
  expect(o.controls).toBeLessThanOrEqual(2);
  expect(o.bar).toBeLessThanOrEqual(2);
  expect(o.barShare).toBeLessThan(0.75);
  await expect(page.locator('.w-media .volr')).toBeVisible();
});

test('Align Center also centers the buttons of a narrow card without the volume row', async ({ page }) => {
  await open(page, { align: 'center' }, 3, 3);
  await expect(page.locator('.w-media .vol')).toBeHidden();
  expect((await offsets(page)).controls).toBeLessThanOrEqual(2);
});

test('without the option the widget keeps its layout on the reading side', async ({ page }) => {
  await open(page, {});
  await expect(page.locator('.w-media')).not.toHaveClass(/media-centered/);
  const o = await offsets(page);
  expect(o.top).toBeGreaterThan(20);
  expect(o.barShare).toBeGreaterThan(0.85);
});

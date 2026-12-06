const { test, expect } = require('@playwright/test');

// #1207: the night clock was sized by the screen's height alone, so a phone held upright cut its digits off
async function openNight(page, size, hour12) {
  await page.setViewportSize(size);
  await page.clock.install({ time: new Date('2026-01-01T12:36:00') });
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).not.toHaveCount(0);
  await page.evaluate(async (hour12) => {
    const key = 'pb-demo-config'; // the demo reloads its saved config every so often: keep the settings there as well
    const night = { enabled: true, start: '00:00', end: '23:59', brightness: 0.02 };
    const saved = JSON.parse(localStorage.getItem(key) || '{}');
    const display = { ...(saved.display || {}), hour12 };
    localStorage.setItem(key, JSON.stringify({ ...saved, night, display }));
    const panel = await import('/panel/main.js');
    panel.cfg.night = night;
    panel.cfg.display = { ...panel.cfg.display, hour12 };
  }, hour12);
  await page.clock.runFor(1_100);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  const clock = page.locator('#nClock');
  await expect(clock).not.toHaveText('');
  return clock;
}

for (const hour12 of [false, true]) {
  test(`an upright phone shows the whole night clock (${hour12 ? '12' : '24'}-hour)`, async ({ page }) => {
    const clock = await openNight(page, { width: 432, height: 960 }, hour12);
    if (hour12) await expect(clock).toContainText(/pm/i);
    const box = await clock.boundingBox();
    const inner = await clock.evaluate((el) => ({ scroll: el.scrollWidth, client: el.clientWidth }));
    expect(box.x).toBeGreaterThanOrEqual(0);
    expect(box.x + box.width).toBeLessThanOrEqual(432);
    expect(inner.scroll).toBeLessThanOrEqual(inner.client + 1);
  });
}

test('in landscape the night clock keeps its size from the screen height', async ({ page }) => {
  const clock = await openNight(page, { width: 960, height: 432 }, false);
  const size = await clock.evaluate((el) => parseFloat(getComputedStyle(el).fontSize));
  expect(size).toBeCloseTo(432 * 0.34, 0);
});

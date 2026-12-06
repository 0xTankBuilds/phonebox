// The instrument theme changes the metric colours, which widgets resolve once when they are built, so these checks
// look at what a built widget carries, not only at the stylesheet.
const { test, expect } = require('@playwright/test');

async function show(page, display = {}) {
  await page.goto('/panel/style.css');
  await page.evaluate((display) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      display: { idleReturnSec: 0, ...display },
      pages: [{ id: 'theme', title: 'Theme', widgets: [
        { id: 'cpu', type: 'stat', x: 0, y: 0, w: 4, h: 3, options: { metric: 'cpu' } },
        { id: 'gauge', type: 'gauge', x: 4, y: 0, w: 4, h: 3, options: { metric: 'gpu' } },
      ] }] }));
  }, display);
  await page.goto('/panel/');
  await expect(page.locator('.w-stat').first()).toBeVisible();
}

test('the instrument theme reaches <html> and the colours widgets resolve when they are built', async ({ page }) => {
  await show(page, { theme: 'instrument' });
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'instrument');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'instrument');
  await expect.poll(() => page.locator('.w-stat').first().evaluate((n) => n.style.getPropertyValue('--c'))).toBe('#e6dfcf');
  // no ambient glow behind the pages and no halo around a dial
  expect(await page.evaluate(() => getComputedStyle(document.body, '::before').display)).toBe('none');
  expect(await page.locator('.g-dial .fg').first().evaluate((n) => getComputedStyle(n).filter)).toBe('none');
});

test('the instrument theme keeps its signal orange over the stock accent, but not over a chosen one', async ({ page }) => {
  await show(page, { theme: 'instrument', accent: '#2dd4bf' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(255, 106, 43)');
  await show(page, { theme: 'instrument', accent: '#3366ff' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(51, 102, 255)');
});

test('the default theme keeps the original metric colours', async ({ page }) => {
  await show(page, { theme: 'default' });
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'default');
  await expect.poll(() => page.locator('.w-stat').first().evaluate((n) => n.style.getPropertyValue('--c'))).toBe('#2dd4bf');
});

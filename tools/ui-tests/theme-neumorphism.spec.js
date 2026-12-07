// The neumorphism theme draws cards in the page colour and tells them apart only by a highlight and a shadow, so these
// checks look at the computed shadows and at the Appearance choices that must still win over the theme.
const { test, expect } = require('@playwright/test');

const DARK = 'rgb(29, 31, 35)';
const LIGHT = 'rgb(57, 61, 68)';

async function show(page, display = {}, widgetAppearance) {
  await page.goto('/panel/style.css');
  await page.evaluate(({ display, widgetAppearance }) => {
    localStorage.clear();
    const cpu = { id: 'cpu', type: 'stat', x: 0, y: 0, w: 4, h: 3, options: { metric: 'cpu' } };
    if (widgetAppearance) cpu.appearance = widgetAppearance;
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      display: { idleReturnSec: 0, theme: 'neumorphism', ...display },
      pages: [{ id: 'theme', title: 'Theme', widgets: [
        cpu,
        { id: 'gauge', type: 'gauge', x: 4, y: 0, w: 4, h: 3, options: { metric: 'gpu' } },
        { id: 'pomo', type: 'pomodoro', x: 8, y: 0, w: 4, h: 6 },
      ] }] }));
  }, { display, widgetAppearance });
  await page.goto('/panel/');
  await expect(page.locator('.w-stat').first()).toBeVisible();
}

const shadowOf = (locator) => locator.evaluate((n) => getComputedStyle(n).boxShadow);

test('the neumorphism theme raises cards and buttons with one light from the top left', async ({ page }) => {
  await show(page);
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'neumorphism');
  // the card is the colour of the page: only the two shadows tell it apart
  const card = page.locator('.w-stat').first();
  expect(await card.evaluate((n) => getComputedStyle(n).backgroundColor)).toBe('rgb(43, 46, 51)');
  const raised = await shadowOf(card);
  expect(raised).toContain(`${DARK} 7px 7px 14px`);
  expect(raised).toContain(`${LIGHT} -7px -7px 14px`);
  // a widget's own button follows the same light, smaller
  expect(await shadowOf(page.locator('.w-pomodoro .pb').first())).toContain(`${DARK} 2px 2px 4px`);
  // no ambient glow behind the pages: it would light the cards from below
  expect(await page.evaluate(() => getComputedStyle(document.body, '::before').display)).toBe('none');
  // room for the shadows between the cards
  expect(await page.locator('.grid').first().evaluate((n) => getComputedStyle(n).rowGap)).toBe('16px');
});

test('Appearance choices still win over the neumorphism defaults', async ({ page }) => {
  await show(page, { appearance: { gap: 6 } }, { shadow: false });
  expect(await page.locator('.grid').first().evaluate((n) => getComputedStyle(n).rowGap)).toBe('6px');
  expect(await shadowOf(page.locator('.w-stat').first())).toBe('none');
  // the other cards keep their relief
  expect(await shadowOf(page.locator('.w-gauge').first())).toContain(DARK);
});

test('with Disable shadows on, a neumorphism card keeps a hairline instead of vanishing into the page', async ({ page }) => {
  await show(page, { noShadows: true });
  const card = page.locator('.w-stat').first();
  expect(await shadowOf(card)).toBe('none');
  const border = await card.evaluate((n) => { const s = getComputedStyle(n); return [s.borderTopWidth, s.borderTopColor]; });
  expect(border).toEqual(['1px', 'rgba(255, 255, 255, 0.1)']);
});

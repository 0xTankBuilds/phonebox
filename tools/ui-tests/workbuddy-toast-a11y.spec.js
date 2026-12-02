// #852 B follow-up: a tap toast must be operable without a pointer.
const { test, expect } = require('@playwright/test');

const load = async (page) => {
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [{ type: 'sessions' }] }],
    }));
  });
  await page.reload();
  await page.evaluate(() => import('/panel/main.js'));
};

test('a toast with a tap action is keyboard operable', async ({ page }) => {
  await load(page);
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.toast('tap me', 'ok', '', 20, () => { window.__tapped = (window.__tapped || 0) + 1; });
  });
  const t = page.locator('#toast');
  expect(await t.getAttribute('role')).toBe('button');
  expect(await t.getAttribute('tabindex')).toBe('0');
  await t.focus();
  await page.keyboard.press('Enter');
  expect(await page.evaluate(() => window.__tapped)).toBe(1);
  await page.keyboard.press(' ');
  expect(await page.evaluate(() => window.__tapped)).toBe(2);
});

test('a plain toast gives the a11y attributes back', async ({ page }) => {
  await load(page);
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.toast('tap', 'ok', '', 20, () => {});
    m.toast('plain', 'ok');
  });
  const t = page.locator('#toast');
  expect(await t.getAttribute('role')).toBeNull();
  expect(await t.getAttribute('tabindex')).toBeNull();
});

test('a tap toast is no longer reachable once it has gone', async ({ page }) => {
  await load(page);
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.toast('tap me', 'ok', '', 1, () => { window.__tapped = (window.__tapped || 0) + 1; });
  });
  const t = page.locator('#toast');
  await t.focus();
  await expect(t).toHaveClass('toast ok', { timeout: 3000 });
  expect(await t.getAttribute('role')).toBeNull();
  expect(await t.getAttribute('tabindex')).toBeNull();
  expect(await page.evaluate(() => document.activeElement?.id)).not.toBe('toast');
  await t.dispatchEvent('keydown', { key: 'Enter' });
  await t.dispatchEvent('click');
  expect(await page.evaluate(() => window.__tapped)).toBeUndefined();
});

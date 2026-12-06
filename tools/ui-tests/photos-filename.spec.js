const { test, expect } = require('@playwright/test');

// Photo frame › "Show the file name" (#1193): the widget asks for each photo's caption with its own key, and the demo
// answers like PhotoFrame.NameOf: the file name without folder or extension, only for a widget with the option on.
async function show(page, options, w = 6) {
  // the demo answers the agent's routes inside its own window.fetch, so the photo requests are noted as it is installed
  await page.addInitScript(() => {
    window.photoRequests = [];
    let current = window.fetch;
    Object.defineProperty(window, 'fetch', {
      configurable: true,
      get: () => current,
      set: (f) => { current = (input, init) => { const u = typeof input === 'string' ? input : input.url; if (u.includes('/photos/')) window.photoRequests.push(u); return f(input, init); }; },
    });
  });
  await page.goto('/panel/style.css');
  await page.evaluate(({ options, w }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'p', title: 'Photos', enabled: true, widgets: [
        { id: 'photo', type: 'photos', x: 0, y: 0, w, h: 4, options: { interval: 30, shuffle: false, ...options } },
      ] }],
    }));
  }, { options, w });
  await page.goto('/panel/');
  await expect(page.locator('.pf-img.on[src]')).toBeVisible();
  return page.evaluate(() => window.photoRequests);
}

test('with "Show the file name" on, the photo shows its file name in one line at the bottom', async ({ page }) => {
  const asked = await show(page, { filename: true });
  const cap = page.locator('.w.pf .pf-cap');
  await expect(cap).toBeVisible();
  await expect(cap).toHaveText('IMG_2041');
  expect(asked.some((u) => u.endsWith('/name?widget=p%2Fphoto'))).toBe(true);
  const style = await cap.evaluate((n) => { const s = getComputedStyle(n); return [s.whiteSpace, s.textOverflow, s.overflow, s.pointerEvents]; });
  expect(style).toEqual(['nowrap', 'ellipsis', 'hidden', 'none']);
  // inside the widget, along its bottom edge
  const [box, strip] = await Promise.all([page.locator('.w.pf').boundingBox(), cap.boundingBox()]);
  expect(Math.abs(box.y + box.height - (strip.y + strip.height))).toBeLessThan(2);
  expect(strip.x).toBeGreaterThanOrEqual(box.x - 1);
  expect(strip.x + strip.width).toBeLessThanOrEqual(box.x + box.width + 1);
});

test('a narrow tile keeps the file name on one line', async ({ page }) => {
  await show(page, { filename: true }, 2);
  const cap = page.locator('.w.pf .pf-cap');
  await expect(cap).toHaveText('IMG_2041');
  const lines = await cap.evaluate((n) => n.getClientRects().length);
  expect(lines).toBe(1);
  const lineHeight = await cap.evaluate((n) => { const s = getComputedStyle(n); return n.clientHeight - parseFloat(s.paddingTop) - parseFloat(s.paddingBottom); });
  expect(lineHeight).toBeLessThan(20);
});

test('with the option off, no file name is asked for or shown', async ({ page }) => {
  const asked = await show(page, {});
  await expect(page.locator('.w.pf .pf-cap')).toBeHidden();
  expect(await page.locator('.w.pf').innerText()).not.toContain('IMG_2041');
  expect(asked.length).toBeGreaterThan(0); // the photo itself was asked for
  expect(asked.filter((u) => u.includes('/name'))).toEqual([]);
});

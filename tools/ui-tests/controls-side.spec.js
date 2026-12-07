// Settings › Display › controls on a side (#1116): the page dots and the Allow / Deny buttons down the left or right edge.
const { test, expect } = require('@playwright/test');

const pagesOf = (n) => Array.from({ length: n }, (_, i) => ({ id: 'p' + i, title: 'Page ' + (i + 1), icon: '',
  widgets: [{ id: 'n' + i, type: 'note', x: 0, y: 0, w: 12, h: 6, options: { text: 'Page ' + (i + 1) } }] }));

async function show(page, display, { n = 5, width = 800, height = 400 } = {}) {
  await page.setViewportSize({ width, height });
  await page.goto('/panel/style.css');
  await page.evaluate(({ pages, display }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], pages,
      display: { idleReturnSec: 0, minDwellSec: 0, switchCountdownSec: 0, ...display } }));
  }, { pages: pagesOf(n), display });
  await page.goto('/panel/');
  await expect(page.locator('#dots .dot')).toHaveCount(n);
  await expect(page.locator('body')).not.toHaveClass(/night/);
  await expect(page.locator('#dots')).toHaveClass(/dots-vertical/); // laid out from the stored settings, not the defaults
}
const activeDot = (page) => page.locator('#dots i').evaluateAll((d) => d.findIndex((x) => x.classList.contains('on')));
const center = async (l) => { const b = await l.boundingBox(); return [b.x + b.width / 2, b.y + b.height / 2]; };

for (const side of ['left', 'right']) {
  test(`${side}: the dots go down the edge, clear of the widgets, and beat the top option`, async ({ page }) => {
    await show(page, { controlsSide: side, controlsTop: true });
    await expect(page.locator('body')).toHaveClass(new RegExp(`controls-${side}`));
    await expect(page.locator('body')).not.toHaveClass(/controls-top/);
    const bar = await page.locator('#dots').boundingBox();
    const w = await page.locator('.page .w').first().boundingBox();
    expect(bar.height).toBeGreaterThan(bar.width);
    if (side === 'left') expect(w.x).toBeGreaterThanOrEqual(bar.x + bar.width - 1);
    else expect(w.x + w.width).toBeLessThanOrEqual(bar.x + 1);
    await page.locator('#dots .dot').nth(3).click();
    await expect.poll(() => activeDot(page)).toBe(3);
    await page.locator('#dots .page-all').click();
    await expect(page.locator('#overview')).toBeVisible();
  });

  for (const [width, height] of [[800, 400], [360, 640]]) {
    test(`${side}: Allow and Deny are stacked beside the request at ${width}x${height}`, async ({ page }) => {
      await show(page, { controlsSide: side }, { width, height });
      await page.evaluate(() => window.PhoneBoxDemo.ask({ tool: 'Run a command', detail: 'git status', description: '', project: 'demo' }));
      const prompt = page.locator('#approval');
      await expect(prompt).toBeVisible();
      const allow = await prompt.getByRole('button', { name: 'Allow' }).boundingBox();
      const deny = await prompt.getByRole('button', { name: 'Deny' }).boundingBox();
      const detail = await page.locator('#apDetail').boundingBox();
      expect(Math.abs(allow.x - deny.x)).toBeLessThan(1);
      expect(allow.y).toBeGreaterThan(deny.y + deny.height);
      expect(allow.y + allow.height).toBeLessThanOrEqual(height);
      if (side === 'left') expect(detail.x).toBeGreaterThanOrEqual(allow.x + allow.width);
      else expect(detail.x + detail.width).toBeLessThanOrEqual(allow.x);
      await prompt.getByRole('button', { name: 'Deny' }).click();
      await expect(prompt).toBeHidden();
    });
  }
}

test('on a very short screen the prompt keeps its buttons in a row along the bottom, inside the screen', async ({ page }) => {
  await show(page, { controlsSide: 'right' }, { width: 640, height: 260 });
  // a fixed low-risk prompt: a random sample may be high-risk, whose Allow wants a second tap
  await page.evaluate(() => window.PhoneBoxDemo.ask({ tool: 'Run a command', detail: 'git status', description: '', project: 'demo' }));
  const prompt = page.locator('#approval');
  await expect(prompt).toBeVisible();
  const allow = await prompt.getByRole('button', { name: 'Allow' }).boundingBox();
  const deny = await prompt.getByRole('button', { name: 'Deny' }).boundingBox();
  expect(Math.abs(allow.y - deny.y)).toBeLessThan(2); // side by side, not stacked
  expect(allow.x).toBeGreaterThanOrEqual(deny.x + deny.width - 1);
  expect(allow.y + allow.height).toBeLessThanOrEqual(260);
  await prompt.getByRole('button', { name: 'Allow' }).click();
  await expect(prompt).toBeHidden();
});

test('sliding down the dots picks a page', async ({ page }) => {
  await show(page, { controlsSide: 'left' });
  const [x, y0] = await center(page.locator('#dots .dot').nth(0));
  const [, y3] = await center(page.locator('#dots .dot').nth(3));
  await page.mouse.move(x, y0);
  await page.mouse.down();
  await page.mouse.move(x, y3, { steps: 8 });
  await expect(page.locator('#ptitle')).toHaveText('Page 4');
  await page.mouse.up();
  await expect.poll(() => activeDot(page)).toBe(3);
});

test('a finger sliding down the dots picks a page, and a cancelled touch picks none', async ({ page }) => {
  await show(page, { controlsSide: 'left' });
  const [x, y0] = await center(page.locator('#dots .dot').nth(0));
  const [, y3] = await center(page.locator('#dots .dot').nth(3));
  const cdp = await page.context().newCDPSession(page);
  const finger = (type, y) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: y === undefined ? [] : [{ x, y, id: 1 }] });
  const slide = async () => {
    await finger('touchStart', y0);
    for (let i = 1; i <= 8; i++) await finger('touchMove', y0 + (y3 - y0) * i / 8);
    await expect(page.locator('#dots .dot').nth(3)).toHaveClass(/\baim\b/);
  };
  await slide();
  await finger('touchCancel');
  await expect(page.locator('#dots .dot.aim')).toHaveCount(0);
  expect(await activeDot(page)).toBe(0);
  await slide();
  await finger('touchEnd');
  await expect.poll(() => activeDot(page)).toBe(3);
});

for (const height of [340, 240, 200]) {
  test(`24 pages and both buttons stay on a ${height} px high screen`, async ({ page }) => {
    await show(page, { controlsSide: 'right' }, { n: 24, width: 640, height });
    for (const l of [page.locator('#dots .dot').first(), page.locator('#dots .page-all'), page.locator('#dots .page-pause')]) {
      const b = await l.boundingBox();
      expect(b.y).toBeGreaterThanOrEqual(0);
      expect(b.y + b.height).toBeLessThanOrEqual(height);
    }
    await page.locator('#dots .dot').nth(20).click();
    await expect.poll(() => activeDot(page)).toBe(20);
  });
}

test('a page bar opened by a touch opens on the same side', async ({ page }) => {
  await show(page, { controlsSide: 'right', pageBar: 'auto' });
  await page.locator('#dots .dot').first().click();
  await expect(page.locator('#dots')).toHaveClass(/pb-vertical/);
  await expect(page.locator('#dots')).not.toHaveClass(/dots-vertical/);
  const bar = await page.locator('#dots').boundingBox();
  expect(bar.x + bar.width).toBeGreaterThan(780);
});

test('settings grey out "at the top" while a side is chosen, since the side wins', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    display: { language: 'en', theme: 'default', controlsTop: true, controlsSide: 'left' }, pages: [] })));
  await page.goto('/settings/#general');
  const top = page.locator('[data-bind="display.controlsTop"]');
  const side = page.locator('[data-bind="display.controlsSide"]');
  await expect(side).toHaveValue('left');
  await expect(top).toBeChecked(); // kept as saved: it applies again once the side is set back to none
  await expect(top).toBeDisabled();
  await side.selectOption('none');
  await expect(top).toBeEnabled();
  await side.selectOption('right');
  await expect(top).toBeDisabled();
});

const { test, expect } = require('@playwright/test');

// #881: a quick sideways swipe that starts on the position bar or the volume slider turns the page; it does not seek or
// change the volume. Holding the finger still for a moment first makes it a drag, as before.
test.use({ hasTouch: true });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      pages: [
        { id: 'media-test', title: 'Media', widgets: [{ id: 'media', type: 'media', x: 0, y: 0, w: 12, h: 6 }] },
        { id: 'other', title: 'Other', widgets: [{ id: 'clock', type: 'clock', x: 0, y: 0, w: 12, h: 6 }] },
      ],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  await page.goto('/panel/');
  await expect(page.locator('[data-id="media-test"] .w-media')).toBeVisible();
  await page.evaluate(() => {
    window.onAppPause(true);
    window.__calls = [];
    const original = window.fetch;
    window.fetch = (url, opts = {}) => {
      const u = String(url);
      if (u.includes('/media/seek') || u.includes('/volume?level=')) {
        window.__calls.push(u);
        return Promise.resolve(new Response('{"ok":true}', { headers: { 'Content-Type': 'application/json' } }));
      }
      return original(url, opts);
    };
  });
  await page.evaluate(async () => {
    const main = await import('/panel/main.js');
    main.applyState({ ts: 9e12, evSeq: 0, media: { app: 'Spotify', title: 'T', artist: 'A', album: '', playing: true, posMs: 30000, durMs: 200000, canSeek: true, ageMs: 0 },
      audio: { volume: 40, muted: false, canControl: true } });
  });
});

const calls = (page, part) => page.evaluate((p) => window.__calls.filter((u) => u.includes(p)), part);
const center = async (locator, fx = 0.5) => { const b = await locator.boundingBox(); return { x: b.x + b.width * fx, y: b.y + b.height / 2 }; };

async function touch(page, from, to, { holdMs = 0, steps = 8, during = null } = {}) {
  const cdp = await page.context().newCDPSession(page);
  const pt = (p) => [{ x: Math.round(p.x), y: Math.round(p.y), id: 1 }];
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: pt(from) });
  if (during) await during();
  if (holdMs) await page.waitForTimeout(holdMs);
  for (let i = 1; i <= steps; i++) {
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: pt({ x: from.x + (to.x - from.x) * i / steps, y: from.y + (to.y - from.y) * i / steps }) });
    await page.waitForTimeout(16);
  }
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
  await cdp.detach();
}

const bar = (page) => page.locator('[data-id="media-test"] .w-media .bar');
const scrolled = (page) => page.evaluate(() => document.getElementById('pager').scrollLeft);
const curPage = (page) => page.evaluate(async () => (await import('/panel/main.js')).curPage);
const guard = (page) => page.locator('[data-id="media-test"] .w-media .vol-guard');

test('a quick swipe that starts on the position bar does not seek', async ({ page }) => {
  // the hold timer runs on a fake clock that never reaches 300 ms here, so a slow machine can't arm the swipe
  await page.clock.install();
  await touch(page, await center(bar(page), 0.8), await center(bar(page), 0.1));
  await page.waitForTimeout(400);
  expect(await calls(page, '/media/seek')).toEqual([]);
  await expect(bar(page)).not.toHaveClass(/scrubbing/);
  await expect.poll(() => scrolled(page)).toBeGreaterThan(0); // the page turned
});

test('holding the position bar still, then moving, seeks on release', async ({ page }) => {
  await touch(page, await center(bar(page), 0.5), await center(bar(page), 0.25), { holdMs: 400 });
  await expect.poll(() => calls(page, '/media/seek')).toHaveLength(1);
  const ms = Number(new URL((await calls(page, '/media/seek'))[0], 'http://x').searchParams.get('ms'));
  expect(ms).toBeGreaterThan(40000);
  expect(ms).toBeLessThan(60000); // about a quarter of 3:20
});

test('a quick swipe on the volume changes it; swiping outside turns the page', async ({ page }) => {
  const from = await center(guard(page), 0.9);
  await touch(page, from, { x: from.x - 520, y: from.y });
  await expect.poll(() => calls(page, '/volume?level=')).toHaveLength(1);
  const level = Number(new URL((await calls(page, '/volume?level='))[0], 'http://x').searchParams.get('level'));
  expect(level).toBeLessThan(20);
  expect(await scrolled(page)).toBe(0);

  // swiping outside the volume guard still turns the page
  await touch(page, { x: from.x, y: from.y - 60 }, { x: from.x - 520, y: from.y - 60 });
  await expect.poll(() => scrolled(page)).toBeGreaterThan(0);
});

test('holding the volume still, then moving, changes it', async ({ page }) => {
  await touch(page, await center(guard(page), 0.5), await center(guard(page), 0.9), { holdMs: 400 });
  // the level is sent 120 ms after the slider stops: the last one sent is where the finger ended
  await expect.poll(async () => Number(new URL((await calls(page, '/volume?level=')).pop() || '?level=0', 'http://x').searchParams.get('level'))).toBeGreaterThan(75);
});

test('a tap on the position bar still seeks there', async ({ page }) => {
  await page.touchscreen.tap(...Object.values(await center(bar(page), 0.75)));
  await expect.poll(() => calls(page, '/media/seek')).toHaveLength(1);
});

test('a tap on the volume sets it there', async ({ page }) => {
  await page.touchscreen.tap(...Object.values(await center(guard(page), 0.75)));
  await expect.poll(async () => Number(new URL((await calls(page, '/volume?level=')).pop() || '?level=0', 'http://x').searchParams.get('level')))
    .toBeGreaterThan(60);
  const level = Number(new URL((await calls(page, '/volume?level=')).pop(), 'http://x').searchParams.get('level'));
  expect(level).toBeLessThan(90);
});

test('a layout rebuild during a volume press that has not armed yet sends nothing', async ({ page }) => {
  const at = await center(guard(page), 0.3);
  await touch(page, at, at, { steps: 1, holdMs: 500, during: () => page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.cfg.display = { ...m.cfg.display, showSeconds: !m.cfg.display?.showSeconds }; // like a config push: a new layout
    m.buildLayout();
  }) });
  await page.waitForTimeout(300);
  expect(await calls(page, '/volume?level=')).toEqual([]);
  expect(await page.evaluate(async () => (await import('/panel/main.js')).volDragging)).toBeNull();
});

test('an armed volume drag on the first page does not wrap to the last page', async ({ page }) => {
  // held, then a fast drag right: on the first page a quick swipe right would wrap to the last one
  await touch(page, await center(guard(page), 0.2), await center(guard(page), 0.95), { holdMs: 350, steps: 4 });
  await expect.poll(() => calls(page, '/volume?level=')).not.toEqual([]);
  await page.waitForTimeout(500);
  expect(await curPage(page)).toBe(0);
});

test('a quick swipe right from the position bar on the first page still wraps to the last page', async ({ page }) => {
  await touch(page, await center(bar(page), 0.1), await center(bar(page), 0.8), { steps: 4 });
  await expect.poll(() => curPage(page)).toBe(1);
  expect(await calls(page, '/media/seek')).toEqual([]);
});

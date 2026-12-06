// #523: the agent reads Now Playing every second only while a widget that shows it is on screen. The state frame
// carries the last reading; the Now playing and Synced lyrics widgets ask for fresh ones (GET /api/media) while
// their page is the one showing, and nothing asks from other pages or while the panel is hidden.
const { test, expect } = require('@playwright/test');

const PAGES = [
  { id: 'clock', title: 'Clock', icon: '', enabled: true, widgets: [{ id: 'c', type: 'clock', x: 0, y: 0, w: 12, h: 6 }] },
  { id: 'music', title: 'Music', icon: '', enabled: true, widgets: [{ id: 'm', type: 'media', x: 0, y: 0, w: 12, h: 6 }] },
  { id: 'stack', title: 'Stack', icon: '', enabled: true, widgets: [{ id: 's', type: 'stack', x: 0, y: 0, w: 12, h: 6,
    options: { widgets: [{ type: 'clock', enabled: true }, { type: 'lyrics', enabled: true }], interval: 0 } }] },
];

async function open(page) {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/');
  await page.evaluate((pages) => {
    const cfg = JSON.parse(localStorage.getItem('pb-demo-config') || 'null') || {};
    // no rule may move the panel to another page during the test
    localStorage.setItem('pb-demo-config', JSON.stringify({ ...cfg, pages, rules: [], shortcuts: cfg.shortcuts || [] }));
  }, PAGES);
  await page.reload();
  await expect(page.locator('.w-clock').first()).toBeVisible();
  await page.clock.pauseAt(new Date('2026-01-01T12:01:00Z')); // time moves only with runFor, so the 5 s poll cannot mask immediate refreshes
  await page.clock.runFor(2000);
  // counts the panel's GET /api/media (the demo answers the agent's API inside window.fetch)
  await page.evaluate(() => {
    const inner = window.fetch;
    window.mediaGets = 0;
    window.failMediaGets = 0;
    window.mediaHandlers = [];
    window.fetch = (input, init = {}) => {
      const url = new URL(typeof input === 'string' ? input : input.url, location.href);
      if (url.pathname.endsWith('/api/media') && (init.method || 'GET').toUpperCase() === 'GET') {
        window.mediaGets++;
        if (window.mediaHandlers.length > 0) return window.mediaHandlers.shift()();
        if (window.failMediaGets > 0) {
          window.failMediaGets--;
          return Promise.reject(new TypeError('transient agent failure'));
        }
      }
      return inner(input, init);
    };
  });
}

const gets = (page) => page.evaluate(() => window.mediaGets);
const reset = (page) => page.evaluate(() => { window.mediaGets = 0; });
const go = (page, i) => page.evaluate(async (i) => (await import('/panel/main.js')).goPage(i, true), i);

test('only the page on screen with a media widget asks the agent for fresh readings', async ({ page }) => {
  await open(page);
  await go(page, 0);
  await reset(page);
  await page.clock.runFor(16_000);
  expect(await gets(page), 'a page without a media widget never asks').toBe(0);

  await go(page, 1);
  await expect.poll(() => gets(page), { message: 'the Now playing page asks at once' }).toBeGreaterThanOrEqual(1);
  await page.clock.runFor(16_000);
  // every 5 s: well within the agent's 15 s window, so the reader stays at one reading a second
  expect(await gets(page)).toBeGreaterThanOrEqual(3);

  // counted from before the switch: it asks at once, then on the 5 s ticks (one may fall within 4 s of that and wait)
  await reset(page);
  await go(page, 2);
  await page.clock.runFor(11_000);
  expect(await gets(page), 'a Smart Stack with a lyrics child asks too').toBeGreaterThanOrEqual(2);

  await go(page, 0);
  await reset(page);
  await page.clock.runFor(16_000);
  expect(await gets(page), 'back on the clock page nothing asks').toBe(0);
});

test('a hidden panel does not ask, and asks again when it is shown', async ({ page }) => {
  await open(page);
  await go(page, 1);
  await page.evaluate(() => {
    window.panelHidden = true;
    Object.defineProperty(document, 'hidden', { configurable: true, get: () => window.panelHidden });
  });
  await reset(page);
  await page.clock.runFor(16_000);
  expect(await gets(page)).toBe(0);

  await page.evaluate(() => { window.panelHidden = false; document.dispatchEvent(new Event('visibilitychange')); });
  await expect.poll(() => gets(page), { message: 'shown again: it asks at once' }).toBeGreaterThanOrEqual(1);
});

test('the panel asks at once when the Android app resumes it', async ({ page }) => {
  await open(page);
  await go(page, 1);
  await page.evaluate(() => window.onAppPause(true));
  await reset(page);
  await page.clock.runFor(16_000);
  expect(await gets(page), 'a paused panel does not ask').toBe(0);
  // no visibilitychange: the app resumes the WebView itself
  await page.evaluate(() => window.onAppPause(false));
  expect(await gets(page), 'resumed: it asks at once, not at the next tick').toBeGreaterThanOrEqual(1);
});

test('the fresh reading reaches the Now playing widget', async ({ page }) => {
  await open(page);
  await go(page, 1);
  const media = page.locator('.w-media');
  await expect(media).toBeVisible();
  const before = await page.evaluate(async () => (await (await fetch('/agent/api/media')).json()).media.title);
  await expect(media).toContainText(before);
  await page.evaluate(() => fetch('/agent/api/media/next', { method: 'POST' }));
  const after = await page.evaluate(async () => (await (await fetch('/agent/api/media')).json()).media.title);
  expect(after).not.toBe(before);
  await page.clock.runFor(6000);
  await expect(media).toContainText(after);
});

test('coming online on a home page with a media widget asks at once', async ({ page }) => {
  await page.addInitScript(() => {
    let inner = window.fetch.bind(window);
    window.mediaGets = 0;
    const wrapped = (input, init = {}) => {
      const url = new URL(typeof input === 'string' ? input : input.url, location.href);
      if (url.pathname.endsWith('/api/media') && (init.method || 'GET').toUpperCase() === 'GET') window.mediaGets++;
      return inner(input, init);
    };
    Object.defineProperty(window, 'fetch', { configurable: true, get: () => wrapped, set: (f) => { inner = f.bind(window); } });
  });
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.clock.pauseAt(new Date('2026-01-01T12:01:00Z'));
  await page.goto('/panel/');
  await expect(page.locator('.w-media').first()).toBeVisible();
  await expect.poll(() => gets(page), { message: 'opening on a media home page asks as soon as it comes online' }).toBe(1);
});

test('waking from night mode on a page with a media widget asks at once', async ({ page }) => {
  await open(page);
  await go(page, 1);
  await page.evaluate(async () => (await import('/panel/main.js')).setNight(true));
  await expect(page.locator('body')).toHaveClass(/\bnight\b/);
  await reset(page);
  await page.evaluate(async () => (await import('/panel/main.js')).setNight(false));
  await expect(page.locator('body')).not.toHaveClass(/\bnight\b/);
  await expect.poll(() => gets(page), { message: 'waking from night mode asks at once' }).toBe(1);
});

test('reconnecting out of unreachable night mode asks only once', async ({ page }) => {
  await open(page);
  await go(page, 1);
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.cfg.night.enabled = false;
    m.cfg.display.nightWhenUnreachable = true;
    m.cfg.display.unreachableNightDelayMin = 1;
    m.setOnline(false);
    m.setNight(true);
  });
  await reset(page);
  await page.evaluate(async () => (await import('/panel/main.js')).setOnline(true));
  await expect.poll(() => gets(page), { message: 'reconnecting out of unreachable night mode asks once' }).toBe(1);
  await page.clock.runFor(500);
  expect(await gets(page), 'reconnecting out of unreachable night mode must not double-fetch /api/media').toBe(1);
});

for (const phase of [100, 2000, 4500]) {
  test(`failed forced refresh retries promptly across polling phase ${phase}ms`, async ({ page }) => {
    await open(page);
    await page.clock.runFor(phase);
    await go(page, 1);
    await page.evaluate(async () => {
      const key = 'pb-demo-config';
      const saved = JSON.parse(localStorage.getItem(key) || 'null') || {};
      saved.night = { ...(saved.night || {}), enabled: false };
      saved.display = { ...(saved.display || {}), nightWhenUnreachable: true, unreachableNightDelayMin: 1 };
      localStorage.setItem(key, JSON.stringify(saved));
      const m = await import('/panel/main.js');
      m.cfg.night.enabled = false;
      m.cfg.display.nightWhenUnreachable = true;
      m.cfg.display.unreachableNightDelayMin = 1;
      m.setOnline(false);
      m.setNight(true);
      window.mediaGets = 0;
      window.failMediaGets = 1;
    });
    await page.evaluate(async () => (await import('/panel/main.js')).setOnline(true));
    await expect.poll(() => gets(page), { message: 'single initial GET is sent on reconnect' }).toBe(1);
    expect(await gets(page), 'failed initial forced refresh must not double-fetch immediately').toBe(1);
    await page.clock.runFor(600);
    await expect.poll(() => gets(page), { message: 'failed forced refresh retries within 600 ms regardless of poll phase' }).toBe(2);
  });
}

test('failed forced refresh performs at most one bounded retry', async ({ page }) => {
  await open(page);
  await go(page, 1);
  await page.evaluate(async () => {
    const key = 'pb-demo-config';
    const saved = JSON.parse(localStorage.getItem(key) || 'null') || {};
    saved.night = { ...(saved.night || {}), enabled: false };
    saved.display = { ...(saved.display || {}), nightWhenUnreachable: true, unreachableNightDelayMin: 1 };
    localStorage.setItem(key, JSON.stringify(saved));
    const m = await import('/panel/main.js');
    m.cfg.night.enabled = false;
    m.cfg.display.nightWhenUnreachable = true;
    m.cfg.display.unreachableNightDelayMin = 1;
    m.setOnline(false);
    m.setNight(true);
    window.mediaGets = 0;
    window.failMediaGets = 10;
  });
  await page.evaluate(async () => (await import('/panel/main.js')).setOnline(true));
  await expect.poll(() => gets(page)).toBe(1);
  await page.clock.runFor(2000);
  expect(await gets(page), 'retry must be bounded to one extra attempt instead of looping').toBe(2);
});

test('a media response started before night mode does not overwrite wake state and triggers a fresh read', async ({ page }) => {
  await open(page);
  await reset(page);

  await page.evaluate(() => {
    const jsonResp = (payload) => new Response(JSON.stringify({ media: payload }), {
      status: 200,
      headers: { 'Content-Type': 'application/json' },
    });
    window.mediaHandlers = [
      () => new Promise((resolve) => {
        window.resolveStaleMedia = () => resolve(jsonResp({
          app: 'Music', title: 'Before Night', artist: 'A', album: 'Al', playing: true, posMs: 5000, durMs: 120000, artId: 0, canSeek: true,
        }));
      }),
      () => Promise.resolve(jsonResp({
        app: 'Music', title: 'After Wake', artist: 'A', album: 'Al', playing: false, posMs: 15000, durMs: 120000, artId: 0, canSeek: true,
      })),
    ];
  });

  // Switching onto the media page starts the pre-night GET /api/media and leaves it in flight.
  await go(page, 1);
  const media = page.locator('.w-media').first();
  await expect(media).toBeVisible();
  await expect.poll(() => gets(page)).toBe(1);

  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.setNight(true);
    m.setNight(false);
  });
  expect(await gets(page), 'wake refresh waits for stale in-flight read rather than duplicating requests').toBe(1);

  await page.evaluate(() => window.resolveStaleMedia());
  await expect.poll(() => gets(page), { message: 'wake refresh fires a fresh GET after stale read finishes' }).toBe(2);
  await expect(media).toContainText('After Wake');
  await expect(media).not.toContainText('Before Night');
  await expect(media).not.toHaveClass(/playing/);
});

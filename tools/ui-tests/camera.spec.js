const { test, expect } = require('@playwright/test');

// Camera widget: the demo answers /api/camera like CameraFeeds (a picture only for a camera widget on an enabled page
// with a camera chosen). The widget must ask only while it is really on screen, or the agent keeps pulling the camera.
const CAM = { id: 'cam0000door', name: 'Front door', url: 'rtsp://u:p@10.0.0.2/live', transport: 'tcp' };

async function show(page, { widget = { camera: CAM.id }, cameras = [CAM], pages } = {}) {
  await page.addInitScript(() => {
    window.__camRequests = 0;
    window.__camUrls = [];
    const wrap = () => {
      const f = window.fetch;
      if (!f || f.__cam) return;
      const g = (input, init) => {
        const url = typeof input === 'string' ? input : input.url;
        if (url.includes('/api/camera')) { window.__camRequests++; window.__camUrls.push(url); }
        return f(input, init);
      };
      g.__cam = true;
      window.fetch = g;
    };
    setInterval(wrap, 10);
  });
  await page.goto('/panel/style.css');
  await page.evaluate(({ widget, cameras, pages }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], cameras: { ffmpeg: '', sources: cameras },
      pages: pages || [{ id: 'cams', title: 'Cams', enabled: true, widgets: [{ id: 'cam', type: 'camera', x: 0, y: 0, w: 6, h: 4, options: widget }] }] }));
  }, { widget, cameras, pages });
  await page.goto('/panel/');
}

test('the camera widget shows the latest picture and keeps it coming', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await show(page);
  const img = page.locator('.cam-img.on');
  await expect(img).toBeVisible();
  await expect(page.locator('.cam-note')).toBeHidden();
  const first = await img.getAttribute('src');
  await expect.poll(() => img.getAttribute('src')).not.toBe(first);
  // two layers, and one of them is always showing a picture: no blank moment between frames
  await expect(page.locator('.cam-img')).toHaveCount(2);
  const blank = await page.evaluate(() => new Promise((done) => {
    let gaps = 0;
    const until = Date.now() + 2000;
    const look = () => {
      if (document.querySelectorAll('.cam-img.on[src]').length !== 1) gaps++;
      if (Date.now() < until) requestAnimationFrame(look); else done(gaps);
    };
    requestAnimationFrame(look);
  }));
  expect(blank).toBe(0);
  // the first request (nothing on screen) asks for the latest picture whatever was sent before, in a form the agent's
  // query binding accepts; once a picture shows, the requests drop it so an unchanged picture can be skipped
  const urls = await page.evaluate(() => window.__camUrls);
  expect(urls[0]).toContain('fresh=true');
  expect(urls[urls.length - 1]).not.toContain('fresh');
  // pictures are blobs, and the previous one is released (only one object URL is alive)
  expect(first).toMatch(/^blob:/);
  expect(errors).toEqual([]);
});

test('without a chosen camera the widget says so and shows no picture', async ({ page }) => {
  await show(page, { widget: {} });
  await expect(page.locator('.cam-note')).toHaveText('Choose a camera in this widget’s settings');
  await expect(page.locator('.cam-img.on')).toHaveCount(0);
});

test('a corrupt camera response clears the old image and makes the next request fresh', async ({ page }) => {
  await show(page);
  const live = page.locator('.cam-img.on');
  await expect(live).toBeVisible();
  await page.evaluate(() => {
    const original = window.fetch;
    const fixture = window.cameraDecodeFixture = { corrupt: true, urls: [] };
    window.fetch = (input, init) => {
      const url = typeof input === 'string' ? input : input.url;
      if (!url.includes('/api/camera') || !fixture.corrupt) return original(input, init);
      fixture.urls.push(url);
      return Promise.resolve(new Response(new Uint8Array([1, 2, 3]), { headers: { 'Content-Type': 'image/jpeg' } }));
    };
  });
  await page.waitForFunction(() => window.cameraDecodeFixture.urls.length >= 2);
  const result = await page.evaluate(() => ({
    live: document.querySelectorAll('.cam-img.on').length,
    fresh: window.cameraDecodeFixture.urls[1].includes('fresh=true'),
  }));
  expect(result, `EXPECTED: no visible image and fresh retry | ACTUAL: ${JSON.stringify(result)}`)
    .toEqual({ live: 0, fresh: true });
  await expect(page.locator('.cam-note')).toBeVisible();
  await page.evaluate(() => { window.cameraDecodeFixture.corrupt = false; });
  await expect(live).toBeVisible();
  await expect(page.locator('.cam-note')).toBeHidden();
});

test('a removed camera is treated like no camera', async ({ page }) => {
  await show(page, { cameras: [] });
  await expect(page.locator('.cam-note')).toHaveText('Choose a camera in this widget’s settings');
});

test('the widget stops asking under the night screen', async ({ page }) => {
  await show(page);
  await expect(page.locator('.cam-img.on')).toBeVisible();
  await page.evaluate(() => document.body.classList.add('night'));
  await page.waitForTimeout(1200); // let a request in flight finish
  const n = await page.evaluate(() => window.__camRequests);
  await page.waitForTimeout(2500);
  expect(await page.evaluate(() => window.__camRequests)).toBe(n);
  // and comes back when the night screen goes
  await page.evaluate(() => document.body.classList.remove('night'));
  await expect.poll(() => page.evaluate(() => window.__camRequests), { timeout: 5000 }).toBeGreaterThan(n);
});

test('a camera in a Smart Stack card that is not showing is not asked for', async ({ page }) => {
  await show(page, {
    pages: [{ id: 'st', title: 'Stack', enabled: true, widgets: [{ id: 'stk', type: 'stack', x: 0, y: 0, w: 6, h: 4, options: { interval: 0, widgets: [
      { id: 'clock1', type: 'clock', enabled: true, options: {} },
      { id: 'cam1', type: 'camera', enabled: true, options: { camera: CAM.id } },
    ] } }] }],
  });
  await expect(page.locator('.w-clock, .clock').first()).toBeVisible();
  await page.waitForTimeout(2500);
  expect(await page.evaluate(() => window.__camRequests)).toBe(0);
});

test('a camera on another page is not asked for', async ({ page }) => {
  await show(page, {
    pages: [
      { id: 'home', title: 'Home', enabled: true, widgets: [{ id: 'c', type: 'clock', x: 0, y: 0, w: 6, h: 4, options: {} }] },
      { id: 'cams', title: 'Cams', enabled: true, widgets: [{ id: 'cam', type: 'camera', x: 0, y: 0, w: 6, h: 4, options: { camera: CAM.id } }] },
    ],
  });
  await page.waitForTimeout(2500);
  expect(await page.evaluate(() => window.__camRequests)).toBe(0);
});

test('settings: a camera added in General can be chosen in the widget, and its address is not shown there', async ({ page }) => {
  await show(page, { widget: {}, cameras: [] });
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#general');
  await page.locator('#cameraAdd').click();
  const row = page.locator('#cameraList .cam-row').first();
  await row.locator('input').nth(0).fill('Front door');
  await row.locator('input').nth(1).fill('rtsp://admin:hunter2@10.0.0.2:554/live');
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  const saved = await page.evaluate(async () => (await (await fetch('/api/settings')).json()).cameras.sources);
  expect(saved).toHaveLength(1);
  expect(saved[0].id).toMatch(/^[a-z0-9]{12}$/);
  // the widget's camera option lists it by name
  await page.goto('/settings/#pages');
  await page.locator('#canvas [title="Camera"]').click();
  const select = page.locator('#inspector select').first();
  await expect(select.locator('option', { hasText: 'Front door' })).toHaveCount(1);
  await expect(page.locator('#inspector')).not.toContainText('hunter2');
});

// This computer's screen as a camera (#1131): its own switch, a pulsing sign while its picture is up, and over Wi-Fi
// only when allowed.
const SCREEN = { id: 'screen00001', kind: 'desktop', name: '', url: '', transport: 'tcp', fps: 5 };

async function showScreen(page, { desktop = true, overWifi = false, transport } = {}) {
  if (transport) await page.addInitScript((tr) => { window.__demoTransport = tr; }, transport);
  await show(page, { widget: { camera: SCREEN.id }, cameras: [SCREEN, CAM] });
  if (desktop || overWifi) {
    await page.evaluate(({ desktop, overWifi }) => {
      const c = JSON.parse(localStorage.getItem('pb-demo-config'));
      c.cameras.desktop = desktop; c.cameras.desktopOverWifi = overWifi;
      localStorage.setItem('pb-demo-config', JSON.stringify(c));
    }, { desktop, overWifi });
    await page.reload();
  }
}

test('the screen shows with a pulsing sign that goes with its picture', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await showScreen(page);
  await expect(page.locator('.cam-img.on')).toHaveCount(1);
  const sign = page.locator('.cam-live');
  await expect(sign).toBeVisible();
  await expect(sign).toHaveClass(/on/);
  await expect(sign).toHaveText('Screen');
  // the picture goes (another page): so does the sign
  await page.evaluate(() => { const c = JSON.parse(localStorage.getItem('pb-demo-config')); c.cameras.desktop = false; localStorage.setItem('pb-demo-config', JSON.stringify(c)); });
  await expect(page.locator('.cam-note')).toHaveText('Turn on “Show this computer’s screen” in Settings › General › Cameras', { timeout: 10000 });
  await expect(sign).toBeHidden();
  await expect(page.locator('.cam-img.on')).toHaveCount(0);
  expect(errors).toEqual([]);
});

test('an RTSP camera has no screen sign', async ({ page }) => {
  await show(page);
  await expect(page.locator('.cam-img.on')).toHaveCount(1);
  await expect(page.locator('.cam-live')).toBeHidden();
});

test('a camera that becomes the screen under the same id is never shown without its sign', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await show(page);
  await expect(page.locator('.cam-img.on')).toHaveCount(1);
  expect(await page.evaluate(() => window.__camUrls.some((u) => u.includes('screen=1')))).toBe(false);
  // the agent's settings change behind the panel's back: the same id is now the screen
  await page.evaluate(() => {
    const c = JSON.parse(localStorage.getItem('pb-demo-config'));
    c.cameras.desktop = true;
    c.cameras.sources[0] = { ...c.cameras.sources[0], kind: 'desktop', url: '' };
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  });
  // the panel that still calls it an RTSP camera is refused the screen, reads the settings again, and then shows the
  // screen with its sign; no picture is ever up without it
  await expect(page.locator('.cam-live')).toBeVisible({ timeout: 10000 });
  await expect(page.locator('.cam-img.on')).toHaveCount(1);
  expect(await page.evaluate(() => window.__camUrls.some((u) => u.includes('screen=1')))).toBe(true);
  expect(errors).toEqual([]);
});

test('a screen that becomes an RTSP camera under the same id loses its sign', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await showScreen(page);
  await expect(page.locator('.cam-live')).toBeVisible();
  await page.evaluate(() => {
    const c = JSON.parse(localStorage.getItem('pb-demo-config'));
    c.cameras.sources[0] = { ...c.cameras.sources[0], kind: 'rtsp', url: 'rtsp://u:p@10.0.0.9/live' };
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  });
  // the panel that still calls it the screen is refused, reads the settings again, and shows the camera without the sign
  await expect(page.locator('.cam-live')).toBeHidden({ timeout: 10000 });
  await expect(page.locator('.cam-img.on')).toHaveCount(1);
  expect(errors).toEqual([]);
});

test('the screen is off by default, and over Wi-Fi only when allowed', async ({ page, context }) => {
  await showScreen(page, { desktop: false });
  await expect(page.locator('.cam-note')).toHaveText('Turn on “Show this computer’s screen” in Settings › General › Cameras');
  await expect(page.locator('.cam-img.on')).toHaveCount(0);

  const wifi = await context.newPage();
  await showScreen(wifi, { transport: 'wifi' });
  await expect(wifi.locator('.cam-note')).toHaveText('The screen goes to the phone over USB only. Allow Wi-Fi in Settings › General › Cameras');
  await expect(wifi.locator('.cam-live')).toBeHidden();

  const allowed = await context.newPage();
  await showScreen(allowed, { transport: 'wifi', overWifi: true });
  await expect(allowed.locator('.cam-img.on')).toHaveCount(1);
  await expect(allowed.locator('.cam-live')).toBeVisible();
});

test('settings: the screen is added once, with no address, and named in the widget', async ({ page }) => {
  await show(page, { widget: {}, cameras: [] });
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#general');
  await expect(page.locator('#cameraScreen')).toBeVisible();
  await page.locator('#cameraScreen .switch').click();
  await page.locator('#cameraAddScreen').click();
  await expect(page.locator('#cameraAddScreen')).toBeDisabled();       // one screen
  const row = page.locator('#cameraList .cam-row').first();
  await expect(row).toContainText('This computer’s screen');
  await expect(row.locator('input')).toHaveCount(1);                    // a name, no address
  await expect(row.locator('select')).toHaveCount(1);                   // the rate, no RTSP transport
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  const saved = await page.evaluate(async () => (await (await fetch('/api/settings')).json()).cameras);
  expect(saved.desktop).toBe(true);
  expect(saved.desktopOverWifi).toBeFalsy();
  expect(saved.sources).toEqual([expect.objectContaining({ kind: 'desktop', url: '' })]);
  await page.goto('/settings/#pages');
  await page.locator('#canvas [title="Camera"]').click();
  await expect(page.locator('#inspector select').first().locator('option', { hasText: 'This computer’s screen' })).toHaveCount(1);
});

test('settings: the screen is offered on Windows only', async ({ page }) => {
  await page.addInitScript(() => { window.__demoOs = 'linux'; });
  await show(page, { widget: {}, cameras: [] });
  await page.setViewportSize({ width: 1280, height: 1000 });
  await page.goto('/settings/#general');
  await expect(page.locator('#cameraAdd')).toBeVisible();
  await expect(page.locator('#cameraScreen')).toBeHidden();
});

// The Wake button on the offline panel: shown only when the app can wake the paired PC, one burst per allowed tap.
const { test, expect } = require('@playwright/test');

// A stub of the app's native bridge: the page may only hand it a computer's id.
async function open(page, { can = true, unreachableNight = false, unreachableNightDelayMin = 5 } = {}) {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  // remembers which of the panel's 1 s wake timers are still running (the clock's own setInterval is already in place)
  await page.addInitScript(() => {
    const set = window.setInterval, clear = window.clearInterval;
    window.__wakeTimers = new Set();
    window.setInterval = (fn, ms, ...args) => {
      const id = set(fn, ms, ...args);
      if (ms === 1000 && String(fn).includes('wakeRender')) window.__wakeTimers.add(id);
      return id;
    };
    window.clearInterval = (id) => { window.__wakeTimers.delete(id); return clear(id); };
  });
  await page.addInitScript((can) => {
    window.__phoneboxKey = 'k';
    window.__wakes = [];
    window.Android = {
      pcs: () => JSON.stringify([{ id: 'pc1', name: 'Desk', active: true }]),
      canWake: () => { window.__canCalls = (window.__canCalls || 0) + 1; return window.__can ?? can; },
      wakePc: (key, id) => { window.__wakes.push(id); return true; },
    };
  }, can);
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).not.toHaveCount(0);
  await page.clock.pauseAt(new Date('2026-01-01T12:01:00Z'));
  await page.evaluate(async ({ unreachableNight, unreachableNightDelayMin }) => {
    window.__demoFetch = window.fetch;
    window.fetch = () => Promise.reject(new TypeError('the agent is not running'));
    const m = await import('/panel/main.js');
    m.cfg.display.nightWhenUnreachable = unreachableNight;
    m.cfg.display.unreachableNightDelayMin = unreachableNightDelayMin;
    m.setOnline(false);
  }, { unreachableNight, unreachableNightDelayMin });
}

const wakes = (page) => page.evaluate(() => window.__wakes);
const button = (page) => page.locator('#wake button');

test('an unreachable PC shows the Wake button without sending anything', async ({ page }) => {
  await open(page);
  await expect(button(page)).toBeVisible();
  await expect(button(page)).toHaveText('Wake the PC');
  expect(await page.locator('#wake').evaluate((el) => getComputedStyle(el).zIndex)).toBe('6');
  expect(await wakes(page)).toEqual([]);
});

test('a double tap sends one wake for the active computer and shows that it is waking', async ({ page }) => {
  await open(page);
  await button(page).click();
  await button(page).click({ force: true });
  expect(await wakes(page)).toEqual(['pc1']);
  await expect(button(page)).toHaveText('Waking…');
  await expect(button(page)).toBeDisabled();
});

test('the button works again after 10 seconds', async ({ page }) => {
  await open(page);
  await button(page).click();
  await page.clock.runFor(10_500);
  await expect(button(page)).toBeEnabled();
  await button(page).click();
  expect(await wakes(page)).toEqual(['pc1', 'pc1']);
});

test('after 3 minutes without an answer it says the PC did not wake', async ({ page }) => {
  await open(page);
  await button(page).click();
  await page.clock.runFor(181_000);
  await expect(page.locator('#wake .note')).toContainText("Didn't wake");
  await expect(button(page)).toHaveText('Wake the PC');
});

test('the "did not wake" note has an opaque backing so it stays readable over the panel', async ({ page }) => {
  await open(page);
  await button(page).click();
  await page.clock.runFor(181_000);
  const alpha = await page.locator('#wake .note').evaluate((el) => {
    const m = getComputedStyle(el).backgroundColor.match(/rgba?\(([^)]+)\)/);
    const parts = m ? m[1].split(',').map(Number) : [0, 0, 0, 0];
    return parts.length === 4 ? parts[3] : 1;
  });
  expect(alpha).toBeGreaterThanOrEqual(0.9);
});

test('a PC that stays unreachable all night does not poll the app every second', async ({ page }) => {
  await open(page);
  await page.clock.runFor(60_000);
  expect(await page.evaluate(() => window.__canCalls)).toBeLessThan(20);
});

test('the 1 s wake timer stops when the 3 minutes are over, even if the network went away and the button is hidden', async ({ page }) => {
  await open(page);
  await button(page).click();
  expect(await page.evaluate(() => window.__wakeTimers.size)).toBe(1);
  await page.evaluate(() => { window.__can = false; }); // the phone leaves the local network
  await page.clock.runFor(190_000);
  await expect(page.locator('#wake')).toBeHidden();
  expect(await page.evaluate(() => window.__wakeTimers.size)).toBe(0);
});

test('without a stored MAC or a local network there is no Wake button', async ({ page }) => {
  await open(page, { can: false });
  await expect(page.locator('#wake')).toBeHidden();
});

test('when the agent answers again the button goes away and the next outage starts fresh', async ({ page }) => {
  await open(page);
  await button(page).click();
  await expect(button(page)).toHaveText('Waking…');
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(true); });
  await expect(page.locator('#wake')).toBeHidden();
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(false); });
  await expect(button(page)).toHaveText('Wake the PC');
  await expect(button(page)).toBeEnabled();
});

test('the unreachable setting waits the configured delay before showing the night screen', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  await page.clock.runFor(59_000);
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)night($|\s)/);
  await page.clock.runFor(2_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
});

test('the night screen caused by an outage is cleared when the agent answers', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  await page.clock.runFor(61_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  await page.evaluate(async () => { (await import('/panel/main.js')).setOnline(true); });
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)night($|\s)/);
  await expect(button(page)).toBeHidden();
});

test('a short outage reconnect resets the delay and a second outage starts it again', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 5 });
  await page.clock.runFor(2_000);
  await page.clock.runFor(238_000);
  await page.evaluate(async () => {
    const key = 'pb-demo-config';
    const cfg = JSON.parse(localStorage.getItem(key) || 'null') || {};
    cfg.display = { ...(cfg.display || {}), nightWhenUnreachable: true, unreachableNightDelayMin: 5 };
    localStorage.setItem(key, JSON.stringify(cfg));
    window.fetch = window.__demoFetch;
  });
  // after four minutes away the poll asks every 10 s, not every second (#1035)
  await page.clock.runFor(10_000);
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)offline($|\s)/);
  await page.evaluate(async () => { window.fetch = () => Promise.reject(new TypeError('the agent is not running')); });
  await page.clock.runFor(2_000);
  await page.clock.runFor(298_000);
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)night($|\s)/);
  await page.clock.runFor(4_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
});

test('touching the outage night screen wakes it for 30 seconds and it returns while still unreachable', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  await page.clock.runFor(61_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  await page.mouse.click(300, 300);
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)night($|\s)/);
  await page.clock.runFor(31_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
});

test('a long outage never shows the night screen when the setting is disabled', async ({ page }) => {
  await open(page, { unreachableNight: false, unreachableNightDelayMin: 5 });
  await page.clock.runFor(301_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)offline($|\s)/);
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)night($|\s)/);
});

test('the unreachable night screen keeps the Wake the PC control reachable', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  await page.clock.runFor(61_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  await expect(button(page)).toBeVisible();
  expect(await page.locator('#wake').evaluate((el) => getComputedStyle(el).zIndex)).toBe('31');
  await button(page).click();
  expect(await wakes(page)).toEqual(['pc1']);
});

// #1275: over the night screen (and AOD) the button is still there to wake the PC, but in the night colours instead
// of a bright pill, and with pixel shift on it drifts with the night clock.
test('on the night screen the Wake button wears the night colours and drifts with pixel shift', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  const day = await button(page).evaluate((b) => getComputedStyle(b).backgroundColor);
  await page.clock.runFor(61_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  await expect(button(page)).toBeVisible();
  const night = await button(page).evaluate((b) => [getComputedStyle(b).backgroundColor, getComputedStyle(b).color]);
  expect(night[0]).not.toBe(day);
  expect(night).toEqual(['rgba(0, 0, 0, 0)', 'rgb(74, 58, 51)']);
  // pixel shift on: the button moves by the night clock's offset. CSS transitions run on real time, not the test's
  // clock, so they are turned off to measure where it ends up
  await page.addStyleTag({ content: '#wake { transition: none !important; }' });
  await page.evaluate(() => {
    document.body.classList.add('shifted');
    document.documentElement.style.setProperty('--night-x', '0vmin');
    document.documentElement.style.setProperty('--night-y', '0vmin');
  });
  const before = await page.locator('#wake').boundingBox();
  await page.evaluate(() => {
    document.documentElement.style.setProperty('--night-x', '4vmin');
    document.documentElement.style.setProperty('--night-y', '-3vmin');
  });
  const vmin = await page.evaluate(() => Math.min(innerWidth, innerHeight) / 100);
  const after = await page.locator('#wake').boundingBox();
  expect(after.x - before.x).toBeCloseTo(4 * vmin, 0);
  expect(after.y - before.y).toBeCloseTo(-3 * vmin, 0);
  // the largest step to the right (4 vmin) still leaves it on the screen
  expect(after.x + after.width).toBeLessThanOrEqual(await page.evaluate(() => innerWidth));
});

test('in the White theme the night Wake button is still in the night colours', async ({ page }) => {
  await open(page, { unreachableNight: true, unreachableNightDelayMin: 1 });
  await page.evaluate(() => { document.body.dataset.theme = 'white'; });
  await page.clock.runFor(61_000);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
  const night = await button(page).evaluate((b) => [getComputedStyle(b).backgroundColor, getComputedStyle(b).color]);
  expect(night).toEqual(['rgba(0, 0, 0, 0)', 'rgb(74, 58, 51)']);
});

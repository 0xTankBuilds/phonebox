// A macro's page: step (#1248) asks for a page with now: true. It skips the touch grace (a tap on this panel may have run
// the macro) and the gap since the last automatic switch, but not a page switch you paused.
const { test, expect } = require('@playwright/test');

const PAGES = ['one', 'two', 'three', 'four'].map((id) => ({ id, title: id[0].toUpperCase() + id.slice(1),
  widgets: [{ id: 'n-' + id, type: 'note', x: 0, y: 0, w: 12, h: 6, options: { text: 'Page ' + id } }] }));

async function show(page) {
  await page.clock.install();
  await page.goto('/panel/style.css');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], pages,
      display: { idleReturnSec: 0, minDwellSec: 60, touchGraceSec: 20, switchCountdownSec: 3 },
    }));
  }, PAGES);
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).toHaveCount(PAGES.length);
}

const activeDot = (page) => page.locator('#dots i').evaluateAll((d) => d.findIndex((x) => x.classList.contains('on')));
async function step(page, ms) { for (let t = 0; t < ms; t += 250) await page.clock.fastForward(250); }
async function stepUntil(page, fn, max) {
  for (let t = 0; t < max; t += 250) { if (await fn()) return; await page.clock.fastForward(250); }
  expect(await fn()).toBe(true);
}
const emit = (page, data) => page.evaluate((d) => window.PhoneBoxDemo.emit('goto', d), data);
// a tap on the page, like the tap on a shortcut key that runs the macro
const touch = async (page) => {
  await page.locator('.w-note').first().dispatchEvent('pointerdown', { button: 0, pointerType: 'touch', pointerId: 7, clientX: 40, clientY: 40 });
  await page.locator('.w-note').first().dispatchEvent('pointerup', { button: 0, pointerType: 'touch', pointerId: 7, clientX: 40, clientY: 40 });
};

test('a page: step right after a tap switches at once, where a webhook waits for the touch grace', async ({ page }) => {
  await show(page);
  await touch(page);
  await emit(page, { page: 'three' });
  await step(page, 5000);
  expect(await activeDot(page)).toBe(0); // a plain request waits while you are using the panel

  await emit(page, { page: 'four', countdown: 0, now: true });
  // the switch fades on the mocked clock; well within the 20 s touch grace the plain request still waits for
  await stepUntil(page, async () => (await activeDot(page)) === 3, 4000);
});

test('a page: step waits while page switching is paused', async ({ page }) => {
  await show(page);
  await page.evaluate(async () => { (await import('/panel/main.js')).setPagePaused(true); });
  await emit(page, { page: 'three', countdown: 0, now: true });
  await step(page, 5000);
  expect(await activeDot(page)).toBe(0);
  await expect(page.locator('#navCard')).toBeVisible();
});

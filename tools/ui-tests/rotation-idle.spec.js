const { test, expect } = require('@playwright/test');

// Automatic rotation next to the idle timer, the burn-in dim, paused rules and a rule's own switch,
// on a fake clock so the minutes involved run in an instant.
async function panel(page, display) {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/style.css');
  await page.evaluate((display) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      display: { touchGraceSec: 0, minDwellSec: 0, switchCountdownSec: 0, ...display },
      pages: ['one', 'two', 'three'].map((id) => ({ id, title: id, widgets: [
        { id: id + '-note', type: 'note', x: 0, y: 0, w: 12, h: 6, options: { text: id } },
      ] })),
    }));
  }, display);
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).toHaveCount(3);
}
const shown = (page) => page.locator('#dots i').evaluateAll((dots) => dots.findIndex((dot) => dot.classList.contains('on')));

test('a rotating panel off its home page still dims', async ({ page }) => {
  // the interval is long, so no step happens: only the idle return and the dim are in play
  await panel(page, { idleReturnSec: 90, idleDimMin: 2, rotationEnabled: true, rotationSec: 3600 });
  await page.evaluate(async () => (await import('/panel/main.js')).goPage(1, true));
  await page.clock.runFor(500);
  expect(await shown(page)).toBe(1);
  await page.clock.fastForward(125_000);
  await expect(page.locator('body')).toHaveClass(/dimmed/);
  expect(await shown(page)).toBe(1); // and it stayed on its page
});

test('with the rules paused, a panel set to rotate goes home when idle', async ({ page }) => {
  await panel(page, { idleReturnSec: 6, rotationEnabled: true, rotationSec: 3600 });
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    await m.toggleRulesPause(); // the overview's button: the demo agent pauses the rules for an hour
    m.goPage(2, true); // two pages from home, so the way back is the fade, not a smooth scroll
  });
  await page.clock.runFor(500);
  expect(await shown(page)).toBe(2);
  expect(await page.evaluate(async () => (await import('/panel/main.js')).rulesPaused > Date.now())).toBe(true);
  await page.clock.fastForward(10_000);
  await page.clock.runFor(1000);
  expect(await shown(page)).toBe(0);
});

test("a rule's switch to the next page restarts rotation's interval as it starts", async ({ page }) => {
  await panel(page, { idleReturnSec: 0, rotationEnabled: false, rotationSec: 5 });
  await page.clock.fastForward(20_000); // rotation's interval is long past
  const due = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    m.cfg.display.rotationEnabled = true;
    m.requestPage({ page: 'two', rule: 'r1', hold: false, countdown: 0 });
    m.pump(); // the smooth scroll to the next page starts; the page only changes halfway through it
    return m.rotationDue(Date.now());
  });
  expect(due).toBeNull();
});

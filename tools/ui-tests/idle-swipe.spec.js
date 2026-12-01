// Idle return (#1015): a swipe that starts on a Custom HTML widget scrolls the pager natively, but the touch stays inside
// the widget's frame, so the panel's own pointer and touch listeners never see it. The page change itself, and a tap
// inside such a widget, count as a touch for the idle timer; a page change the panel makes itself does not.
const { test, expect } = require('@playwright/test');

const html = (id) => ({ id: 'h-' + id, type: 'html', x: 0, y: 0, w: 12, h: 6, options: { html: '<p>Custom ' + id + '</p>' } });
const PAGES = ['one', 'two', 'three'].map((id) => ({ id, title: id[0].toUpperCase() + id.slice(1), widgets: [html(id)] }));

async function show(page) {
  await page.clock.install();
  await page.goto('/panel/style.css');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], pages,
      display: { idleReturnSec: 30, minDwellSec: 0, touchGraceSec: 20, switchCountdownSec: 3 },
    }));
  }, PAGES);
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).toHaveCount(PAGES.length);
  await expect(page.locator('body')).not.toHaveClass(/night/);
  // from here on the panel's time moves only when the test moves it, however slow the machine is
  await page.clock.pauseAt(await page.evaluate(() => Date.now() + 1000));
  // whether the "Back to One" countdown card has shown since the last look: going back to an adjacent page scrolls
  // smoothly in real time, so the card is watched, not the dots
  await page.evaluate(() => {
    const card = document.getElementById('navCard');
    let was = false;
    const look = (records) => { if (records.some((r) => /\bon\b/.test(r.oldValue || ''))) was = true; };
    const seen = new MutationObserver(look);
    seen.observe(card, { attributes: true, attributeFilter: ['class'], attributeOldValue: true });
    window.__homeQueued = () => {
      look(seen.takeRecords());
      const shown = was || card.classList.contains('on');
      was = false;
      return shown;
    };
  });
}

const activeDot = (page) => page.locator('#dots i').evaluateAll((d) => d.findIndex((x) => x.classList.contains('on')));
/** Runs the panel's clock for ms and says whether the idle return's countdown showed at any point meanwhile. */
async function queuedWithin(page, ms) {
  await page.evaluate(() => window.__homeQueued());
  await page.clock.runFor(ms);
  return page.evaluate(() => window.__homeQueued());
}

test('a swipe to another page that the panel never saw as a touch restarts the idle timer', async ({ page }) => {
  await show(page);
  // a long pause on Home: no idle return there, but the last touch is old by now
  expect(await queuedWithin(page, 40_000)).toBe(false);
  expect(await activeDot(page)).toBe(0);

  // the swipe started inside the Custom HTML widget's frame: the pager scrolls, no pointer or touch event reaches the panel
  await page.evaluate(() => {
    const pager = document.getElementById('pager');
    pager.style.scrollSnapType = 'none';
    pager.scrollLeft = pager.clientWidth;
    pager.dispatchEvent(new Event('scroll'));
  });
  expect(await activeDot(page)).toBe(1);

  expect(await queuedWithin(page, 25_000), 'EXPECTED: no "Back to One" countdown after a swipe | ACTUAL: it started on arrival').toBe(false);
  expect(await activeDot(page)).toBe(1);
  // the idle timer still runs, from the swipe
  expect(await queuedWithin(page, 10_000)).toBe(true);
});

test('a tap inside a Custom HTML widget restarts the idle timer', async ({ page }) => {
  await show(page);
  await page.keyboard.press('ArrowRight');
  expect(await activeDot(page)).toBe(1);
  const frame = page.frameLocator('[data-id="two"] iframe.html-frame');
  await expect(frame.locator('p')).toHaveText('Custom two');

  expect(await queuedWithin(page, 25_000)).toBe(false);
  await frame.locator('p').click();
  // without the tap, idle return would start 30 s after the arrow key
  expect(await queuedWithin(page, 25_000), 'EXPECTED: a tap inside the widget restarts the idle timer | ACTUAL: idle return ignored it').toBe(false);
  expect(await activeDot(page)).toBe(1);

  // a tap during the countdown keeps the page, as a touch on the panel itself does
  for (let t = 0; t < 10_000 && !(await page.evaluate(() => document.getElementById('navCard').classList.contains('on'))); t += 250) {
    await page.clock.runFor(250);
  }
  await expect(page.locator('#navCard')).toHaveClass(/\bon\b/);
  await page.waitForTimeout(1100); // the frame passes on one touch a second at most, whichever clock its page runs on
  await frame.locator('p').click();
  await page.clock.runFor(500);
  await expect(page.locator('#navCard')).not.toHaveClass(/\bon\b/);
  expect(await activeDot(page)).toBe(1);
});

test('a page the panel lands on again after a rebuild does not restart the idle timer', async ({ page }) => {
  await show(page);
  await page.keyboard.press('ArrowRight');
  expect(await activeDot(page)).toBe(1);
  expect(await queuedWithin(page, 20_000)).toBe(false);

  // turning the phone upright rebuilds the pages and puts the current one back (goPage), which is not a touch
  const before = await page.locator('[data-id="two"] iframe.html-frame').elementHandle();
  await page.setViewportSize({ width: 360, height: 780 });
  await expect.poll(() => before.evaluate((f) => f.isConnected)).toBe(false);
  expect(await activeDot(page)).toBe(1);

  // idle return starts 30 s after the arrow key, not 30 s after the rebuild
  expect(await queuedWithin(page, 14_000), 'EXPECTED: idle return on time | ACTUAL: the rebuild counted as a touch').toBe(true);
});

test('a move by the panel over several pages is not a swipe, also on the pages it passes', async ({ page }) => {
  await show(page);
  expect(await queuedWithin(page, 40_000)).toBe(false);
  // the panel's own smooth move from One to Three passes Two first: the pager reports each page it crosses
  await page.evaluate(async () => {
    const { goPage } = await import('/panel/main.js');
    const pager = document.getElementById('pager');
    goPage(2);
    pager.style.scrollSnapType = 'none';
    for (const i of [1, 2]) {
      pager.scrollLeft = i * pager.clientWidth;
      pager.dispatchEvent(new Event('scroll'));
    }
  });
  expect(await activeDot(page)).toBe(2);
  // no touch came in, so the idle timer is still old: the countdown back to One starts at once
  expect(await queuedWithin(page, 2_000)).toBe(true);
});

test('the panel staying on its page leaves no mark that hides the next swipe', async ({ page }) => {
  await show(page);
  expect(await queuedWithin(page, 40_000)).toBe(false);
  // a resize or the current page's overview tile goes to the page already shown; then a swipe from inside a widget
  await page.evaluate(async () => {
    const { goPage } = await import('/panel/main.js');
    goPage(0, true);
    const pager = document.getElementById('pager');
    pager.style.scrollSnapType = 'none';
    pager.scrollLeft = pager.clientWidth;
    pager.dispatchEvent(new Event('scroll'));
  });
  expect(await activeDot(page)).toBe(1);
  // the swipe counted as a touch: no countdown back to One soon after it
  expect(await queuedWithin(page, 2_000)).toBe(false);
});

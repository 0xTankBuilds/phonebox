// Swiping left on the last page wraps to the first, and right on the first wraps to the last: wherever an ordinary
// swipe would turn the page, a key included, and not where a control keeps sideways moves for itself (#487).
const { test, expect } = require('@playwright/test');

const SHORTCUTS = [{ id: 'k', label: 'Key', icon: '🔘', color: '#6b7280', cmd: 'builtin:keys' }];

async function open(page) {
  await page.setViewportSize({ width: 800, height: 400 });
  await page.addInitScript((config) => localStorage.setItem('pb-demo-config', config), JSON.stringify({
    night: { enabled: false }, rules: [], shortcuts: SHORTCUTS, display: { idleReturnSec: 0 },
    pages: [
      { id: 'home', title: 'Home', widgets: [{ id: 'n', type: 'note', x: 0, y: 0, w: 12, h: 6, options: { text: 'Home' } }] },
      { id: 'mid', title: 'Mid', widgets: [{ id: 'm', type: 'note', x: 0, y: 0, w: 12, h: 6, options: { text: 'Mid' } }] },
      { id: 'keys', title: 'Keys', widgets: [{ id: 'b', type: 'button', x: 0, y: 0, w: 8, h: 6, options: { id: 'k' } }] },
    ],
  }));
  await page.goto('/panel/');
  await expect(page.locator('body')).not.toHaveClass(/night/);
  await page.evaluate(() => window.onAndroidKey('prev')); // Home → the last page
  await expect.poll(() => active(page)).toBe(2);
  return page.locator('[data-id="keys"] .w-button .key');
}
const active = (page) => page.locator('#dots i').evaluateAll((d) => d.findIndex((x) => x.classList.contains('on')));
// a quick swipe 160 px to the left, as touch events (the wrap listens for them on the pager)
const swipeLeft = (el) => el.evaluate((node) => {
  const mk = (type, x) => {
    const e = new Event(type, { bubbles: true, cancelable: true });
    const touch = { clientX: x, clientY: 200 };
    e.touches = type === 'touchstart' ? [touch] : [];
    e.changedTouches = [touch];
    return e;
  };
  node.dispatchEvent(mk('touchstart', 400));
  node.dispatchEvent(mk('touchend', 240));
});

test('a swipe that starts on a key wraps from the last page to the first', async ({ page }) => {
  const key = await open(page);
  await swipeLeft(key);
  await expect.poll(() => active(page)).toBe(0);
});

test('a swipe that starts on something that keeps sideways moves does not wrap', async ({ page }) => {
  const key = await open(page);
  await key.evaluate((el) => { el.style.touchAction = 'none'; });
  await swipeLeft(key);
  await page.waitForTimeout(300);
  expect(await active(page)).toBe(2);
});

// Some WebViews end a swipe at the first or last page with a touchcancel instead of a touchend (#651)
const swipeLeftCancelled = (el, from = 400) => el.evaluate((node, from) => {
  const mk = (type, x) => {
    const e = new Event(type, { bubbles: true, cancelable: true });
    const touch = { clientX: x, clientY: 200 };
    e.touches = type === 'touchcancel' ? [] : [touch];
    e.changedTouches = [touch];
    return e;
  };
  node.dispatchEvent(mk('touchstart', from));
  node.dispatchEvent(mk('touchmove', from - 80));
  node.dispatchEvent(mk('touchmove', from - 160));
  node.dispatchEvent(mk('touchcancel', from - 160));
}, from);

test('a swipe the WebView ends with a touchcancel still wraps', async ({ page }) => {
  const key = await open(page);
  await swipeLeftCancelled(key);
  await expect.poll(() => active(page)).toBe(0);
});

test('a cancelled touch that barely moved, came back, or began at the screen edge (the back gesture), does not wrap', async ({ page }) => {
  const key = await open(page);
  await key.evaluate((node) => {
    const mk = (type, x) => { const e = new Event(type, { bubbles: true }); const t = { clientX: x, clientY: 200 }; e.touches = type === 'touchcancel' ? [] : [t]; e.changedTouches = [t]; return e; };
    node.dispatchEvent(mk('touchstart', 400)); node.dispatchEvent(mk('touchmove', 390)); node.dispatchEvent(mk('touchcancel', 390));
  });
  // the cancel itself says the finger came back: its position counts, not the last move's
  await key.evaluate((node) => {
    const mk = (type, x) => { const e = new Event(type, { bubbles: true }); const t = { clientX: x, clientY: 200 }; e.touches = type === 'touchcancel' ? [] : [t]; e.changedTouches = [t]; return e; };
    node.dispatchEvent(mk('touchstart', 400)); node.dispatchEvent(mk('touchmove', 240)); node.dispatchEvent(mk('touchcancel', 390));
  });
  await swipeLeftCancelled(key, 790); // starts 10 px from the right edge of the 800 px screen
  await page.waitForTimeout(300);
  expect(await active(page)).toBe(2);
});

test('the pager has no overscroll effect of its own at the ends', async ({ page }) => {
  await open(page);
  expect(await page.locator('#pager').evaluate((el) => getComputedStyle(el).overscrollBehaviorX)).toBe('none');
});

// The wrap jumps (a smooth scroll would rewind across every page), with the old page sliding out and the other one in,
// in the swipe's direction, so it doesn't look like a cut (#956)
test('a wrap slides the page out and the other one in, and leaves the pager as it was', async ({ page }) => {
  await page.addInitScript(() => {
    window.__slides = [];
    const animate = Element.prototype.animate;
    Element.prototype.animate = function (frames, opts) {
      if (this.id === 'pager') window.__slides.push(frames.map((f) => f.transform));
      return animate.call(this, frames, opts);
    };
  });
  const key = await open(page);
  await swipeLeft(key);
  await expect.poll(() => active(page)).toBe(0);
  // out to the left, in from the right
  await expect.poll(() => page.evaluate(() => window.__slides)).toEqual([['none', 'translateX(-8%)'], ['translateX(8%)', 'none']]);
  await expect.poll(() => page.locator('#pager').evaluate((el) => el.getAnimations().length)).toBe(0);
  expect(await page.locator('#pager').evaluate((el) => [getComputedStyle(el).transform, getComputedStyle(el).opacity])).toEqual(['none', '1']);
});

test('with reduced motion the wrap is a plain jump', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.addInitScript(() => {
    window.__slides = 0;
    const animate = Element.prototype.animate;
    Element.prototype.animate = function (...a) { if (this.id === 'pager') window.__slides++; return animate.apply(this, a); };
  });
  const key = await open(page);
  await swipeLeft(key);
  await expect.poll(() => active(page)).toBe(0);
  expect(await page.evaluate(() => window.__slides)).toBe(0);
});

// #1151: an older WebView (Chrome before 84, Android 10 on MIUI 12) has Element.animate but no Animation.finished;
// reading .then of it threw half way through the wrap, and the panel stayed blank
test('a wrap still turns the page, and the next one too, where animations have no finished promise', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(Animation.prototype, 'finished', { get: () => undefined, configurable: true });
    // count the onfinish handlers that have run, so the test waits for the wrap's own handler, not for a delay
    const own = Object.getOwnPropertyDescriptor(Animation.prototype, 'onfinish');
    Object.defineProperty(Animation.prototype, 'onfinish', {
      configurable: true,
      get() { return own.get.call(this); },
      set(fn) {
        own.set.call(this, typeof fn !== 'function' ? fn : function (...args) {
          try { return fn.apply(this, args); } finally { window.__finishedHandlers = (window.__finishedHandlers || 0) + 1; }
        });
      },
    });
  });
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  const key = await open(page);
  await swipeLeft(key);
  await expect.poll(() => active(page)).toBe(0);
  await expect(page.locator('[data-id="home"] .note-t')).toHaveText('Home');
  // the dot moves when the page does, before the incoming slide ends: wait until both slides' onfinish have run
  await expect.poll(() => page.evaluate(() => window.__finishedHandlers || 0)).toBeGreaterThanOrEqual(2);
  await page.evaluate(() => window.onAndroidKey('prev'));
  await expect.poll(() => active(page)).toBe(2);
  await swipeLeft(key);
  await expect.poll(() => active(page)).toBe(0);
  expect(errors).toEqual([]);
});

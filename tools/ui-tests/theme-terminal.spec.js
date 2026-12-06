// The terminal theme recolours through the panel's colour variables, not a filter over the page, so status colours
// keep their meaning. These checks look at what built widgets carry and at the page itself.
const { test, expect } = require('@playwright/test');

async function show(page, display = {}) {
  await page.goto('/panel/style.css');
  await page.evaluate((display) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      display: { idleReturnSec: 0, ...display },
      pages: [{ id: 'theme', title: 'Theme', widgets: [
        { id: 'clock', type: 'clock', x: 0, y: 0, w: 4, h: 3, options: { weather: false } },
        { id: 'cpu', type: 'stat', x: 4, y: 0, w: 4, h: 3, options: { metric: 'cpu' } },
        { id: 'gauge', type: 'gauge', x: 8, y: 0, w: 4, h: 3, options: { metric: 'gpu' } },
      ] }] }));
  }, display);
  await page.goto('/panel/');
  await expect(page.locator('.w-stat').first()).toBeVisible();
}

// a session row in each state, outside any widget, to read the status colours the stylesheet gives them
async function sessionFixture(page) {
  await page.evaluate(() => {
    const fixture = document.createElement('div');
    fixture.id = 'terminal-status';
    fixture.style.cssText = 'position:fixed;top:0;left:0;pointer-events:none';
    fixture.innerHTML = '<div class="sess waiting"><span class="st"></span></div>';
    document.body.append(fixture);
  });
}

test('the terminal theme reaches <html>, gives widgets its phosphor and puts no filter on the page', async ({ page }) => {
  await show(page, { theme: 'terminal' });
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'terminal');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'terminal');
  await expect.poll(() => page.locator('.w-stat').first().evaluate((n) => n.style.getPropertyValue('--c'))).toBe('#33ff66');
  await expect(page.locator('#pager')).toHaveCSS('filter', 'none');
  await expect(page.locator('.clock')).toHaveCSS('font-family', /PB CRT/);
  // a full chart (CPU near 100 %) stays behind the number: dimmer than stock, and the number keeps its dark halo
  await expect(page.locator('.w-stat canvas').first()).toHaveCSS('opacity', '0.4');
  await expect(page.locator('.w-stat .t-val').first()).toHaveCSS('text-shadow', /rgba\(0, 0, 0, 0\.9\)/);
});

test('the terminal theme keeps status colours apart from its green', async ({ page }) => {
  await show(page, { theme: 'terminal' });
  const colours = await page.evaluate(() => {
    const css = getComputedStyle(document.documentElement);
    return ['--ok', '--warn', '--err', '--info'].map((name) => css.getPropertyValue(name).trim());
  });
  expect(colours).toEqual(['#33ff66', '#ffb000', '#ff4545', '#5ce1ff']);
  await sessionFixture(page);
  // a session waiting for an answer still shows red
  await expect(page.locator('#terminal-status .waiting .st')).toHaveCSS('background-color', 'rgb(239, 68, 68)');
});

test('the terminal theme keeps a pushed level in a Smart Stack title and in its bar', async ({ page }) => {
  await show(page, { theme: 'terminal' });
  await page.evaluate(() => {
    const stack = document.createElement('div');
    stack.id = 'terminal-push';
    stack.className = 'w';
    stack.style.cssText = 'position:fixed;top:0;left:0;width:200px;pointer-events:none';
    stack.innerHTML = '<div class="w-title" id="terminal-plain">Stack</div>'
      + '<div class="w w-push" style="--c: var(--err)"><div class="w-title" id="terminal-level">Build</div>'
      + '<div class="track"><i style="width:50%"></i></div></div>';
    document.body.append(stack);
  });
  await expect(page.locator('#terminal-level')).toHaveCSS('color', 'rgb(255, 69, 69)');
  await expect(page.locator('#terminal-push .track i')).toHaveCSS('background-image', /rgb\(255, 69, 69\)/);
  // an ordinary heading stays green
  await expect(page.locator('#terminal-plain')).toHaveCSS('color', 'rgb(51, 255, 102)');
});

test('the terminal theme uses its green over the stock accent, but not over a chosen one', async ({ page }) => {
  await show(page, { theme: 'terminal', accent: '#2dd4bf' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(51, 255, 102)');
  await show(page, { theme: 'terminal', accent: '#3366ff' });
  await expect.poll(() => page.evaluate(() => document.documentElement.style.getPropertyValue('--accent'))).toBe('rgb(51, 102, 255)');
});

test('the terminal theme stops blinking and drops its scanlines with reduced motion', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await show(page, { theme: 'terminal' });
  await expect(page.locator('.clock .colon')).toHaveCSS('animation-name', 'none');
  // the dim colon (the blink's off half) too: its own blink rule is more specific
  await page.locator('.clock .colon').first().evaluate((n) => n.classList.add('dim'));
  await expect(page.locator('.clock .colon').first()).toHaveCSS('animation-name', 'none');
  expect(await page.locator('.date').first().evaluate((n) => getComputedStyle(n, '::after').animationName)).toBe('none');
  expect(await page.evaluate(() => getComputedStyle(document.documentElement, '::after').display)).toBe('none');
});

test('the terminal theme drops its scanlines, vignette and glow on e-ink, and idle dim still works there', async ({ page }) => {
  await show(page, { theme: 'terminal', eInk: true });
  await expect(page.locator('body')).toHaveClass(/\be-ink\b/);
  await expect(page.locator('html')).toHaveClass(/\be-ink\b/);
  const pseudo = await page.evaluate(() => [getComputedStyle(document.body, '::before').display, getComputedStyle(document.documentElement, '::after').display]);
  expect(pseudo).toEqual(['none', 'none']);
  await expect(page.locator('.w-stat').first()).toHaveCSS('text-shadow', 'none');
  await expect(page.locator('.clock .colon')).toHaveCSS('animation-name', 'none');
  // the block cursor after the date stays still too: an e-ink screen redraws on every blink
  expect(await page.locator('.date').first().evaluate((n) => getComputedStyle(n, '::after').animationName)).toBe('none');
  await page.evaluate(() => document.body.classList.add('dimmed'));
  expect(await page.evaluate(() => getComputedStyle(document.body, '::after').opacity)).toBe('0.65');
});

test('the scanlines are drawn once, without an animation, and leave the idle-dim layer alone', async ({ page }) => {
  await show(page, { theme: 'terminal' });
  const lines = await page.evaluate(() => {
    const css = getComputedStyle(document.documentElement, '::after');
    return { display: css.display, opacity: css.opacity, animation: css.animationName, events: css.pointerEvents };
  });
  expect(lines).toEqual({ display: 'block', opacity: '1', animation: 'none', events: 'none' });
  // body::after is the idle-dim layer: black, hidden until the panel dims, then over the panel and catching the wake tap
  const dim = () => page.evaluate(() => {
    const css = getComputedStyle(document.body, '::after');
    return { background: css.backgroundColor, opacity: css.opacity, events: css.pointerEvents };
  });
  expect(await dim()).toEqual({ background: 'rgb(0, 0, 0)', opacity: '0', events: 'none' });
  await page.evaluate(() => document.body.classList.add('dimmed'));
  await expect.poll(dim).toEqual({ background: 'rgb(0, 0, 0)', opacity: '0.65', events: 'auto' });
});

const { test, expect } = require('@playwright/test');
const templates = require('../../agent/PhoneBox.Agent/templates.json');

// Every template page in the white theme: text has to stand out from the surface it is drawn on. 3:1 is the WCAG
// minimum for large text and for controls; most text here is small, but a light colour that slipped through (a fixed
// dark-theme accent on white) lands far below it, so this finds those without flagging deliberate muted text.
const MIN = 3;

async function lowContrast(page) {
  return page.evaluate((min) => {
    // color-mix() computes to color(srgb r g b / a) with channels from 0 to 1, the rest to rgb()/rgba().
    const parse = (c) => {
      const srgb = c.match(/color\(srgb ([^)]+)\)/);
      if (srgb) {
        const [r, g, b, a = 1] = srgb[1].split(/[ /]+/).filter(Boolean).map(Number);
        return { r: r * 255, g: g * 255, b: b * 255, a };
      }
      const m = c.match(/rgba?\(([^)]+)\)/);
      if (!m) return null;
      const [r, g, b, a = 1] = m[1].split(/[ ,/]+/).filter(Boolean).map(Number);
      return { r, g, b, a };
    };
    const lum = ({ r, g, b }) => {
      const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; };
      return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
    };
    const over = (top, under) => ({
      r: top.r * top.a + under.r * (1 - top.a), g: top.g * top.a + under.g * (1 - top.a),
      b: top.b * top.a + under.b * (1 - top.a), a: 1,
    });
    // The surface under an element: the first opaque background up the tree, with translucent ones laid over it.
    // A background image (art, a photo, a gradient) can't be judged from styles, so text on one is skipped.
    const surface = (el) => {
      const layers = [];
      for (let e = el; e && e.nodeType === 1; e = e.parentElement) {
        const cs = getComputedStyle(e);
        if (cs.backgroundImage !== 'none' && e !== document.body) return null;
        const c = parse(cs.backgroundColor);
        if (c && c.a > 0) { layers.push(c); if (c.a >= 1) break; }
      }
      let base = { r: 255, g: 255, b: 255, a: 1 };
      for (const layer of layers.reverse()) base = over(layer, base);
      return base;
    };
    const bad = [];
    const walker = document.createTreeWalker(document.querySelector('.page.active, .page') || document.body, NodeFilter.SHOW_TEXT);
    const seen = new Set();
    for (let n = walker.nextNode(); n; n = walker.nextNode()) {
      const el = n.parentElement;
      if (!el || seen.has(el) || !n.textContent.trim()) continue;
      seen.add(el);
      if (el.closest('svg, canvas, [aria-hidden="true"], [hidden]')) continue;
      const rect = el.getBoundingClientRect();
      if (!rect.width || !rect.height) continue;
      const cs = getComputedStyle(el);
      if (cs.visibility === 'hidden' || cs.display === 'none') continue;
      const fg = parse(cs.color), bg = surface(el);
      if (!fg || !bg) continue;
      const shown = over(fg, bg);
      const [a, b] = [lum(shown), lum(bg)].sort((x, y) => y - x);
      const ratio = (a + 0.05) / (b + 0.05);
      if (ratio < min) {
        const cls = el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/).join('.') : '';
        const w = el.closest('.w');
        bad.push(`${w ? [...w.classList].find(c => c.startsWith('w-') && c !== 'w-title') || '' : ''} ${el.tagName.toLowerCase()}${cls} "${n.textContent.trim().slice(0, 24)}" ${cs.color} ${ratio.toFixed(2)}`);
      }
    }
    return bad;
  }, MIN);
}

for (const tpl of templates) {
  test(`white theme keeps text readable on the ${tpl.id} template`, async ({ page }) => {
    await page.setViewportSize({ width: 780, height: 360 });
    await page.goto('/panel/style.css');
    await page.evaluate((tpl) => {
      localStorage.setItem('pb-demo-config', JSON.stringify({
        night: { enabled: false }, shortcuts: [], display: { theme: 'white' },
        pages: [{ id: tpl.id, title: tpl.title, widgets: tpl.widgets.map((w, i) => ({ id: 'w' + i, ...w })) }],
      }));
    }, tpl);
    await page.goto('/panel/');
    await expect(page.locator('body')).toHaveAttribute('data-theme', 'white');
    await expect(page.locator('.page .w').first()).toBeVisible();
    await page.waitForTimeout(1500);
    expect(await lowContrast(page)).toEqual([]);
  });
}

// The template runs above use today's date, so today falls on a weekend only two days a week: pin a Saturday.
test('today on a weekend stays readable in the white theme calendar', async ({ page }) => {
  await page.clock.install({ time: new Date(2026, 11, 5, 12, 0) }); // a Saturday
  await page.setViewportSize({ width: 780, height: 360 });
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    night: { enabled: false }, shortcuts: [], display: { theme: 'white' },
    pages: [{ id: 'p', title: 'P', widgets: [{ id: 'c', type: 'calendar', x: 0, y: 0, w: 6, h: 6 }] }],
  })));
  await page.goto('/panel/');
  await expect(page.locator('.cal-d.today.we')).toHaveCount(1);
  expect(await lowContrast(page)).toEqual([]);
});

test('a pushed value in a Smart Stack keeps its level colour on the white theme', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    night: { enabled: false }, shortcuts: [], display: { theme: 'white' }, pages: [{ id: 'p', title: 'P', widgets: [] }],
  })));
  await page.goto('/panel/');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'white');
  const colours = await page.evaluate(() => {
    const stack = document.createElement('div');
    stack.className = 'w';
    stack.innerHTML = '<div class="w w-push" style="--c: rgb(200, 0, 0)"><div class="w-title">level</div></div>'
      + '<div class="w"><div class="w-title">plain</div></div>';
    document.body.append(stack);
    const [pushed, plain] = stack.querySelectorAll('.w-title');
    return { pushed: getComputedStyle(pushed).color, plain: getComputedStyle(plain).color,
      muted: getComputedStyle(document.body).getPropertyValue('--muted').trim() };
  });
  expect(colours.pushed).toBe('rgb(200, 0, 0)');
  expect(colours.plain).not.toBe('rgb(200, 0, 0)');
});

test('a playing radio card in a carousel gets the dark border on the white theme', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    night: { enabled: false }, shortcuts: [], display: { theme: 'white' }, pages: [{ id: 'p', title: 'P', widgets: [] }],
  })));
  await page.goto('/panel/');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'white');
  const borders = await page.evaluate(() => {
    const carousel = document.createElement('div');
    carousel.className = 'radio-carousel';
    carousel.innerHTML = '<div class="radio-card is-playing">a</div><div class="radio-card">b</div>';
    document.body.append(carousel);
    const [playing, idle] = carousel.querySelectorAll('.radio-card');
    return { playing: getComputedStyle(playing).borderTopColor, idle: getComputedStyle(idle).borderTopColor };
  });
  expect(borders.playing).toBe('rgb(0, 0, 0)');
  expect(borders.idle).not.toBe('rgb(0, 0, 0)');
});

test('the GitHub stars widget keeps its text readable on the white theme', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    night: { enabled: false }, shortcuts: [], display: { theme: 'white' },
    pages: [{ id: 'p', title: 'P', widgets: [{ id: 'gs', type: 'github-stars', x: 0, y: 0, w: 6, h: 6,
      options: { repos: ['ersinkoc/phonebox', 'someone/missing-repo', 'someone/brand-new'] } }] }],
  })));
  await page.goto('/panel/');
  await expect(page.locator('body')).toHaveAttribute('data-theme', 'white');
  await expect(page.locator('.w-github-stars .gs-chg').first()).toBeVisible();
  expect(await lowContrast(page)).toEqual([]);
});

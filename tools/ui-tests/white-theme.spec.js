const { test, expect } = require('@playwright/test');

test('saving the white theme applies a high-contrast palette and preserves the accent to the panel', async ({ page }) => {
  await page.goto('/settings/#general');
  const theme = page.locator('[data-bind="display.theme"]');
  await expect(theme).toHaveValue('default');
  await theme.selectOption('white');
  await page.locator('[data-bind="display.accent"]').fill('#125c85');
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();

  await page.goto('/panel/');
  const body = page.locator('body');
  await expect(body).toHaveAttribute('data-theme', 'white');
  await expect(body).toHaveCSS('background-color', 'rgb(255, 255, 255)');
  await expect(body).toHaveCSS('color', 'rgb(0, 0, 0)');
  await expect(page.locator('html')).toHaveCSS('filter', 'none');
  const palette = await body.evaluate(el => {
    const css = getComputedStyle(el);
    return ['--muted', '--line', '--accent'].map(key => css.getPropertyValue(key).trim());
  });
  expect(palette).toEqual(['#404040', '#999', 'rgb(18, 92, 133)']);
});

test('white quota cards use contrasting arcs and labels', async ({ page }) => {
  await page.setViewportSize({ width: 900, height: 600 });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, shortcuts: [], display: { theme: 'white' },
      pages: [{ id: 'contrast', title: 'Contrast', widgets: [
        { id: 'quotas', type: 'quotas', x: 0, y: 0, w: 8, h: 6, options: { providers: ['codex'] } },
        { id: 'stat', type: 'stat', x: 8, y: 0, w: 4, h: 2, options: { metric: 'cpu' } },
        { id: 'chart', type: 'chart', x: 8, y: 2, w: 4, h: 2, options: { metric: 'cpu' } },
        { id: 'meters', type: 'meters', x: 8, y: 4, w: 4, h: 2, options: {} }
      ] }]
    }));
  });
  await page.goto('/panel/');
  await expect(page.locator('.w-quotas')).toHaveCount(1);
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas = { providers: [{
      id: 'codex', name: 'Codex', plan: 'Plus',
      limits: [{ label: 'Weekly', percent: 24, resetsAt: Date.now() + 3600000, windowSec: 7200 }]
    }] };
    emit('quotas');
  });

  await expect(page.locator('.q-plan')).toHaveCSS('color', 'rgb(0, 0, 0)');
  await expect(page.locator('.q-left')).toHaveCSS('color', 'rgb(23, 97, 58)');
  await expect(page.locator('.q-pace.calm')).toHaveCSS('color', 'rgb(23, 97, 58)');
  await expect(page.locator('.q-dial .bg')).toHaveCSS('stroke', 'rgb(153, 153, 153)');
  await expect(page.locator('.q-dial .bg')).toHaveCSS('stroke-width', '6px');
  await expect(page.locator('.q-dial .fg')).toHaveCSS('stroke-width', '9px');
  await expect(page.locator('.q-dial .fg')).toHaveCSS('stroke', 'rgb(22, 22, 22)');
  await expect(page.locator('.q-dial .fg')).toHaveCSS('filter', 'none');
  await expect(page.locator('.q-dial .pace-outline')).toHaveCSS('stroke', 'rgb(0, 0, 0)');
  await expect(page.locator('.q-dial .pace')).toHaveCSS('stroke', 'rgb(255, 255, 255)');
  await expect(page.locator('.t-label')).toHaveCSS('color', 'rgb(0, 0, 0)');
  await expect(page.locator('.w-chart .s-label')).toHaveCSS('color', 'rgb(0, 0, 0)');
  await expect(page.locator('.w-meters .track').first()).toHaveCSS('background-color', 'rgb(211, 211, 211)');
  await expect(page.locator('.w-meters .track i').first()).toHaveCSS('background-color', 'rgb(0, 0, 0)');
  const chartStroke = await page.locator('.w-chart canvas').evaluate(async canvas => {
    const { chart } = await import('/panel/main.js');
    chart(canvas, [{ data: [25, 50], max: 100, color: '#0f7067' }]);
    return canvas.getContext('2d').strokeStyle;
  });
  expect(chartStroke).toBe('#0f7067');
});

test('white chart swatches match their curves even when the first metric has no samples', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, shortcuts: [], display: { theme: 'white' },
      pages: [{ id: 'chart', title: 'Chart', widgets: [
        { id: 'chart', type: 'chart', x: 0, y: 0, w: 12, h: 6, options: { metrics: ['cpu', 'ram', 'down', 'up'] } }
      ] }]
    }));
  });
  await page.goto('/panel/');
  const swatches = page.locator('.w-chart .chart-swatch path');
  await expect(swatches).toHaveCount(4);
  const styles = await swatches.evaluateAll(paths => paths.map(path => [
    path.getAttribute('stroke'),
    (path.getAttribute('stroke-dasharray') || '').split(' ').filter(Boolean).map(Number)
  ]));
  expect(new Set(styles.map(JSON.stringify)).size).toBe(4);

  const strokes = await page.locator('.w-chart canvas').evaluate(async (canvas, styles) => {
    const { chart } = await import('/panel/main.js');
    const ctx = canvas.getContext('2d');
    const original = ctx.stroke;
    const strokes = [];
    ctx.stroke = function () {
      strokes.push([this.strokeStyle, this.getLineDash().map(n => n / devicePixelRatio)]);
      return original.call(this);
    };
    try {
      chart(canvas, [[], [10, 20], [20, 30], [30, 40]].map((data, i) => ({ data, color: styles[i][0], max: 100 })));
    } finally { ctx.stroke = original; }
    return strokes;
  }, styles);
  expect(strokes).toEqual(styles.slice(1));
});

test('the white theme keeps the seek tooltip and MQTT action readable', async ({ page }) => {
  await page.goto('/panel/');
  await page.evaluate(() => {
    document.body.dataset.theme = 'white';
    const fixture = document.createElement('div');
    fixture.id = 'contrast-controls';
    fixture.innerHTML = '<div class="bar scrubbing"><span class="scrub-tip">1:23</span></div><button class="mq-go">Run</button>';
    document.body.append(fixture);
  });
  await expect(page.locator('#contrast-controls .scrub-tip')).toHaveCSS('color', 'rgb(0, 0, 0)');
  await expect(page.locator('#contrast-controls .scrub-tip')).toHaveCSS('background-color', 'rgb(255, 255, 255)');
  await expect(page.locator('#contrast-controls .mq-go')).toHaveCSS('color', 'rgb(255, 255, 255)');
});
test('white preserves wallpaper and album tint and keeps the approval command readable', async ({ page }) => {
  await page.goto('/panel/');
  await expect.poll(() => page.evaluate(() => !!localStorage.getItem('pb-demo-config'))).toBe(true);
  await page.evaluate(async () => {
    const demo = JSON.parse(localStorage.getItem('pb-demo-config'));
    demo.display = { ...demo.display, theme: 'white', artTint: true };
    demo.pages = [{ id: 'plain', title: 'Plain', widgets: [
      { id: 'note', type: 'note', x: 0, y: 0, w: 6, h: 6, options: { text: 'White' } }
    ] }];
    localStorage.setItem('pb-demo-config', JSON.stringify(demo));
    const { loadConfig, setArtColor } = await import('/panel/main.js');
    await loadConfig();
    setArtColor('48, 96, 144');

    const fixture = document.createElement('div');
    fixture.id = 'white-review';
    fixture.innerHTML = '<pre class="ap-detail">A command</pre><div class="w-command"><pre class="cmd-o">Output</pre></div><div class="dcf-msgs"><div class="dcf-mt">Message</div></div><button class="key"><span class="k-label">Shortcut</span></button><div class="obs-pill live on"><b>Live</b></div><button class="ps-btn danger">Stop</button>';
    document.body.append(fixture);
  });
  const body = page.locator('body');
  await expect(body).toHaveAttribute('data-theme', 'white');
  expect(await body.evaluate(el => getComputedStyle(el).getPropertyValue('--ambient').trim())).toBe('48, 96, 144');
  for (const selector of ['.ap-detail', '.cmd-o', '.dcf-mt', '.k-label', '.obs-pill b']) {
    await expect(page.locator('#white-review ' + selector)).toHaveCSS('color', 'rgb(0, 0, 0)');
  }
  await expect(page.locator('#white-review .danger')).toHaveCSS('color', 'rgb(163, 33, 42)');
  await page.evaluate(async () => {
    const demo = JSON.parse(localStorage.getItem('pb-demo-config'));
    demo.wallpaperRev = '1';
    localStorage.setItem('pb-demo-config', JSON.stringify(demo));
    const { loadConfig } = await import('/panel/main.js');
    await loadConfig();
  });
  await expect(page.locator('#wallpaper')).toBeVisible();
  expect(await page.locator('#wallpaper').evaluate(el => getComputedStyle(el, '::after').backgroundColor)).toBe('rgba(255, 255, 255, 0.6)');
});

test('switching themes without reload rebuilds stat and meter colours and changes the glass mesh', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, shortcuts: [], display: { theme: 'white', appearance: { style: 'glass' } },
      pages: [{ id: 'metrics', title: 'Metrics', widgets: [
        { id: 'stat', type: 'stat', x: 0, y: 0, w: 6, h: 6, options: { metric: 'cpu' } },
        { id: 'meters', type: 'meters', x: 6, y: 0, w: 6, h: 6 }
      ] }]
    }));
  });
  await page.goto('/panel/');
  const stat = page.locator('.w-stat'), meters = page.locator('.w-meters');
  const metricColor = locator => locator.evaluate(el => el.style.getPropertyValue('--c').trim());
  await expect.poll(() => metricColor(stat)).toBe('#0f7067');
  expect(await metricColor(meters)).toBe('#6740a2');
  const mesh = () => page.locator('.page.has-glass').evaluate(el => getComputedStyle(el, '::before').backgroundColor);
  expect(await mesh()).toBe('rgb(255, 255, 255)');

  await page.evaluate(async () => {
    const demo = JSON.parse(localStorage.getItem('pb-demo-config'));
    demo.display.theme = 'default';
    localStorage.setItem('pb-demo-config', JSON.stringify(demo));
    const { loadConfig } = await import('/panel/main.js');
    await loadConfig();
  });
  await expect.poll(() => metricColor(stat)).toBe('#2dd4bf');
  expect(await metricColor(meters)).toBe('#a78bfa');
  expect(await mesh()).toBe('rgb(7, 10, 20)');
});

test('the white theme keeps status foregrounds distinguishable', async ({ page }) => {
  await page.goto('/panel/');
  const actual = await page.evaluate(() => {
    document.body.dataset.theme = 'white';
    const fixture = document.createElement('div');
    fixture.innerHTML = '<div class="gh-pr"><span class="ci SUCCESS">Pass</span><span class="ci FAILURE">Fail</span><span class="ci PENDING">Pending</span></div><div class="sess waiting"><span class="ds">Waiting</span></div><div class="sess busy"><span class="ds">Busy</span></div><span class="q-pace fast">Fast</span><span class="q-pace over">Over</span><span class="q-pace calm">Calm</span><span class="ap-btn always">Always allow</span><span class="pv" style="--c: #a3212a">Pushed failure</span>';
    document.body.append(fixture);
    return [...fixture.querySelectorAll('span')].map(el => getComputedStyle(el).color);
  });
  const ok = 'rgb(23, 97, 58)', error = 'rgb(163, 33, 42)', warning = 'rgb(130, 83, 6)';
  expect(actual).toEqual([ok, error, warning, error, warning, warning, error, ok, ok, error]);
});

test('date, weather and widget headings have readable contrast in the demo templates', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(async () => {
    const ids = ['home', 'world', 'planner', 'automation', 'development-deck', 'ambient'];
    const templates = await fetch('/templates.json').then(response => response.json());
    const pages = templates.filter(template => ids.includes(template.id)).map(template => ({
      ...template, widgets: template.widgets.map((widget, index) => ({ ...widget, id: String(index) }))
    }));
    localStorage.setItem('pb-demo-config', JSON.stringify({
      pages, shortcuts: [], night: { enabled: false }, display: { theme: 'white' }
    }));
  });
  await page.goto('/panel/');
  await expect(page.locator('.page')).toHaveCount(6);
  await expect(page.locator('.w-batteries .w-title')).toHaveCount(1);
  const unreadable = await page.locator('.date, .fc-r, .w-agenda .w-title, .w-batteries .w-title, .w-docker .w-title, .w-sun .w-title')
    .evaluateAll(elements => elements.filter(el => {
      const channels = getComputedStyle(el).color.match(/[\d.]+/g).slice(0, 3).map(Number);
      const luminance = channels.map(value => value / 255)
        .map(value => value <= .04045 ? value / 12.92 : ((value + .055) / 1.055) ** 2.4)
        .reduce((sum, value, index) => sum + value * [.2126, .7152, .0722][index], 0);
      return 1.05 / (luminance + .05) < 4.5;
    }).map(el => el.className));
  expect(unreadable).toEqual([]);
});

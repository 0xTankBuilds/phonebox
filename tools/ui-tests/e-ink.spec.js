const { test, expect } = require('@playwright/test');

test('e-ink mode works with a dark theme, holds status dots steady and refreshes fast widgets every five seconds', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).not.toHaveCount(0);
  await page.clock.pauseAt(new Date('2026-01-01T12:01:00Z'));
  await page.evaluate(async () => {
    const demo = JSON.parse(localStorage.getItem('pb-demo-config'));
    demo.display = { ...demo.display, theme: 'graphite', eInk: true };
    demo.night = { enabled: false };
    demo.pages = [{ id: 'stopwatch', widgets: [{ id: 'watch', type: 'stopwatch', x: 0, y: 0, w: 6, h: 6 }] }];
    localStorage.setItem('pb-demo-config', JSON.stringify(demo));
    const { loadConfig } = await import('/panel/main.js');
    await loadConfig();

    const fixture = document.createElement('div');
    fixture.id = 'e-ink-status';
    fixture.style.cssText = 'position:fixed;top:0;left:0;pointer-events:none;text-shadow:0 0 2px black';
    fixture.innerHTML = '<span class="cmd-o big">42</span><div class="sess busy"><span class="st"></span></div><div class="sess idle"><span class="st"></span></div>';
    document.body.append(fixture);
  });
  const body = page.locator('body');
  await expect(body).toHaveAttribute('data-theme', 'graphite');
  await expect(body).toHaveClass(/\be-ink\b/);
  await expect(page.locator('#e-ink-status')).toHaveCSS('text-shadow', 'none');
  const busy = page.locator('#e-ink-status .busy .st');
  const idle = page.locator('#e-ink-status .idle .st');
  await expect(busy).toHaveCSS('background-color', 'rgb(245, 158, 11)');
  await expect(idle).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)');
  await expect(idle).toHaveCSS('border-top-style', 'solid');
  await expect(page.locator('#pager')).toHaveCSS('transition-property', 'none');

  await expect(page.locator('#e-ink-status .cmd-o.big')).toHaveCSS('font-weight', '400');
  const value = page.locator('.sw-t');
  await expect(value).toHaveCSS('font-weight', '400');
  await value.locator('..').getByRole('button', { name: 'Start', exact: true }).click();
  const initialValue = await value.textContent();
  await page.clock.runFor(4999);
  await expect(value).toHaveText(initialValue);
  await expect(page.locator('html')).not.toHaveClass(/\bbeat-\d\b/);
  await page.clock.runFor(1);
  await expect(value).not.toHaveText(initialValue);
  await expect(busy).toHaveCSS('opacity', '1');
});

test('a nonadjacent automatic page switch never blanks the e-ink panel', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, shortcuts: [], rules: [],
      display: { eInk: true, minDwellSec: 0, touchGraceSec: 0 },
      pages: ['first', 'second', 'third'].map(id => ({
        id, title: id, widgets: [{ id: 'clock', type: 'clock', x: 0, y: 0, w: 6, h: 6 }]
      }))
    }));
  });
  await page.goto('/panel/');
  await expect(page.locator('body')).toHaveClass(/e-ink/);
  const state = await page.evaluate(async () => {
    const panel = await import('/panel/main.js');
    panel.requestPage({ page: 'third', countdown: 0 });
    panel.pump();
    return { current: panel.curPage, fading: document.getElementById('pager').classList.contains('fade') };
  });
  expect(state).toEqual({ current: 2, fading: false });
});

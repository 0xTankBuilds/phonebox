const { test, expect } = require('@playwright/test');

// The Swap metric (Linux and macOS agents report swapUsedGb / swapTotalGb): a metric tile, a gauge and a chart series
// read it like RAM. The demo reports 8 GB of swap.
async function show(page, widget) {
  await page.goto('/panel/style.css');
  await page.evaluate((widget) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'metrics', title: 'Metrics', widgets: [{ id: 'w', x: 0, y: 0, w: 6, h: 4, ...widget }] }] }));
  }, widget);
  await page.goto('/panel/');
}

test('the metric tile shows swap in use, as a percentage and as used of total', async ({ page }) => {
  await show(page, { type: 'stat', options: { metric: 'swap' } });
  await expect(page.locator('.t-label')).toHaveText(/^SWAP \(\d+%\)$/);
  await expect(page.getByText(/\/ 8(\.0)? GB/)).toBeVisible();
});

test('the gauge names the metric', async ({ page }) => {
  await show(page, { type: 'gauge', options: { metric: 'swap' } });
  await expect(page.locator('.g-label')).toHaveText('SWAP');
});

test('the chart offers swap as a series', async ({ page }) => {
  await page.goto('/panel/');
  const series = await page.evaluate(async () => {
    const { METRICS, hist } = await import('/panel/main.js');
    return { name: METRICS.swap?.name, label: METRICS.swap?.label, history: Array.isArray(hist.swap) };
  });
  expect(series).toEqual({ name: 'Swap', label: 'SWAP', history: true });
});

test('a small swap keeps its hundredths, and a missing one adds no chart samples', async ({ page }) => {
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
  const result = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const small = { pc: { swapUsedGb: 0.01, swapTotalGb: 0.03 } };
    const labels = { fmt: m.METRICS.swap.fmt(m.METRICS.swap.val(small)), sub: m.METRICS.swap.sub(small) };
    let ts = 9000000000000;
    const state = (pc) => ({ ts: ts++, host: 'test', evSeq: 0, pc: { ramUsedGb: 1, ramTotalGb: 2, ...pc } });
    m.applyState(state({ swapUsedGb: 0.5, swapTotalGb: 1 }));
    const measured = m.hist.swap.length;
    m.applyState(state({ swapUsedGb: null, swapTotalGb: null })); // Windows, or no swap: not a measured 0
    m.applyState(state({}));
    return { ...labels, measured, missing: m.hist.swap.length };
  });
  expect(result).toEqual({ fmt: '0.01', sub: '0.01 / 0.03 GB', measured: result.measured, missing: 0 });
  expect(result.measured).toBeGreaterThan(0);
});

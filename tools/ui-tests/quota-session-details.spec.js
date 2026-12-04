const { test, expect } = require('@playwright/test');

// The Codex card lists its latest local session (model, tokens, context window) under the rings. The widget option
// sessionDetails: false hides that block and keeps the limits; a layout without the option still shows it.
const NOW = Date.now();
const quotas = {
  providers: [{
    id: 'codex', name: 'Codex', plan: 'Plus', updatedAt: NOW, extra: '', error: null, source: 'local',
    codex: { model: 'Demo coding model', effort: 'high', totalTokens: 187000, totalInput: 150000, totalOutput: 37000,
      totalCached: 90000, totalReasoning: 12000, lastInput: 42000, contextWindow: 256000 },
    limits: [
      { label: '5-hour', percent: 27, resetsAt: NOW + 2 * 3600_000 },
      { label: 'Weekly', percent: 19, resetsAt: NOW + 5 * 86400_000 },
    ],
  }],
};

async function load(page, options) {
  await page.setViewportSize({ width: 780, height: 360 });
  await page.goto('/panel/style.css');
  await page.evaluate((o) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'q', title: 'Quotas', widgets: [{ id: 'q1', type: 'quotas', x: 0, y: 0, w: 12, h: 6, options: o }] }] }));
  }, options);
  await page.goto('/panel/');
  await expect(page.locator('.w-quotas')).toHaveCount(1);
  await page.evaluate(async (q) => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas = q;
    emit('quotas');
  }, quotas);
  await expect(page.locator('.q-dial')).toHaveCount(2);
}

test('the Codex card shows its latest local session by default', async ({ page }) => {
  await load(page, { providers: ['codex'] });
  await expect(page.locator('.q-details')).toHaveCount(1);
  await expect(page.locator('.q-details')).toContainText('Demo coding model');
});

test('sessionDetails: false hides the latest local session and keeps the limits', async ({ page }) => {
  await load(page, { providers: ['codex'], sessionDetails: false });
  await expect(page.locator('.q-details')).toHaveCount(0);
  await expect(page.locator('.q-label')).toHaveText(['5-hour', 'Weekly']);
});

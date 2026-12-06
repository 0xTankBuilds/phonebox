// Mistral Vibe quotas are on by default: the shared list includes Vibe unless it is unticked, and a widget shows the
// Vibe card only when Vibe is among its providers.
const { test, expect } = require('@playwright/test');

const NOW = Date.now();
const QUOTAS = {
  providers: [
    { id: 'claude', name: 'Claude', plan: 'Max', updatedAt: NOW, limits: [{ label: '5 hour', percent: 40, resetsAt: NOW + 3600_000 }] },
    { id: 'vibe', name: 'Mistral Vibe', plan: 'Pro', updatedAt: NOW, extra: null,
      limits: [{ label: 'Monthly budget', percent: 65.5, resetsAt: NOW + 25 * 86400_000, windowSec: 2592000 }] },
  ],
};

/** A panel with one AI quotas widget and the given shared list (`undefined` = no codexBar key at all). */
async function panel(page, options, shared) {
  await page.goto('/panel/style.css');
  await page.evaluate(({ options, shared }) => {
    localStorage.clear();
    const cfg = { night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'p', title: 'P', widgets: [{ id: 'w', x: 0, y: 0, w: 12, h: 6, type: 'quotas', options: { rotate: false, pageSize: 0, ...options } }] }] };
    if (shared !== undefined) cfg.codexBar = { providers: shared, rotate: false, pageSize: 0, rotateInterval: 8 };
    localStorage.setItem('pb-demo-config', JSON.stringify(cfg));
  }, { options, shared });
  await page.goto('/panel/');
  await expect(page.locator('.w-quotas')).toHaveCount(1);
  await page.evaluate(async (q) => {
    const { D, emit } = await import('/panel/main.js');
    D.quotas = q;
    emit('quotas');
  }, QUOTAS);
}

const cards = (page) => page.locator('.w-quotas .q-card:not(.q-overview-card) .q-name');

test('with the default shared list the Vibe card appears', async ({ page }) => {
  await panel(page, {}, undefined);
  await expect(cards(page)).toHaveText(['Claude', 'Mistral Vibe']);
});

test('a widget that picks Vibe shows its card', async ({ page }) => {
  await panel(page, { providers: ['vibe'] }, ['claude']);
  await expect(cards(page)).toHaveText(['Mistral Vibe']);
});

test('unticking Vibe in the shared list hides its card', async ({ page }) => {
  await panel(page, {}, ['claude']);
  await expect(cards(page)).toHaveText(['Claude']);
});

test('the Vibe quota card shows the plan and percentage', async ({ page }) => {
  await panel(page, { providers: ['vibe'] }, ['claude']);
  const plan = page.locator('.w-quotas .q-card:not(.q-overview-card) .q-plan');
  await expect(plan).toHaveText('Pro');
  const pct = page.locator('.w-quotas .q-card:not(.q-overview-card) .q-pct');
  await expect(pct).toHaveText('66%');
});

test('Settings: Vibe is ticked by default, and unticking it removes it from the shared list', async ({ page }) => {
  await page.goto('/settings/');
  await page.waitForFunction(() => typeof cfg === 'object' && cfg && typeof bindCodexBar === 'function');
  await page.evaluate(() => { cfg.codexBar = { providers: ['claude', 'codex', 'antigravity', 'grok', 'vibe'], rotate: true, pageSize: 2, rotateInterval: 8 }; bindCodexBar(); });
  const vibe = page.locator('#cb_vibe');
  await expect(vibe).toBeChecked();
  // the AI quotas section may be folded away: untick the box the way a click does, without scrolling to it
  await vibe.evaluate((el) => { el.checked = false; el.dispatchEvent(new Event('change')); });
  expect(await page.evaluate(() => cfg.codexBar.providers)).toEqual(['claude', 'codex', 'antigravity', 'grok']);
});

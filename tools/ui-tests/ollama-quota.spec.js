// Ollama quotas are off by default: the shared list leaves Ollama out until it is ticked, and a widget shows the
// Ollama card only when Ollama is among its providers.
const { test, expect } = require('@playwright/test');

const NOW = Date.now();
const QUOTAS = {
  providers: [
    { id: 'claude', name: 'Claude', plan: 'Max', updatedAt: NOW, limits: [{ label: '5 hour', percent: 40, resetsAt: NOW + 3600_000 }] },
    { id: 'ollama', name: 'Ollama', plan: '$14.50 left', updatedAt: NOW, extra: 'Purchased $25.00',
      limits: [{ label: 'Monthly', percent: 27.5, resetsAt: NOW + 18 * 86400_000, windowSec: 2592000 }] },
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

test('with the default shared list the Ollama card stays hidden', async ({ page }) => {
  await panel(page, {}, undefined);
  await expect(cards(page)).toHaveText(['Claude']);
});

test('a widget that picks Ollama shows its card', async ({ page }) => {
  await panel(page, { providers: ['ollama'] }, ['claude']);
  await expect(cards(page)).toHaveText(['Ollama']);
});

test('ticking Ollama in the shared list shows its card', async ({ page }) => {
  await panel(page, {}, ['claude', 'ollama']);
  await expect(cards(page)).toHaveText(['Claude', 'Ollama']);
});

test('the dollars left in the Ollama subtitle follow the panel language', async ({ page }) => {
  await panel(page, { providers: ['ollama'] }, ['claude']);
  const plan = page.locator('.w-quotas .q-card:not(.q-overview-card) .q-plan');
  await expect(plan).toHaveText('$14.50 left');
  expect(await page.evaluate(async () => {
    const { quotaText } = await import('/panel/main.js');
    window.PhoneBoxI18n.setLang('fr');
    return [quotaText('$14.50 left'), quotaText('Purchased $25.00'), quotaText('Max')];
  })).toEqual(['$14.50 restants', 'Acheté $25.00', 'Max']);
});

test('Settings: Ollama is unticked by default, and ticking it adds it to the shared list', async ({ page }) => {
  await page.goto('/settings/');
  await page.waitForFunction(() => typeof cfg === 'object' && cfg && typeof bindCodexBar === 'function');
  await page.evaluate(() => { cfg.codexBar = { providers: ['claude', 'codex', 'antigravity', 'grok'], rotate: true, pageSize: 2, rotateInterval: 8 }; bindCodexBar(); });
  const ollama = page.locator('#cb_ollama');
  await expect(ollama).not.toBeChecked();
  // the AI quotas section may be folded away: tick the box the way a click does, without scrolling to it
  await ollama.evaluate((el) => { el.checked = true; el.dispatchEvent(new Event('change')); });
  expect(await page.evaluate(() => cfg.codexBar.providers)).toEqual(['claude', 'codex', 'antigravity', 'grok', 'ollama']);
});

test('Settings: the Ollama API key is write-only, as the Slack token', async ({ page }) => {
  await page.goto('/settings/');
  await page.waitForFunction(() => typeof cfg === 'object' && cfg && typeof renderOllamaKey === 'function');
  const key = page.locator('#ollamaKey'), remove = page.locator('#ollamaKeyRemove');

  // nothing saved: an empty field and no Remove button
  await page.evaluate(() => { cfg.ollama = {}; renderOllamaKey(); });
  await expect(key).toHaveValue('');
  await expect(remove).toBeHidden();
  // a typed key goes into the save; emptied again, nothing is sent
  await key.evaluate((el) => { el.value = 'typed-key'; el.dispatchEvent(new Event('input')); });
  expect(await page.evaluate(() => cfg.ollama.apiKey)).toBe('typed-key');
  await key.evaluate((el) => { el.value = ''; el.dispatchEvent(new Event('input')); });
  expect(await page.evaluate(() => 'apiKey' in cfg.ollama)).toBe(false);

  // a saved key: only "apiKeySet" comes back, shown as dots, and Remove sends an empty key
  await page.evaluate(() => { cfg.ollama = { apiKeySet: true }; renderOllamaKey(); });
  await expect(key).toHaveValue('');
  await expect(key).toHaveAttribute('placeholder', '••••••••');
  await remove.evaluate((el) => el.click());
  expect(await page.evaluate(() => cfg.ollama.apiKey)).toBe('');
  await expect(remove).toBeHidden();
  // a new key typed, the form redrawn by something else (Remove shows again), then emptied: still removed
  await key.evaluate((el) => { el.value = 'other'; el.dispatchEvent(new Event('input')); });
  await page.evaluate(() => renderOllamaKey());
  expect(await remove.evaluate((el) => el.hidden)).toBe(false);
  await key.evaluate((el) => { el.value = ''; el.dispatchEvent(new Event('input')); });
  expect(await page.evaluate(() => cfg.ollama.apiKey)).toBe('');
  expect(await page.evaluate(() => JSON.stringify(cfg.ollama))).not.toContain('removing');
});

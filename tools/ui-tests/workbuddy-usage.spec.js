const { test, expect } = require('@playwright/test');

// The WorkBuddy usage card in a chat's details panel (#1219): today's and this month's tokens, credit and calls, and the
// busiest models, from workbuddy.usage in the agent's "work" frame. With no usage block (the switch off, or an older
// agent) there is no card at all, not an empty one.
async function load(page, language = 'en') {
  await page.goto('/panel/');
  await page.evaluate((lang) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: lang },
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 's', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }] }],
    }));
  }, language);
  await page.reload();
}

// Through the app's own applyWork, as a live "work" frame arrives: it advances the work epoch, so a loadWork that was
// already in flight when the frame was injected is dropped instead of overwriting it on its return.
const setWork = (page, usage) => page.evaluate(async (usage) => {
  const { applyWork, agentClock } = await import('/panel/main.js');
  window.onAppPause(true);
  const now = agentClock();
  applyWork({
    sessions: [{ id: 'workbuddy:plan', tool: 'workbuddy', name: 'plan', project: 'plan', status: 'busy', waitingFor: null,
      since: now - 60_000, startedAt: now - 120_000, heartbeat: now - 5_000, recent: true, outcome: null, pid: 100 }],
    github: { user: null, notifications: 0, reviewRequests: [], myPrs: [], error: null },
    workbuddy: { installed: true, approvals: false, sessions: true, ...(usage === undefined ? {} : { usage }) },
  });
}, usage);

const usage = {
  today: { calls: 876, tokens: 100371128, credit: 2.5 },
  month: { calls: 12854, tokens: 1204823119, credit: 28.4 },
  models: [
    { name: 'glm-5.3-flash', calls: 22793, tokens: 3555574468, credit: 1.67 },
    { name: 'claude-sonnet-4-5', calls: 6102, tokens: 402118773, credit: 12.4 },
    { name: 'gpt-5.2-codex', calls: 3811, tokens: 187330412, credit: 9.9 }],
};

test('the card shows today, this month and the busiest models with their units', async ({ page }) => {
  await load(page);
  await setWork(page, usage);
  await page.locator('button.sess').click();
  const card = page.locator('.wb-usage');
  await expect(card).toBeVisible();
  await expect(card.locator('.conv-h').first()).toHaveText('WorkBuddy usage');
  const rows = card.locator('.wb-check-row');
  await expect(rows).toHaveCount(5);
  await expect(rows.nth(0).locator('span')).toHaveText('Today');
  // compact token totals in the panel locale's own short form (English as the panel speaks it is en-GB: "100.4m", "1.2bn")
  await expect(rows.nth(0).locator('strong')).toHaveText(/^100\.4m tokens · 2\.50 credits · 876 calls$/i);
  await expect(rows.nth(1).locator('span')).toHaveText('This month');
  await expect(rows.nth(1).locator('strong')).toHaveText(/^1\.2(b|bn) tokens · 28\.40 credits · 12,854 calls$/i);
  // the per-model totals in the file are not split by period, and the heading says so
  await expect(card.locator('.conv-h').nth(1)).toHaveText('Busiest models, all time');
  await expect(rows.nth(2).locator('span')).toHaveText('glm-5.3-flash');
  await expect(rows.nth(2).locator('strong')).toHaveText(/^3\.6(b|bn) tokens · 1\.67 credits$/i);
});

test('with no usage block there is no card, and it appears with the first frame that carries one', async ({ page }) => {
  await load(page);
  await setWork(page, undefined);
  await page.locator('button.sess').click();
  await expect(page.locator('.session-panel')).toBeVisible();
  const card = page.locator('.wb-usage');
  await expect(card).toBeHidden();
  await expect(card.locator('*')).toHaveCount(0);
  // the WorkBuddy check above it keeps its own three rows
  await expect(page.locator('.wb-check-row')).toHaveCount(3);

  // a null block (the agent's answer with the switch off) is the same
  await setWork(page, null);
  await expect(card).toBeHidden();

  // the switch turned on while the panel is open: the next frame brings the card
  await setWork(page, usage);
  await expect(card).toBeVisible();
  await expect(card.locator('.wb-check-row')).toHaveCount(5);
});

test('labels and numbers follow the panel language', async ({ page }) => {
  await load(page, 'de');
  await setWork(page, usage);
  await page.locator('button.sess').click();
  const card = page.locator('.wb-usage');
  await expect(card.locator('.conv-h').first()).toHaveText('WorkBuddy-Nutzung');
  const rows = card.locator('.wb-check-row');
  await expect(rows.nth(0).locator('span')).toHaveText('Heute');
  await expect(rows.nth(1).locator('span')).toHaveText('Diesen Monat');
  // German groups with a dot and writes decimals with a comma
  await expect(rows.nth(0).locator('strong')).toContainText('2,50 Credits');
  await expect(rows.nth(1).locator('strong')).toContainText('12.854 Aufrufe');
});

test('a narrow screen wraps a long model name instead of overflowing', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await load(page);
  const long = 'a-very-long-custom-model-name-for-testing'.slice(0, 40) + '…';
  await setWork(page, { ...usage, models: [{ name: long, calls: 1, tokens: 123456789012, credit: 12345.67 }] });
  await page.locator('button.sess').click();
  const panel = page.locator('.session-panel');
  const card = page.locator('.wb-usage');
  await expect(card).toBeVisible();
  const box = await panel.boundingBox();
  const fits = await card.evaluate((el) => [...el.querySelectorAll('.wb-check-row > *')].map((c) => c.getBoundingClientRect().right));
  for (const right of fits) expect(right).toBeLessThanOrEqual(box.x + box.width + 0.5);
  expect(await panel.evaluate((el) => el.scrollWidth <= el.clientWidth)).toBe(true);
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true);
});

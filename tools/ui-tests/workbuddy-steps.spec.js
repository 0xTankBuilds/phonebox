const { test, expect } = require('@playwright/test');

// The per-step checklist a WorkBuddy chat writes (#1140): the row draws it only as the agent's progressDetail says,
// under the meta line, and with it off the row is what it was before (the count and the running step).
async function show(page, detail, steps) {
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 's', type: 'sessions', x: 0, y: 0, w: 8, h: 6, options: {} }] }],
    }));
  });
  await page.reload();
  await page.evaluate(async ({ detail, steps }) => {
    const { D, emit, agentClock } = await import('/panel/main.js');
    window.onAppPause(true);
    const now = agentClock();
    D.work = {
      sessions: [{ id: 'workbuddy:plan', tool: 'workbuddy', name: 'plan', project: 'plan', status: 'busy', waitingFor: null,
        since: now - 60_000, startedAt: now - 120_000, heartbeat: now - 5_000, recent: true, outcome: null, pid: 100 }],
      github: { user: null, notifications: 0, reviewRequests: [], myPrs: [], error: null },
      workbuddy: { installed: true, approvals: false, sessions: true, progressDetail: detail },
      progress: { 'workbuddy:plan': { done: 1, total: 3, current: 'Sum the quarter', steps } },
    };
    emit('work');
  }, { detail, steps });
}

const named = [
  { subject: 'Read the spreadsheet', status: 'completed' },
  { subject: 'Sum the quarter', status: 'in_progress' },
  { subject: 'Write the summary', status: 'pending' },
];

test('off: the count and the running step, and no step list on the row', async ({ page }) => {
  await show(page, 'off', []);
  await expect(page.locator('button.sess .sess-meta')).toContainText('1/3 steps · Sum the quarter');
  await expect(page.locator('button.sess .sess-steps')).toHaveCount(0);
});

test('compact: a segment per step in its state, under the meta line, and the running step still named', async ({ page }) => {
  // without the names switch the agent sends the states only
  await show(page, 'compact', named.map((s) => ({ subject: null, status: s.status })));
  const row = page.locator('button.sess');
  await expect(row.locator('.sess-main .sess-steps-bar .step-seg')).toHaveCount(3);
  await expect(row.locator('.step-seg.completed')).toHaveCount(1);
  await expect(row.locator('.step-seg.in_progress')).toHaveCount(1);
  await expect(row.locator('.sess-meta')).toContainText('Sum the quarter');
  // under the meta line, across the name's column, not squeezed beside it
  const meta = await row.locator('.sess-meta').boundingBox();
  const bar = await row.locator('.sess-steps-bar').boundingBox();
  expect(bar.y).toBeGreaterThanOrEqual(meta.y + meta.height - 1);
  expect(bar.width).toBeGreaterThan(meta.width * 0.8);
});

test('full: every step with its state and name under the meta line', async ({ page }) => {
  await show(page, 'full', named);
  const row = page.locator('button.sess');
  await expect(row.locator('.sess-main .sess-steps-list .sess-step')).toHaveCount(3);
  await expect(row.locator('.sess-step.completed .sess-step-subject')).toHaveText('Read the spreadsheet');
  await expect(row.locator('.sess-step.pending .sess-step-subject')).toHaveText('Write the summary');
  const meta = await row.locator('.sess-meta').boundingBox();
  const list = await row.locator('.sess-steps-list').boundingBox();
  expect(list.y).toBeGreaterThanOrEqual(meta.y + meta.height - 1);
});

test('full: the running step is named on the meta line only when the list sent does not hold it', async ({ page }) => {
  await show(page, 'full', named);
  await expect(page.locator('button.sess .sess-meta')).not.toContainText('Sum the quarter');
  // past the 50 steps sent, the running one is not in the list: the meta line names it
  await show(page, 'full', [named[0], named[2]]);
  await expect(page.locator('button.sess .sess-meta')).toContainText('Sum the quarter');
});

test('an older agent that sends no progressDetail reads as off', async ({ page }) => {
  await show(page, undefined, named);
  await expect(page.locator('button.sess .sess-steps')).toHaveCount(0);
  await expect(page.locator('button.sess .sess-meta')).toContainText('Sum the quarter');
});

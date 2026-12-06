// WorkBuddy's Allow always (#1220): the third button only while Settings › General › WorkBuddy › Allow always is on,
// and the settings page's list of what was remembered, with Forget and Forget all. The web demo answers like the agent
// (ClaudeHook.DecideAsync, WorkBuddyAlways.ForSettings).
const { test, expect } = require('@playwright/test');

const CARD = { source: 'WorkBuddy', project: 'phonebox-dev', cwd: '/Users/me/work/phonebox-dev', tool: 'Read a file',
  detail: 'src/config/quota.json', description: '', always: true };

async function setAlwaysAllow(page, on) {
  await page.evaluate(async (value) => {
    const cfg = await (await fetch('/api/settings')).json();
    cfg.workBuddy = { ...(cfg.workBuddy || {}), alwaysAllow: value, alwaysCountdownSec: 0 };
    await fetch('/api/settings', { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(cfg) });
  }, on);
}

test('a WorkBuddy card offers Always allow only while the switch is on', async ({ page }) => {
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
  const prompt = page.locator('#approval');
  const always = prompt.locator('#apAlways');

  // off by default: two buttons
  await page.evaluate((card) => window.PhoneBoxDemo.ask(card), CARD);
  await expect(prompt).toBeVisible();
  await expect(page.locator('#apSource')).toHaveText('WorkBuddy');
  await expect(prompt.getByRole('button', { name: 'Allow', exact: true })).toBeVisible();
  await expect(always).toBeHidden();
  await prompt.getByRole('button', { name: 'Deny' }).click();
  await expect(prompt).toBeHidden();

  // on: the third button, also for WorkBuddy's read-only request only
  await setAlwaysAllow(page, true);
  await page.evaluate((card) => window.PhoneBoxDemo.ask(card), CARD);
  await expect(prompt).toBeVisible();
  await expect(always).toBeVisible();
  await expect(always).toHaveText('Always allow');
  await prompt.getByRole('button', { name: 'Deny' }).click();
  await expect(prompt).toBeHidden();

  // a high-risk request never gets it, switch or not
  await page.evaluate((card) => window.PhoneBoxDemo.ask({ ...card, tool: 'Write a file', highRisk: true }), CARD);
  await expect(prompt).toBeVisible();
  await expect(always).toBeHidden();
});

test('the settings page lists what Allow always remembered, with Forget and Forget all', async ({ page }) => {
  await page.goto('/settings/#general');
  await expect(page.locator('#workbuddyHookBtn')).toBeVisible();
  // the switch starts off, and the list is shown anyway so it can be cleared
  await expect(page.locator('[data-bind="workBuddy.alwaysAllow"]')).not.toBeChecked();
  const rows = page.locator('#workBuddyAlwaysList .wb-always');
  await expect(rows).toHaveCount(2);
  await expect(rows.first()).toContainText('phonebox-dev');
  await expect(rows.first()).toContainText('Read');
  await expect(page.locator('#workBuddyAlwaysNone')).toBeHidden();

  // Forget: that row only
  await rows.first().getByRole('button', { name: 'Forget', exact: true }).click();
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText('blog-engine');

  // Forget all: nothing left, and the button goes away
  await page.locator('#workBuddyAlwaysClear').click();
  await expect(rows).toHaveCount(0);
  await expect(page.locator('#workBuddyAlwaysNone')).toBeVisible();
  await expect(page.locator('#workBuddyAlwaysClear')).toBeHidden();
  // and it stays forgotten
  await page.reload();
  await expect(page.locator('#workBuddyAlwaysNone')).toBeVisible();
  await expect(rows).toHaveCount(0);
});

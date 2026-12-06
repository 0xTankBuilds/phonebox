const { test, expect } = require('@playwright/test');

test('WorkBuddy session and phone approval sharing are off by default', async ({ page }) => {
  await page.goto('/settings/#general');
  await expect(page.locator('#workbuddyHookBtn')).toBeVisible();
  await expect(page.locator('#workbuddyHookState')).toHaveText('Not installed');
  await expect(page.locator('[data-bind="workBuddy.sessions"]')).not.toBeChecked();
  await expect(page.locator('[data-bind="workBuddy.phoneApprovals"]')).not.toBeChecked();
});

test('the usage switch sits with the WorkBuddy options, off by default and translated', async ({ page }) => {
  await page.goto('/settings/#general');
  const usage = page.locator('[data-bind="workBuddy.showUsage"]');
  await expect(usage).toBeVisible();
  await expect(usage).not.toBeChecked();
  const label = page.locator('[data-i18n="s.workbuddy.showUsage"]');
  await expect(label).toHaveText('Show token and credit totals in the session details (today, this month, busiest models)');
  // every language carries its own label, never the English one
  const { langs, missing } = await page.evaluate(() => {
    const I = window.PhoneBoxI18n;
    const en = I.STRINGS.en['s.workbuddy.showUsage'];
    const langs = Object.keys(I.STRINGS).length;
    const missing = Object.entries(I.STRINGS).filter(([lang, s]) => lang !== 'en' && (!s['s.workbuddy.showUsage'] || s['s.workbuddy.showUsage'] === en)).map(([lang]) => lang);
    return { langs, missing };
  });
  expect(langs).toBeGreaterThanOrEqual(24);
  expect(missing).toEqual([]);
});

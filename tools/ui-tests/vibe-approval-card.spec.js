// A Mistral Vibe approval card arrives as kind "question" with the callback's own choices
// (#1314): a high-risk choice (approve / approve_for_session / approve_permanently) needs the
// same second tap as Allow before it is posted; deny / cancel_turn and an ordinary question's
// answers go on the first tap.
const { test, expect } = require('@playwright/test');

const VIBE_APPROVAL = { source: 'Mistral Vibe', kind: 'question', tool: 'bash', highRisk: true,
  options: [
    { value: 'approve', label: 'approve' },
    { value: 'approve_for_session', label: 'approve_for_session' },
    { value: 'approve_permanently', label: 'approve_permanently' },
    { value: 'deny', label: 'deny' },
    { value: 'cancel_turn', label: 'cancel_turn' },
  ] };

async function pendingCount(page) {
  return (await (await page.evaluate(() => fetch('/api/approvals').then((r) => r.json()))).items).length;
}

test('a high-risk Vibe approval choice needs a second tap, deny stays immediate', async ({ page }) => {
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
  const prompt = page.locator('#approval');

  await page.evaluate((card) => window.PhoneBoxDemo.ask(card), VIBE_APPROVAL);
  await expect(prompt).toBeVisible();
  await expect(page.locator('#apRisk')).toBeVisible(); // the high-risk badge
  await expect(prompt.getByRole('button', { name: 'Allow' })).toBeHidden(); // a question card has no Allow

  // the first tap on approve_permanently only arms the choice: the card stays, nothing is posted
  // (the armed button's label becomes the confirm text, so the locator is positional, not by name)
  const permanent = prompt.locator('.ap-opt').nth(2);
  await expect(permanent).toContainText('approve_permanently');
  await permanent.click();
  await expect(prompt).toBeVisible();
  await expect(permanent).toContainText('Tap again to confirm');
  await expect(await pendingCount(page)).toBe(1);

  // after the pause, the second tap posts the answer
  await page.waitForTimeout(500);
  await permanent.click();
  await expect(prompt).toBeHidden();
  await expect(await pendingCount(page)).toBe(0);

  // deny is never held back: one tap posts it
  await page.evaluate((card) => window.PhoneBoxDemo.ask(card), VIBE_APPROVAL);
  await expect(prompt).toBeVisible();
  await prompt.locator('.ap-opt').nth(3).click(); // deny
  await expect(prompt).toBeHidden();
  await expect(await pendingCount(page)).toBe(0);
});

test('an ordinary Vibe question answers on the first tap', async ({ page }) => {
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
  const prompt = page.locator('#approval');

  await page.evaluate(() => window.PhoneBoxDemo.ask({ source: 'Mistral Vibe', kind: 'question',
    tool: 'Vibe has a question', options: [{ value: 'yes', label: 'yes' }, { value: 'no', label: 'no' }] }));
  await expect(prompt).toBeVisible();

  // no high-risk flag: the pick goes out on the first tap, no arm
  const yes = prompt.getByRole('button', { name: 'yes' });
  await yes.click();
  await expect(prompt).toBeHidden();
  await expect(await pendingCount(page)).toBe(0);
});

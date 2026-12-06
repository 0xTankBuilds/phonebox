const { test, expect } = require('@playwright/test');

// Reply from the phone: a finished Claude Code turn shows as a question card flagged `reply`. It keeps the text field
// and Send, adds Done (decision=skip, which ends the turn at once) and does not point to the terminal. Claude's last
// reply is only in the card when the agent put it there (Show the conversation on); otherwise it shows a plain line.
const GENERIC = 'Claude Code finished its turn. Type what it should do next, or let this card go.';
const REPLY_CARD = { kind: 'question', custom: true, reply: true, tool: 'Claude finished: reply', detail: GENERIC,
  project: 'shop', cwd: '/home/me/work/shop' };

async function open(page) {
  await page.goto('/panel/');
  await expect(page.locator('.w').first()).toBeVisible();
  // the answers the panel posts, as the agent would receive them
  await page.evaluate(() => {
    window.__posted = [];
    const real = window.fetch;
    window.fetch = (url, init) => {
      if (String(url).includes('/approvals/') && init?.method === 'POST') window.__posted.push(String(url));
      return real(url, init);
    };
  });
}
const posted = (page) => page.evaluate(() => window.__posted.map((u) => new URL(u, location.href).searchParams.toString()));

test('Send posts the typed reply and closes the card', async ({ page }) => {
  await open(page);
  await page.evaluate((c) => window.PhoneBoxDemo.ask(c), REPLY_CARD);
  const card = page.locator('#approval');
  await expect(card).toBeVisible();
  await expect(card.locator('#apTime')).toHaveText(''); // no "Answer it in the terminal" on a reply card
  await expect(card.getByRole('button', { name: 'Done' })).toBeVisible();
  await expect(card.getByRole('button', { name: 'Allow' })).toBeHidden();

  await card.locator('#apCustomText').fill('yes, and run the tests');
  await card.getByRole('button', { name: 'Send' }).click();

  await expect(card).toBeHidden();
  expect(await posted(page)).toEqual(['decision=answer&value=yes%2C+and+run+the+tests']);
});

test('Done ends the turn without a reply', async ({ page }) => {
  await open(page);
  await page.evaluate((c) => window.PhoneBoxDemo.ask(c), REPLY_CARD);
  const card = page.locator('#approval');
  await card.getByRole('button', { name: 'Done' }).click();

  await expect(card).toBeHidden();
  expect(await posted(page)).toEqual(['decision=skip']);
});

test('with Show the conversation off the card carries no reply from Claude', async ({ page }) => {
  await open(page);
  // the agent leaves Claude's last reply out of the detail unless Show the conversation is on
  await page.evaluate((c) => window.PhoneBoxDemo.ask(c), REPLY_CARD);
  await expect(page.locator('#apDetail')).toHaveText(GENERIC);

  await page.locator('#approval').getByRole('button', { name: 'Done' }).click();
  await expect(page.locator('#approval')).toBeHidden();
  await page.evaluate((c) => window.PhoneBoxDemo.ask(c), { ...REPLY_CARD, detail: 'Done. Should I also update the tests?' });
  await expect(page.locator('#apDetail')).toHaveText('Done. Should I also update the tests?');
});

test('a typed-answer question that is not a reply card keeps its old buttons', async ({ page }) => {
  await open(page);
  await page.evaluate(() => window.PhoneBoxDemo.ask({ kind: 'question', custom: true, source: 'OpenCode', tool: 'Question',
    detail: 'Which branch?', project: 'api' }));
  const card = page.locator('#approval');
  await expect(card).toBeVisible();
  await expect(card.getByRole('button', { name: 'Got it' })).toBeHidden();
  await expect(card.getByRole('button', { name: 'Done' })).toBeHidden();
  await expect(card.locator('#apTime')).toHaveText('Answer it in the terminal on your PC');
});

// #1254: a reply card has a text field but no answer buttons, so Claude's message fills the card (not the 26% kept for
// the question above a list of answers), opens in full, and the field and Done sit at the bottom.
test('a long reply fills the card, with the text field and Done below it', async ({ page }) => {
  await page.setViewportSize({ width: 1024, height: 768 });
  await open(page);
  const long = Array.from({ length: 40 }, (_, i) => `Line ${i + 1} of Claude's reply.`).join('\n');
  await page.evaluate((c) => window.PhoneBoxDemo.ask(c), { ...REPLY_CARD, detail: long });
  const card = page.locator('#approval');
  await expect(card).toBeVisible();
  await expect(card).not.toHaveClass(/with-choices/);
  await expect(page.locator('#apDetail')).toHaveText(long); // whole, not cut to six lines
  await expect(page.locator('#apDetailToggle')).toHaveText('Show less');
  const box = async (sel) => page.locator(sel).boundingBox();
  const [detail, custom, foot, inner] = [await box('#apDetail'), await box('#apCustom'), await box('.ap-foot'), await box('.ap-card')];
  expect(detail.height).toBeGreaterThan(inner.height * 0.45);
  expect(custom.y).toBeGreaterThan(detail.y + detail.height - 1);
  // nothing but the footer below the field: no empty band where the answer list would be
  expect(foot.y - (custom.y + custom.height)).toBeLessThan(40);
  expect(inner.y + inner.height - (foot.y + foot.height)).toBeLessThan(40);
});

test('a question with answer buttons still keeps the question short above them', async ({ page }) => {
  await open(page);
  await page.evaluate(() => window.PhoneBoxDemo.ask({ kind: 'question', source: 'OpenCode', tool: 'Question', detail: 'Which branch?',
    project: 'api', options: [{ label: 'main' }, { label: 'dev' }] }));
  await expect(page.locator('#approval')).toHaveClass(/with-choices/);
});

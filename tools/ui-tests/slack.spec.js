// The Slack widget against the web demo: the demo's /api/slack list, and each state from a fixture answered in front of
// the demo's own fetch mock.
const { test, expect } = require('@playwright/test');

const at = (minutesAgo) => Date.now() - minutesAgo * 60000;
const SNAPSHOT = (over) => ({ connected: true, error: null, updated: at(0.2), count: 0, capped: false, items: [], ...over });

/** Answers GET /api/slack with body, in front of the demo's own mock; fails it once window.slackFails is set. */
async function answerSlack(page, body) {
  await page.addInitScript((body) => {
    // the fallback is fixed when the wrapper is handed out: demo.js keeps the first one as its "real" fetch
    let inner = window.fetch;
    Object.defineProperty(window, 'fetch', {
      configurable: true,
      get: () => {
        const fallback = inner;
        return (input, init) => {
          const url = typeof input === 'string' ? input : input.url;
          if (!url.includes('/api/slack')) return fallback(input, init);
          if (window.slackFails) return Promise.reject(new TypeError('Failed to fetch'));
          return Promise.resolve(new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } }));
        };
      },
      set: (v) => { inner = v; },
    });
  }, body);
}

async function show(page, { answer = null, language = 'en', w = 6, h = 4, options = {} } = {}) {
  if (answer) await answerSlack(page, answer);
  await page.goto('/panel/');
  await page.evaluate(({ language, w, h, options }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language },
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 'sl', type: 'slack', x: 0, y: 0, w, h, options }] }],
    }));
  }, { language, w, h, options });
  await page.reload();
  // at night hours the panel starts on its night screen until the demo's config (night off) is read
  await expect(page.locator('body')).not.toHaveClass(/\bnight\b/);
  return page.locator('.w-slack');
}

test('the Slack widget shows the count and the newest unread items, with their text literal', async ({ page }) => {
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  const box = await show(page, { options: { text: true } });
  await expect(box.locator('.st-count')).toHaveText('4 unread');
  await expect(box.locator('.sl-row')).toHaveCount(4);
  const first = box.locator('.sl-row').first();
  await expect(first.locator('.sl-line b')).toHaveText('Ada');
  await expect(first.locator('.sl-where')).toHaveCount(0); // a direct message: the sender is the conversation
  await expect(first.locator('.sl-text')).toHaveText('Can you look at the <build> logs before the 3 pm sync?');
  await expect(box.locator('build')).toHaveCount(0);
  await expect(box.locator('.sl-row').nth(1).locator('.sl-where')).toHaveText('#releases');
  await expect(first.locator('.sl-time')).toHaveText('2m ago');
  await expect(box.locator('.st-error')).toHaveCount(0);
  await expect(box).not.toContainText('null');
  expect(errors).toEqual([]);
});

test('without "Show message text" a row has the kind, the sender with the conversation and the time, and no text line', async ({ page }) => {
  const box = await show(page); // the option is off by default, and the demo leaves the text out like the agent
  await expect(box.locator('.sl-row')).toHaveCount(4);
  await expect(box.locator('.sl-text')).toHaveCount(0);
  const second = box.locator('.sl-row').nth(1);
  await expect(second.locator('.sl-kind')).toHaveText('@');
  await expect(second.locator('.sl-line b')).toHaveText('Linus');
  await expect(second.locator('.sl-where')).toHaveText('#releases');
  await expect(second.locator('.sl-time')).toHaveText('15m ago');
  await expect(box).not.toContainText('null');
});

test('each Slack widget shows the text only with its own "Show message text" on', async ({ page }) => {
  // one answer for both: it carries the text because one widget asks for it
  await answerSlack(page, { enabled: true, snapshot: SNAPSHOT({ count: 1,
    items: [{ kind: 'dm', sender: 'Ada', conversation: 'Ada', at: at(2), text: 'private text' }] }) });
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      pages: [{ id: 'one', title: 'One', widgets: [
        { id: 'on', type: 'slack', x: 0, y: 0, w: 6, h: 4, options: { text: true } },
        { id: 'off', type: 'slack', x: 6, y: 0, w: 6, h: 4, options: {} },
      ] }],
    }));
  });
  await page.reload();
  await expect(page.locator('body')).not.toHaveClass(/\bnight\b/);
  const boxes = page.locator('.w-slack');
  await expect(boxes).toHaveCount(2);
  await expect(boxes.locator('.sl-row')).toHaveCount(2);
  await expect(boxes.locator('.sl-text')).toHaveCount(1);
  await expect(boxes.first().locator('.sl-text')).toHaveText('private text');
  await expect(boxes.nth(1).locator('.sl-text')).toHaveCount(0);
});

test('a count found at a search cap reads as a lower bound', async ({ page }) => {
  const box = await show(page, { options: { text: true }, answer: { enabled: true, snapshot: SNAPSHOT({ count: 3, capped: true,
    items: [{ kind: 'mention', sender: 'Bob', conversation: '#ops', at: at(5), text: '<img src=x onerror=alert(1)> &amp; done' }] }) } });
  await expect(box.locator('.st-count')).toHaveText('3+ unread');
  await expect(box.locator('.sl-text')).toHaveText('<img src=x onerror=alert(1)> &amp; done');
  await expect(box.locator('img')).toHaveCount(0);
});

for (const [name, answer, text] of [
  ['off', { enabled: false, snapshot: SNAPSHOT({ connected: false, updated: null }) }, 'Connect Slack in Settings › General'],
  ['connecting', { enabled: true, snapshot: SNAPSHOT({ connected: false, updated: null }) }, 'Connecting…'],
  ['an error before any list', { enabled: true, snapshot: SNAPSHOT({ connected: false, updated: null, error: 'Slack refused the token (token_revoked).' }) }, 'Slack refused the token (token_revoked).'],
  ['nothing unread', { enabled: true, snapshot: SNAPSHOT() }, 'No unread mentions or direct messages'],
]) {
  test(`the Slack widget shows ${name}`, async ({ page }) => {
    const box = await show(page, { answer });
    await expect(box.locator('.empty')).toHaveText(text);
    await expect(box.locator('.sl-row')).toHaveCount(0);
  });
}

test('a kept list says how old it is after a failed refresh', async ({ page }) => {
  const box = await show(page, { answer: { enabled: true, snapshot: SNAPSHOT({ connected: false, updated: at(12), error: 'Could not reach Slack.', count: 1,
    items: [{ kind: 'dm', sender: 'Ada', conversation: 'Ada', at: at(30), text: 'still here' }] }) } });
  await expect(box.locator('.st-error').first()).toHaveText('Slack refresh failed; last update 12m ago');
  await expect(box.locator('.st-error').nth(1)).toHaveText('Could not reach Slack.');
  await expect(box.locator('.sl-row')).toHaveCount(1);
});

test('the phone drops the message text once its last answer is over an hour old', async ({ page }) => {
  await page.clock.install();
  const box = await show(page, { options: { text: true }, answer: { enabled: true, snapshot: SNAPSHOT({ count: 1,
    items: [{ kind: 'dm', sender: 'Ada', conversation: 'Ada', at: at(2), text: 'private text' }] }) } });
  await expect(box.locator('.sl-text')).toHaveText('private text');
  await page.evaluate(() => { window.slackFails = true; });
  await page.clock.fastForward(61 * 60_000);
  await expect(box.locator('.st-error')).toContainText('Slack refresh failed');
  await expect(box.locator('.sl-row')).toHaveCount(1); // the kept list stays, without its text
  await expect(box.locator('.sl-text')).toHaveCount(0);
});

test('the Slack widget in Arabic, small', async ({ page }) => {
  const box = await show(page, { language: 'ar', w: 3, h: 2, options: { text: true } });
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
  await expect(box.locator('.st-count')).toContainText('غير مقروءة');
  await expect(box.locator('.sl-row').first().locator('.sl-text')).toHaveText('Can you look at the <build> logs before the 3 pm sync?');
  const nothing = await show(page, { language: 'ar', answer: { enabled: true, snapshot: SNAPSHOT() } });
  await expect(nothing.locator('.empty')).toHaveText('لا توجد إشارات أو رسائل مباشرة غير مقروءة');
});

for (const [language, w, h] of [['ar', 3, 2], ['en', 6, 4]]) {
  test(`the header shows the whole title next to the unread count (${language}, ${w}x${h})`, async ({ page }) => {
    const box = await show(page, { language, w, h });
    await expect(box.locator('.st-count')).toBeVisible();
    await expect(box.locator('.st-count')).toContainText('4');
    await expect(box.locator('.w-title')).toHaveText(/slack/i);
    // the title hides its overflow: a cut title is wider inside than its box
    expect(await box.locator('.w-title').evaluate((t) => t.scrollWidth <= t.clientWidth && t.clientWidth > 0)).toBe(true);
  });
}

test('a removed Slack token stays removed after typing in the field and emptying it again', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    display: { language: 'en', theme: 'default' }, pages: [], slack: { enabled: true, tokenSet: true }, // the agent's view of a stored token
  })));
  await page.goto('/settings/#general');
  await expect(page.locator('#slackTokenRemove')).toBeVisible();
  await page.locator('#slackTokenRemove').click();
  await page.locator('#slackToken').fill('x');
  await page.locator('#slackToken').fill('');
  await expect(page.locator('#save')).toBeEnabled(); // the removal is still a change to save
  await page.locator('#save').click();
  await expect.poll(() => page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config')).slack.token)).toBe('');
  await expect(page.locator('#slackScopes')).toBeHidden(); // the demo's token has only the manifest's scopes
});

test('Settings warns when the Slack token has scopes the widget does not need', async ({ page }) => {
  await answerSlack(page, { extraScopes: ['admin', 'chat:write'] }); // /api/slack/scopes, the settings page's own path
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    display: { language: 'en', theme: 'default' }, pages: [], slack: { enabled: true, tokenSet: true },
  })));
  await page.goto('/settings/#general');
  await expect(page.locator('#slackScopes')).toBeVisible();
  await expect(page.locator('#slackScopes')).toHaveText(
    'This token has scopes the widget does not need: admin, chat:write. Make the app from the manifest in docs/SLACK.md.');
});

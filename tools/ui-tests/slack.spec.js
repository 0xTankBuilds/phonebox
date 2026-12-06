// The Slack widget against the web demo: the demo's /api/slack list, and each state from a fixture answered in front of
// the demo's own fetch mock. The fixture answers GET /api/slack with "answer" until the first POST /api/slack/refresh,
// then with "after" when given; the POST gets "refresh". A test can change window.__slack while it runs: with "hold"
// set, the next request waits until the test calls window.__slack.release().
const { test, expect } = require('@playwright/test');

const at = (minutesAgo) => Date.now() - minutesAgo * 60000;
const SNAPSHOT = (over) => ({ connected: true, error: null, updated: at(0.2), count: 0, capped: false, items: [], ...over });

/** Answers /api/slack from the fixture, in front of the demo's own mock; fails it once window.slackFails is set. */
async function answerSlack(page, { answer, after = null, refresh = null }) {
  await page.addInitScript((fixture) => {
    window.__slack = { ...fixture, posts: 0 };
    // the fallback is fixed when the wrapper is handed out: demo.js keeps the first one as its "real" fetch
    let inner = window.fetch;
    Object.defineProperty(window, 'fetch', {
      configurable: true,
      get: () => {
        const fallback = inner;
        return (input, init) => {
          const url = typeof input === 'string' ? input : input.url;
          if (url.includes('/api/slack')) {
            if (window.slackFails) return Promise.reject(new TypeError('Failed to fetch'));
            const s = window.__slack, post = init?.method === 'POST';
            if (post) s.posts++;
            const body = post ? s.refresh : s.posts && s.after ? s.after : s.answer;
            const answer = () => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
            if (!s.hold) return Promise.resolve(answer());
            s.hold = false;
            return new Promise((ok) => { s.release = () => ok(answer()); });
          }
          return fallback(input, init);
        };
      },
      set: (v) => { inner = v; },
    });
  }, { answer, after, refresh });
}

async function show(page, { answer = null, after = null, refresh = null, language = 'en', w = 6, h = 4, options = {} } = {}) {
  if (answer) await answerSlack(page, { answer, after, refresh });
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
  await answerSlack(page, { answer: { enabled: true, snapshot: SNAPSHOT({ count: 1,
    items: [{ kind: 'dm', sender: 'Ada', conversation: 'Ada', at: at(2), text: 'private text' }] }) } });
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
  await answerSlack(page, { answer: { extraScopes: ['admin', 'chat:write'] } }); // /api/slack/scopes, the settings page's own path
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    display: { language: 'en', theme: 'default' }, pages: [], slack: { enabled: true, tokenSet: true },
  })));
  await page.goto('/settings/#general');
  await expect(page.locator('#slackScopes')).toBeVisible();
  await expect(page.locator('#slackScopes')).toHaveText(
    'This token has scopes the widget does not need: admin, chat:write. Make the app from the manifest in docs/SLACK.md.');
});

// ---------------------------------------------------------------- the ↻ button

const ITEM = (text) => ({ kind: 'dm', sender: 'Ada', conversation: 'Ada', at: at(1), text });

/** The widget, with "Show message text" on, on a stopped clock: only clock.runFor moves time, so each wait is exact. */
async function stopped(page, options) {
  await page.clock.install();
  const box = await show(page, { options: { text: true }, ...options });
  await expect(box.locator('.sl-refresh')).toBeVisible();
  await page.clock.pauseAt(await page.evaluate(() => Date.now() + 1000));
  return box;
}

const posts = (page) => page.evaluate(() => window.__slack.posts);

/** Moves time 2 s at a time (one re-read each) until the spin ends: 10 s at most, well before the 30 s deadline. The
 *  re-read timer starts only when the POST's answer is read, so a single step could come before it. */
async function reread(page, button) {
  for (let i = 0; i < 5 && /busy/.test(await button.getAttribute('class')); i++) await page.clock.runFor(2000);
  await expect(button).not.toHaveClass(/busy/);
}

test('a tap on ↻ asks the agent once, spins, and shows the new list when "checked" changes', async ({ page }) => {
  const box = await stopped(page, {
    answer: { enabled: true, snapshot: SNAPSHOT({ count: 1, items: [ITEM('old')], checked: 1000 }) },
    refresh: { accepted: true, checked: 1000 },
    after: { enabled: true, snapshot: SNAPSHOT({ count: 1, items: [ITEM('new')], checked: 2000 }) },
  });
  const button = box.locator('.sl-refresh');
  await expect(button).toHaveAttribute('aria-label', 'Refresh');
  await button.click();
  await expect(button).toHaveClass(/busy/);
  await expect(button).toBeDisabled();
  expect(await posts(page)).toBe(1);
  await reread(page, button);
  await expect(box.locator('.sl-text')).toHaveText('new');
  await expect(button).toBeEnabled();
  expect(await posts(page)).toBe(1);
});

test('the same error again ends the spin: only "checked" changed', async ({ page }) => {
  const failed = (checked) => ({ enabled: true, snapshot: SNAPSHOT({ connected: false, updated: at(3), error: 'Could not reach Slack.', checked }) });
  const box = await stopped(page, { answer: failed(1000), refresh: { accepted: true, checked: 1000 }, after: failed(2000) });
  await box.locator('.sl-refresh').click();
  await expect(box.locator('.sl-refresh')).toHaveClass(/busy/);
  await reread(page, box.locator('.sl-refresh'));
  await expect(box.locator('.st-error').nth(1)).toHaveText('Could not reach Slack.');
});

test('a refused tap dims ↻ for the time left, at most a minute, and a refusal with no wait does not', async ({ page }) => {
  const box = await stopped(page, { answer: { enabled: true, snapshot: SNAPSHOT({ checked: 1000 }) }, refresh: { accepted: false, retryIn: 20 } });
  const button = box.locator('.sl-refresh');
  await button.click();
  await expect(button).toHaveClass(/dim/);
  await expect(button).not.toHaveClass(/busy/);
  await page.clock.runFor(19000);
  await expect(button).toHaveClass(/dim/);
  await page.clock.runFor(1000);
  await expect(button).not.toHaveClass(/dim/);

  await page.evaluate(() => { window.__slack.refresh = { accepted: false, retryIn: 3600 }; });
  await button.click();
  await expect(button).toHaveClass(/dim/);
  await page.clock.runFor(60000);
  await expect(button).not.toHaveClass(/dim/);

  // each answer replaces the dim: one with no wait ends it at once (the clock does not move)
  await page.evaluate(() => { window.__slack.refresh = { accepted: false, retryIn: 20 }; });
  await button.click();
  await expect(button).toHaveClass(/dim/);
  await page.evaluate(() => { window.__slack.refresh = { accepted: false, retryIn: 0 }; });
  await button.click();
  await expect.poll(() => posts(page)).toBe(4);
  await expect(button).not.toHaveClass(/dim|busy/);
});

test('a widget removed by a new layout during a spin changes nothing when its answer comes', async ({ page }) => {
  const box = await stopped(page, { answer: { enabled: true, snapshot: SNAPSHOT({ checked: 1000 }) }, refresh: { accepted: false, retryIn: 20 } });
  await page.evaluate(() => { window.__slack.hold = true; });
  await box.locator('.sl-refresh').click();
  await expect.poll(() => page.evaluate(() => !!window.__slack.release)).toBe(true);
  await page.evaluate(() => { window.__old = document.querySelector('.sl-refresh'); });
  await page.setViewportSize({ width: 360, height: 780 }); // portrait: a new layout and a new widget
  await expect.poll(() => page.evaluate(() => !!document.querySelector('.sl-refresh') && !window.__old.isConnected)).toBe(true);
  await page.evaluate(() => window.__slack.release()); // a refusal with a wait, for the old widget
  await page.waitForTimeout(300);
  await page.clock.runFor(31000);
  // the old widget drew nothing after it was removed: no dim, and the spin it showed then was never redrawn
  expect(await page.evaluate(() => window.__old.className)).toBe('sl-refresh busy');
  await expect(page.locator('.sl-refresh')).not.toHaveClass(/dim|busy/);
});

test('the spin ends 30 s after the tap when "checked" never changes', async ({ page }) => {
  const box = await stopped(page, { answer: { enabled: true, snapshot: SNAPSHOT({ checked: 1000 }) }, refresh: { accepted: true, checked: 1000 } });
  const button = box.locator('.sl-refresh');
  await button.click();
  await page.clock.runFor(29000);
  await expect(button).toHaveClass(/busy/);
  await page.clock.runFor(1000);
  await expect(button).not.toHaveClass(/busy/);
  expect(await posts(page)).toBe(1);
});

for (const [language, w, h] of [['ar', 3, 2], ['en', 6, 4]]) {
  test(`↻ is a 44 px target inside the widget that leaves the header its height and the title its width (${language}, ${w}x${h})`, async ({ page }) => {
    const box = await show(page, { language, w, h });
    await expect(box.locator('.sl-refresh')).toBeVisible();
    // the target is the button's ::before: each corner, 1 px in, is the button, and inside the widget
    const target = await box.locator('.sl-refresh').evaluate((b) => {
      const r = b.getBoundingClientRect(), t = getComputedStyle(b, '::before');
      const left = r.left + parseFloat(t.left), top = r.top + parseFloat(t.top), width = parseFloat(t.width), height = parseFloat(t.height);
      const widget = b.closest('.w-slack').getBoundingClientRect();
      const corners = [[left + 1, top + 1], [left + width - 1, top + 1], [left + 1, top + height - 1], [left + width - 1, top + height - 1]];
      return {
        width, height,
        hits: corners.map(([x, y]) => document.elementFromPoint(x, y)?.closest('.sl-refresh') === b),
        inside: corners.every(([x, y]) => x > widget.left && x < widget.right && y > widget.top && y < widget.bottom),
        glyph: Math.abs(left + width / 2 - (r.left + r.width / 2)) < 1 && top <= r.top && top + height >= r.bottom, // around the glyph
      };
    });
    expect(target).toEqual({ width: 44, height: 44, hits: [true, true, true, true], inside: true, glyph: true });
    const head = await box.locator('.st-head').boundingBox();
    const title = await box.locator('.w-title').boundingBox();
    await page.addStyleTag({ content: '.sl-refresh { display: none; }' });
    expect((await box.locator('.st-head').boundingBox()).height).toBe(head.height);
    expect((await box.locator('.w-title').boundingBox()).width).toBe(title.width); // the title is not cut for the button
  });
}

test('before any list, ↻ shows only after a poll attempt failed', async ({ page }) => {
  const noList = (over) => ({ enabled: true, snapshot: SNAPSHOT({ connected: false, updated: null, ...over }) });
  let box = await show(page, { answer: noList({ error: 'Slack refused the token (token_revoked).', checked: at(0.1) }) });
  await expect(box.locator('.empty')).toHaveText('Slack refused the token (token_revoked).');
  await expect(box.locator('.sl-refresh')).toBeVisible();
  box = await show(page, { answer: noList({ error: 'Paste your Slack user token in Settings › General › Slack.' }) });
  await expect(box.locator('.empty')).toHaveText('Paste your Slack user token in Settings › General › Slack.');
  await expect(box.locator('.sl-refresh')).toHaveCount(0);
});

// Remove, then a new token typed, then the form redrawn by something else (which shows Remove again for the typed
// token), then the field emptied: the stored token is still removed, not kept.
test('a removed Slack token stays removed when the form is redrawn before the field is emptied', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => localStorage.setItem('pb-demo-config', JSON.stringify({
    display: { language: 'en', theme: 'default' }, pages: [], slack: { enabled: true, tokenSet: true },
  })));
  await page.goto('/settings/#general');
  await page.locator('#slackTokenRemove').click();
  await page.locator('#slackToken').fill('x');
  await page.evaluate(() => renderSlack());
  await page.locator('#slackToken').fill('');
  await page.locator('#save').click();
  await expect.poll(() => page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config')).slack.token)).toBe('');
});

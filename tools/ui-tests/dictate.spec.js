const { test, expect } = require('@playwright/test');

// Dictation: the Android bridge recognizes speech (faked here), the widget sends the text to the agent (the demo).
// The fake has to be there before main.js builds the bridge, so it comes from an init script.
async function layout(page, options, { app = true } = {}) {
  if (app) {
    await page.addInitScript(() => {
      window.__listen = [];
      window.__cancelled = [];
      let next = 0;
      window.Android = {
        canListen: () => true,
        listen: (key, lang, offline) => {
          const id = ++next;
          window.__listen.push({ lang, offline });
          if (window.__hold) return id; // a session that keeps listening until it is cancelled
          setTimeout(() => window.onAndroidSpeech('ready', '', id), 10);
          setTimeout(() => window.onAndroidSpeech('partial', 'hello', id), 30);
          setTimeout(() => window.onAndroidSpeech('final', 'hello world', id), 60);
          return id;
        },
        stopListening: () => {},
        cancelListening: (key, id) => { window.__cancelled.push(id); setTimeout(() => window.onAndroidSpeech('error', 'cancelled', id), 5); },
      };
    });
  }
  await page.goto('/panel/');
  await page.evaluate((options) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'test', title: 'Test', enabled: true, widgets: [{ id: 'dc', type: 'dictate', x: 0, y: 0, w: 12, h: 6, options }] }] }));
  }, options);
  await page.reload();
  await expect(page.locator('.w.dc')).toBeVisible();
  await page.evaluate(() => {
    window.__posts = [];
    const demo = window.fetch;
    window.fetch = (url, init) => {
      if (init && init.method === 'POST' && String(url).includes('/dictate')) window.__posts.push([String(url).replace(/^.*\/agent\/api/, ''), init.body ?? null]);
      return demo(url, init);
    };
  });
}

test('dictation sends what the phone heard for its own widget', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, { control: true, language: 'tr-TR' });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-text')).toHaveText('hello world');
  // in the query, no body: the app's transport doesn't carry request bodies
  await expect.poll(() => page.evaluate(() => window.__posts)).toEqual([['/dictate?widget=test%2Fdc&text=hello%20world', null]]);
  await expect(page.locator('.dc-note')).toHaveText('Typed on the computer');
  expect(await page.evaluate(() => window.__listen)).toEqual([{ lang: 'tr-TR', offline: false }]);
  expect(errors).toEqual([]);
});

test('dictation without its switch keeps the text on the phone', async ({ page }) => {
  await layout(page, {});
  await expect(page.locator('.dc-note')).toContainText('Type the text on the computer');
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-text')).toHaveText('hello world');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('a session from another widget never answers or ends this one', async ({ page }) => {
  await layout(page, { control: true });
  await page.evaluate(() => { window.__hold = true; });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-mic')).toHaveClass(/on/);
  // events for an id this widget didn't start (another widget's session) are ignored
  await page.evaluate(() => { window.onAndroidSpeech('final', 'not mine', 99); window.onAndroidSpeech('error', 'cancelled', 99); });
  await expect(page.locator('.dc-mic')).toHaveClass(/on/);
  await expect(page.locator('.dc-text')).toHaveText('');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('a dictation too long to type whole is not sent cut short', async ({ page }) => {
  await page.addInitScript(() => { window.__long = 'x'.repeat(1200); });
  await layout(page, { control: true });
  await page.evaluate(() => {
    window.__hold = true; // no default events: only the long final below
    const listen = window.Android.listen;
    window.Android.listen = (key, lang, offline) => { const id = listen(key, lang, offline); setTimeout(() => window.onAndroidSpeech('final', window.__long, id), 80); return id; };
  });
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-note')).toContainText('too long');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('dictation in a browser or an older app says to update', async ({ page }) => {
  await layout(page, { control: true }, { app: false });
  await expect(page.locator('.dc-note')).toHaveText('Update the PhoneBox app to dictate');
});

test('the text field types what was written and the key row presses its keys, in order', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await layout(page, { control: true, keys: true });
  await page.locator('.dt-field').fill('git status');
  await page.locator('.dt-field').press('Enter'); // the phone keyboard's own Send
  await expect(page.locator('.dc-note')).toHaveText('Typed on the computer');
  await expect(page.locator('.dt-field')).toHaveValue('');
  // a modifier holds for the next key only, and goes out in the row's order whichever was tapped first
  await page.locator('.dt-key.mod', { hasText: 'Shift' }).click();
  await page.locator('.dt-key.mod', { hasText: 'Ctrl' }).click();
  await expect(page.locator('.dt-key.mod.on')).toHaveCount(2);
  await page.getByRole('button', { name: 'Left arrow' }).click();
  await expect(page.locator('.dt-key.mod.on')).toHaveCount(0);
  await page.getByRole('button', { name: 'Backspace' }).click();
  await page.locator('.dt-field').fill('done');
  await page.locator('.dt-send').click();
  await expect.poll(() => page.evaluate(() => window.__posts.map(([url]) => url))).toEqual([
    '/dictate?widget=test%2Fdc&text=git%20status',
    '/dictate?widget=test%2Fdc&key=left&mods=ctrl,shift',
    '/dictate?widget=test%2Fdc&key=backspace',
    '/dictate?widget=test%2Fdc&text=done',
  ]);
  expect(errors).toEqual([]);
});

test('tapping the microphone next to a draft listens and does not send the draft', async ({ page }) => {
  await layout(page, { control: true, keys: true });
  await page.evaluate(() => { window.__hold = true; }); // keeps listening, so nothing is heard and sent
  await page.locator('.dt-field').fill('draft');
  await page.locator('.dc-mic').click();
  await expect(page.locator('.dc-mic')).toHaveClass(/on/);
  await expect(page.locator('.dt-field')).toHaveValue('draft');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('a line changed while the one before was on its way stays in the field', async ({ page }) => {
  await layout(page, { control: true, keys: true });
  await page.evaluate(() => {
    const sent = window.fetch; // the agent answers the text only when the test lets it
    window.__held = 0;
    window.__answer = new Promise((r) => { window.__release = r; });
    window.fetch = (url, init) => { window.__held++; return window.__answer.then(() => sent(url, init)); };
  });
  await page.locator('.dt-field').fill('first');
  await page.locator('.dt-field').press('Enter');
  await expect.poll(() => page.evaluate(() => window.__held)).toBe(1); // "first" is on its way
  await page.locator('.dt-field').fill('second');
  await page.evaluate(() => window.__release());
  await expect(page.locator('.dc-note')).toHaveText('Typed on the computer');
  await expect(page.locator('.dt-field')).toHaveValue('second');
  expect(await page.evaluate(() => window.__posts.map(([url]) => url))).toEqual(['/dictate?widget=test%2Fdc&text=first']);
});

test('the text field and keys stay on the phone without the switch', async ({ page }) => {
  await layout(page, { keys: true });
  await expect(page.locator('.dc-note')).toContainText('Type the text on the computer');
  await page.locator('.dt-field').fill('secret');
  await page.locator('.dt-send').click();
  await page.locator('.dt-key', { hasText: 'Esc' }).click();
  await expect(page.locator('.dt-field')).toHaveValue('secret');
  expect(await page.evaluate(() => window.__posts)).toEqual([]);
});

test('without the option the widget is the microphone alone', async ({ page }) => {
  await layout(page, { control: true });
  await expect(page.locator('.dt-field, .dt-keys')).toHaveCount(0);
});

test('the text field works in a browser, without the speech recognizer', async ({ page }) => {
  await layout(page, { control: true, keys: true }, { app: false });
  await expect(page.locator('.dc-mic')).toHaveCount(0);
  await expect(page.locator('.dc-note')).not.toContainText('Update the PhoneBox app');
  await page.locator('.dt-field').fill('hi');
  await page.locator('.dt-send').click();
  await expect(page.locator('.dc-note')).toHaveText('Typed on the computer');
});

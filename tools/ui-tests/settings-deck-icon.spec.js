// A Shortcuts grid card shows the picture the user uploaded for the key, the way the phone's key already does, and
// keeps the emoji when nothing was uploaded. Only an upload is shown: a program's own icon never replaces the emoji here.
const { test, expect } = require('@playwright/test');
const PICTURE = '<svg xmlns="http://www.w3.org/2000/svg" width="50" height="50" viewBox="0 0 10 10"><rect width="10" height="10" fill="#e11d48"/></svg>';

/** Opens Settings › Shortcuts with two keys ("up" has an uploaded picture, "plain" has none) and records every request
 *  the page makes for a shortcut's picture. The settings go in through the page's own Apply-JSON path: the picture
 *  requests have to be watched from a fetch installed after the demo's, which answers every /api path it knows. The
 *  agent's own answer to "which keys have an upload" is stubbed too, since the grid asks that before any picture. */
async function openSettings(page, holdPicture = false, pictureBody = PICTURE) {
  await page.goto('/settings/#shortcuts');
  // the page reads its settings asynchronously and renders the grid at the end: pasting before that would be undone
  await page.waitForFunction(() => document.querySelectorAll('#deck .key:not(.add)').length > 0);
  await page.evaluate(async ([picture, hold, body]) => {
    const real = window.fetch.bind(window);
    window.__iconRequests = [];
    // the agent says which keys have an upload (iconUpload in /api/config); only those may be asked for a picture
    const uploads = { config: { shortcuts: [{ id: 'up', iconUpload: true }, { id: 'plain', iconUpload: false }] } };
    window.fetch = (url, options) => {
      const target = String(url);
      if (target.includes('/api/config')) return Promise.resolve(new Response(JSON.stringify(uploads), { headers: { 'Content-Type': 'application/json' } }));
      // the editor's own upload: this very picture replaces the card's, without rebuilding the grid
      if (target.includes('/api/settings/shortcut-icon')) {
        uploads.config.shortcuts[0].iconUpload = options.method !== 'DELETE';
        return Promise.resolve(new Response(JSON.stringify({ version: 1 }), { headers: { 'Content-Type': 'application/json' } }));
      }
      if (!target.includes('/api/shortcuts/icon')) return real(url, options);
      const q = new URL(target, location.href).searchParams;
      if (q.has('v')) {
        // The editor's key runs a program with its own icon, available even after its upload is removed.
        if (q.get('id') === 'up' && (uploads.config.shortcuts[0].iconUpload || q.get('upload') !== 'true'))
          return Promise.resolve(new Response(picture, { headers: { 'Content-Type': 'image/svg+xml' } }));
        return Promise.resolve(new Response(null, { status: 404 }));
      }
      window.__iconRequests.push({ id: q.get('id'), upload: q.get('upload') });
      if (q.get('upload') === 'true' && q.get('id') === 'up') {
        // `body` is what the agent sends: the picture, or bytes the browser cannot decode as an image
        const answer = () => new Response(body, { headers: { 'Content-Type': 'image/svg+xml' } });
        // hold=true keeps the picture on its way until the test releases it, so a card can be rebuilt mid-flight
        if (hold) return new Promise((resolve) => { window.__releasePicture = () => resolve(answer()); });
        return Promise.resolve(answer());
      }
      return Promise.resolve(new Response('', { status: 404 }));
    };
    const cfg = await (await fetch('/api/settings')).json();
    cfg.shortcuts = [
      { id: 'up', label: 'Uploaded', icon: '🎨', color: '#6b7280', cmd: 'builtin:keys' },
      { id: 'plain', label: 'Emoji', icon: '🎬', color: '#6b7280', cmd: 'builtin:keys' },
    ];
    document.getElementById('json').value = JSON.stringify(cfg);
    document.getElementById('applyJson').click();
  }, [PICTURE, holdPicture, pictureBody]);
  await expect(page.locator('#deck .key:not(.add)')).toHaveCount(2);
  return page.locator('#deck .key:not(.add)');
}
/** The upload-only picture requests made by the cards. */
const cardRequests = (page) => page.evaluate(() => window.__iconRequests.filter((r) => r.upload === 'true').map((r) => r.id));

test('a grid card shows the uploaded picture instead of the emoji, and an emoji when there is none', async ({ page }) => {
  const cards = await openSettings(page);
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
  await expect(cards.nth(0).locator('.kl')).toHaveText('Uploaded');
  await expect(cards.nth(1).locator('.ki img')).toHaveCount(0);
  await expect(cards.nth(1).locator('.ki svg')).toBeVisible(); // the emoji, drawn as an icon
});

test('a card asks only for the upload, never for a key the agent says has none, and does not ask again', async ({ page }) => {
  const cards = await openSettings(page);
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
  // a program's own icon must never stand in for the emoji, so no card asks for the agent's own choice (upload=false)
  expect(await page.evaluate(() => window.__iconRequests.filter((r) => r.upload === 'false').length)).toBe(0);
  const asked = await cardRequests(page);
  // the agent's iconUpload says "up" has a picture and "plain" has none, so only "up" is asked: a request for "plain"
  // would be a 404 the browser logs on every load, save, Revert and Apply JSON
  expect(asked.sort()).toEqual(['up']);
  await cards.nth(1).click();                                  // selects the second card, which re-renders the grid
  await expect(cards.nth(1)).toHaveClass(/sel/);
  await expect(cards.nth(0).locator('.ki img')).toBeVisible(); // the picture is still there
  // one request per card: the picture is kept, not asked for again on every re-render
  expect((await cardRequests(page)).sort()).toEqual(['up']);
});

test('editing a shortcut keeps its picture on the card', async ({ page }) => {
  const cards = await openSettings(page);
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
  const label = page.locator('#editor input[type=text]').first();
  await label.fill('Renamed');
  await expect(cards.nth(0).locator('.kl')).toHaveText('Renamed');
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
});

test('a shortcut without an upload keeps its emoji when another card is picked', async ({ page }) => {
  const cards = await openSettings(page);
  await cards.nth(1).click();
  await expect(cards.nth(1)).toHaveClass(/sel/);
  await expect(cards.nth(1).locator('.ki img')).toHaveCount(0);
  await expect(cards.nth(1).locator('.ki svg')).toBeVisible();
});

test('a card rebuilt while its picture is on the way still shows the picture', async ({ page }) => {
  const cards = await openSettings(page, true);
  await cards.nth(1).click();                                  // re-renders the grid while the picture is pending
  await expect(cards.nth(1)).toHaveClass(/sel/);
  await page.evaluate(() => window.__releasePicture());
  await expect(cards.nth(0).locator('.ki img')).toBeVisible(); // the card on screen, not the one that was replaced
});

test('a card asks again after the agent fails, and still shows the emoji meanwhile', async ({ page }) => {
  await page.goto('/settings/#shortcuts');
  await page.waitForFunction(() => document.querySelectorAll('#deck .key:not(.add)').length > 0);
  await page.evaluate(async (picture) => {
    const real = window.fetch.bind(window);
    window.__iconAttempts = 0;
    window.fetch = (url, options) => {
      const target = String(url);
      if (target.includes('/api/config')) return Promise.resolve(new Response(JSON.stringify({ config: { shortcuts: [{ id: 'up', iconUpload: true }, { id: 'plain', iconUpload: false }] } }), { headers: { 'Content-Type': 'application/json' } }));
      if (!target.includes('/api/shortcuts/icon')) return real(url, options);
      const q = new URL(target, location.href).searchParams;
      if (q.has('v') || q.get('upload') !== 'true' || q.get('id') !== 'up') return Promise.resolve(new Response('', { status: 404 }));
      window.__iconAttempts += 1;
      // the agent is up but has a bad moment: the first answer is a 500, the second one the picture
      if (window.__iconAttempts === 1) return Promise.resolve(new Response('boom', { status: 500 }));
      return Promise.resolve(new Response(picture, { headers: { 'Content-Type': 'image/svg+xml' } }));
    };
    const cfg = await (await real('/api/settings')).json();
    cfg.shortcuts = [
      { id: 'up', label: 'Uploaded', icon: '🎨', color: '#6b7280', cmd: 'builtin:keys' },
      { id: 'plain', label: 'Emoji', icon: '🎬', color: '#6b7280', cmd: 'builtin:keys' },
    ];
    document.getElementById('json').value = JSON.stringify(cfg);
    document.getElementById('applyJson').click();
  }, PICTURE);
  const cards = page.locator('#deck .key:not(.add)');
  await expect(cards).toHaveCount(2);
  // a failed request leaves the emoji, and is not remembered as "this key has no upload"
  await expect(cards.nth(0).locator('.ki svg')).toBeVisible();
  await cards.nth(1).click();                                  // rebuilds the grid: the card asks again
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
  expect(await page.evaluate(() => window.__iconAttempts)).toBe(2);
});

test('a picture the browser cannot decode leaves the emoji on the card, and is not asked for again', async ({ page }) => {
  // the agent answers 200 with bytes no browser can read as an image: a damaged file, or an SVG Chromium refuses
  const cards = await openSettings(page, false, 'not an image, whatever the type says');
  await expect(cards.nth(0).locator('.ki svg')).toBeVisible();  // the emoji, not the broken-image glyph
  await expect(cards.nth(0).locator('.ki img')).toHaveCount(0);
  await cards.nth(1).click();                                  // rebuilds the grid: the address is cached, so nothing is asked
  await expect(cards.nth(1)).toHaveClass(/sel/);
  await expect(cards.nth(0).locator('.ki svg')).toBeVisible();
  expect((await cardRequests(page)).sort()).toEqual(['up']);
});

test('an error from the picture a repaint replaced does not take the new picture\'s place', async ({ page }) => {
  const cards = await openSettings(page);
  await expect(cards.nth(0).locator('.ki img')).toBeVisible();
  // the card's picture is replaced in the same element when an upload lands, so the error of the picture it replaced
  // arrives after its address was revoked and after the new one is in place: that error must not win
  await page.evaluate(() => { window.__replacedPicture = document.querySelector('#deck .key:not(.add) .ki img'); });
  await page.setInputFiles('#editor input[type=file]', { name: 'icon.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(PICTURE) });
  await page.evaluate(() => { window.__newPicture = document.querySelector('#deck .key:not(.add) .ki img'); });
  expect(await page.evaluate(() => window.__newPicture !== window.__replacedPicture)).toBe(true);
  // the late error, dispatched by hand: the engine delivers it on its own schedule, not when a test can wait for it
  await page.evaluate(() => window.__replacedPicture.dispatchEvent(new Event('error')));
  expect(await page.evaluate(() => window.__newPicture.isConnected)).toBe(true); // the new picture stays on the card
});

test('removing an upload clears the custom preview even when the program has its own icon', async ({ page }) => {
  const cards = await openSettings(page);
  const preview = page.locator('#editor .custom-icon-preview');
  await expect(preview).toBeVisible();
  await expect(cards.first().locator('.ki img')).toBeVisible();
  await page.locator('#editor').getByRole('button', { name: 'Remove', exact: true }).click();
  await expect(cards.first().locator('.ki svg')).toBeVisible();
  await expect(preview).toBeHidden();
  await cards.nth(1).click();
  await cards.first().click();
  await expect(preview).toBeHidden();
});

const { test, expect } = require('@playwright/test');

// #914 / #933: the redirect address is shown before a Client ID exists, Connect keeps the section open after the save
// it does and puts the sign-in link under its buttons, and the not-connected answer reads as a state here.
async function openSpotify(page, state) {
  await page.goto('/settings/#general');
  await page.evaluate((state) => {
    const inner = window.fetch;
    window.fetch = (url, opts) => {
      const path = String(url);
      if (path.endsWith('/api/controls/spotify/connect'))
        return Promise.resolve(new Response(JSON.stringify({ url: 'https://accounts.spotify.com/authorize?client_id=abc', redirectUri: 'x' }), { status: 200 }));
      if (state && path.endsWith('/api/controls/spotify/state'))
        return Promise.resolve(new Response(JSON.stringify(state), { status: 200 }));
      return inner(url, opts);
    };
  }, state);
  await page.locator('#spotifyConn summary').click();
  await expect(page.locator('#spotifyConn')).toHaveAttribute('open', '');
}

test('the redirect address is shown before connecting', async ({ page }) => {
  await openSpotify(page);
  await expect(page.locator('#spotifyRedirect')).toHaveText(/^http:\/\/127\.0\.0\.1:\d+\/api\/controls\/spotify\/callback$/);
});

test('Connect keeps the section open and shows the sign-in link under its buttons', async ({ page }) => {
  await openSpotify(page);
  await page.locator('#spotifyConn input').first().fill('abc');
  await page.locator('#spotifyConn').getByRole('button', { name: 'Connect Spotify', exact: true }).click();
  const link = page.locator('#spotifyConn #spotifyResult a');
  await expect(link).toHaveAttribute('href', 'https://accounts.spotify.com/authorize?client_id=abc');
  await expect(page.locator('#spotifyConn')).toHaveAttribute('open', '');
  await expect(link).toBeInViewport();
});

test('a refused copy selects the address instead of saying Copied', async ({ page }) => {
  await openSpotify(page);
  await page.evaluate(() => { navigator.clipboard.writeText = () => Promise.reject(new Error('denied')); });
  await page.locator('#spotifyRedirect').click();
  await expect.poll(() => page.evaluate(() => String(getSelection()))).toMatch(/\/api\/controls\/spotify\/callback$/);
  await expect(page.locator('#toast')).not.toContainText('Copied');
});

test('an error that needs a reconnection is shown as it is', async ({ page }) => {
  await openSpotify(page, { connected: false, error: 'Spotify authorization failed; reconnect from desktop settings' });
  await page.locator('#spotifyConn').getByRole('button', { name: 'Check Spotify connection' }).click();
  await expect(page.locator('#spotifyResult')).toHaveText('Spotify authorization failed; reconnect from desktop settings');
});

test('a check without a connection says Not connected, not to go to desktop settings', async ({ page }) => {
  await openSpotify(page, { connected: false, error: 'Connect Spotify in desktop settings' });
  await page.locator('#spotifyConn').getByRole('button', { name: 'Check Spotify connection' }).click();
  await expect(page.locator('#spotifyResult')).toHaveText('Not connected');
});

// #1283: reconnect note for the library widget
test('Check names the reconnection the Spotify library widget needs', async ({ page }) => {
  await openSpotify(page, { connected: true, current: null, queue: [], libraryReconnect: true });
  await expect(page.locator('#spotifyLibraryNote')).toBeHidden();
  await page.locator('#spotifyConn').getByRole('button', { name: 'Check Spotify connection' }).click();
  await expect(page.locator('#spotifyResult')).toHaveText('Connected');
  await expect(page.locator('#spotifyLibraryNote')).toHaveText(/Press Connect Spotify once more/);
});

test('the reconnect note shows by itself for a library widget inside an enabled Smart Stack', async ({ page }) => {
  // the demo wraps fetch after this script, so keep the state answer outermost
  await page.addInitScript(() => {
    const wrap = (inner) => (url, opts) => String(url).endsWith('/api/controls/spotify/state')
      ? Promise.resolve(new Response(JSON.stringify({ connected: true, current: null, queue: [], libraryReconnect: true }), { status: 200 }))
      : inner(url, opts);
    let current = wrap(window.fetch);
    Object.defineProperty(window, 'fetch', { configurable: true, get: () => current, set: (f) => { current = wrap(f); } });
  });
  for (const enabled of [false, true]) {
    await page.goto('/panel/style.css');
    await page.evaluate((enabled) => localStorage.setItem('pb-demo-config', JSON.stringify({ display: { language: 'en' },
      pages: [{ id: 'p', title: 'P', widgets: [{ id: 's', type: 'stack', x: 0, y: 0, w: 6, h: 6,
        options: { widgets: [{ id: 'l', type: 'spotify-library', enabled }] } }] }] })), enabled);
    await page.goto('/settings/#general');
    await expect(page.locator('#spotifyConn summary')).toBeVisible();
    if (enabled) await expect(page.locator('#spotifyLibraryNote')).toBeVisible();
    else { await page.waitForTimeout(500); await expect(page.locator('#spotifyLibraryNote')).toBeHidden(); }
  }
});

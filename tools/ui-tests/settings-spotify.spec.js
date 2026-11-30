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

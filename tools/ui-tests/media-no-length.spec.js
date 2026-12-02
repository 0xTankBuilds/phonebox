const { test, expect } = require('@playwright/test');

// A player that gives no length (Firefox's own MPRIS player on Linux, #932) shows an empty bar without times, not a
// "0:00 / 0:00" that reads as the start of the video. Players with a length and a radio stream stay as they are.
test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'media-test', title: 'Media', widgets: [{ id: 'media', type: 'media', x: 0, y: 0, w: 12, h: 6 }] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  await page.goto('/panel/');
  await expect(page.locator('[data-id="media-test"] .w-media')).toBeVisible();
  await page.evaluate(() => window.onAppPause(true)); // the demo's own state would replace the media
});

const apply = (page, media) => page.evaluate(async (m) => {
  const main = await import('/panel/main.js');
  main.applyState({ ts: 9e12 + (window.__n = (window.__n || 0) + 1), evSeq: 0, media: m });
}, media);
const w = (page) => page.locator('[data-id="media-test"] .w-media');

test('a video without a length shows no times and an empty bar', async ({ page }) => {
  await apply(page, { app: 'Spotify', title: 'Song', artist: 'A', album: '', playing: true, posMs: 100000, durMs: 200000, canSeek: true, ageMs: 0 });
  await expect(w(page).locator('.times')).toBeVisible();
  await expect(w(page).locator('.m-dur')).toHaveText('3:20');

  await apply(page, { app: 'Firefox', title: 'Video', artist: 'Channel', album: '', playing: true, posMs: 0, durMs: 0, canSeek: false, ageMs: 0 });
  await expect(w(page)).toHaveClass(/no-length/);
  await expect(w(page).locator('.times')).toBeHidden();
  await expect(w(page).locator('.fill')).toHaveAttribute('style', /width: 0/); // nothing left from the song before
  await expect(w(page).locator('.bar')).toHaveAttribute('aria-disabled', 'true');

  // the length arrives (KDE's Plasma Integration player): times and bar come back
  await apply(page, { app: 'Browser', title: 'Video', artist: 'Channel', album: '', playing: true, posMs: 410000, durMs: 1212000, canSeek: true, ageMs: 0 });
  await expect(w(page)).not.toHaveClass(/no-length/);
  await expect(w(page).locator('.times')).toBeVisible();
  await expect(w(page).locator('.m-dur')).toHaveText('20:12');
});

test('a radio stream keeps its LIVE', async ({ page }) => {
  await apply(page, { app: 'Internet Radio', title: 'Station', artist: '', album: '', playing: true, posMs: 5000, durMs: 0, canSeek: false, ageMs: 0 });
  await expect(w(page)).not.toHaveClass(/no-length/);
  await expect(w(page).locator('.times')).toBeVisible();
  await expect(w(page).locator('.m-dur')).toHaveText('LIVE');
});

test('nothing playing keeps its usual look', async ({ page }) => {
  await apply(page, null);
  await expect(w(page)).not.toHaveClass(/no-length/);
  await expect(w(page).locator('.times')).toBeVisible();
});

const { test, expect } = require('@playwright/test');

// #1291: while the computer can't be reached the panel doesn't ask for permission prompts every 5 s (each failed ask
// costs connections on the phone); it asks again as soon as the computer answers.
test('the prompt list is not polled while the computer is unreachable, and is asked for on reconnect', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).not.toHaveCount(0);
  await page.clock.pauseAt(new Date('2026-01-01T12:01:00Z'));
  await page.evaluate(async () => {
    window.__asked = [];
    window.__real = window.fetch;
    window.fetch = (url, init) => {
      window.__asked.push(String(url));
      return Promise.reject(new TypeError('the agent is not running'));
    };
    (await import('/panel/main.js')).setOnline(false);
  });
  await page.evaluate(() => { window.__asked = []; });
  await page.clock.runFor(30_000);
  const asked = await page.evaluate(() => window.__asked.filter((u) => u.includes('/approvals')).length);
  expect(asked).toBe(0);
  await page.evaluate(async () => {
    window.fetch = window.__real;
    (await import('/panel/main.js')).setOnline(true);
  });
  await page.evaluate(() => { window.__asked = []; const f = window.fetch; window.fetch = (u, i) => { window.__asked.push(String(u)); return f(u, i); }; });
  await page.clock.runFor(6_000);
  expect(await page.evaluate(() => window.__asked.filter((u) => u.includes('/approvals')).length)).toBeGreaterThan(0);
});

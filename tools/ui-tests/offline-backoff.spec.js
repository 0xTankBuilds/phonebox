// #1035: while the agent can't be reached, the panel's poll backs off instead of asking every second, and it is back to
// every second once the agent answers again.
const { test, expect } = require('@playwright/test');

test('the poll waits 2, 4, 8 and then 10 s between failed attempts', async ({ page }) => {
  await page.goto('/panel/');
  const waits = await page.evaluate(async () => {
    const { pollWait } = await import('/panel/main.js');
    return [0, 1, 2, 3, 4, 5, 20].map(pollWait);
  });
  expect(waits).toEqual([1000, 2000, 4000, 8000, 10000, 10000, 10000]);
});

test('an unreachable agent is asked less often, and a reachable one every second again', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/');
  await expect(page.locator('#offline')).toBeHidden();
  await page.evaluate(() => {
    const demo = window.fetch;
    window.__polls = [];
    window.__down = true;
    window.fetch = async (input, init) => {
      if (String(typeof input === 'string' ? input : input.url).includes('/api/state')) {
        window.__polls.push(Date.now());
        if (window.__down) throw new TypeError('Failed to fetch');
      }
      return demo(input, init);
    };
  });
  await page.clock.runFor(1_000);
  await expect(page.locator('#offline')).toBeVisible();
  // asking every second, 30 attempts would fit in the next 30 s; backing off (2, 4, 8, 10, 10 s), at most 5
  const from = await page.evaluate(() => window.__polls.length);
  await page.clock.runFor(30_000);
  const whileDown = await page.evaluate(() => window.__polls.length) - from;
  expect(whileDown).toBeGreaterThanOrEqual(3);
  expect(whileDown).toBeLessThanOrEqual(5);

  await page.evaluate(() => { window.__down = false; });
  await page.clock.runFor(10_000); // the next attempt comes within 10 s and finds the agent
  await expect(page.locator('#offline')).toBeHidden();
  const back = await page.evaluate(() => window.__polls.length);
  await page.clock.runFor(5_000);
  expect(await page.evaluate(() => window.__polls.length) - back).toBeGreaterThanOrEqual(4);
});

test('a stream that answered starts the next outage with a fresh back-off', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-01-01T12:00:00Z') });
  await page.goto('/panel/');
  await page.evaluate(() => {
    const demo = window.fetch;
    window.__polls = [];
    window.fetch = async (input, init) => {
      if (String(typeof input === 'string' ? input : input.url).includes('/api/state')) {
        window.__polls.push(Date.now());
        throw new TypeError('Failed to fetch');
      }
      return demo(input, init);
    };
  });
  await page.clock.runFor(40_000); // long enough down for the poll to wait 10 s
  // the stream reaches the agent for a moment, then drops again
  await page.evaluate(() => { window.onAgentStream('open', '{}'); window.onAgentStream('close', '{}'); });
  const from = await page.evaluate(() => window.__polls.length);
  await page.clock.runFor(20_000);
  const after = await page.evaluate((n) => window.__polls.slice(n), from);
  expect(after.length).toBeGreaterThanOrEqual(2);
  expect(after[1] - after[0]).toBeLessThanOrEqual(2500); // 2 s, a fresh streak; not another 10 s
});

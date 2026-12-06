const { test, expect } = require('@playwright/test');

// #1196: the panel's fast tick (250 ms) alone made the tenths jump by two or three; while running, the stopwatch
// redraws on each animation frame and shows hundredths
test('a running stopwatch shows hundredths and keeps counting between the panel ticks', async ({ page }) => {
  await page.clock.install({ time: new Date('2026-12-01T12:00:00Z') });
  await page.goto('/panel/');
  await page.clock.pauseAt(new Date('2026-12-01T12:01:00Z')); // only runFor moves time below
  const read = await page.evaluate(async () => {
    const { W } = await import('/panel/registry.js');
    const box = document.createElement('div');
    document.body.append(box);
    const sw = W.stopwatch.create(box, { page: { id: 'p' }, w: { id: 'sw' }, o: {} });
    window.__sw = { box, sw };
    box.querySelector('.pb.main').click();
    sw.update(); // one panel tick, then none: only the frames move the display
    return box.querySelector('.sw-t').textContent;
  });
  expect(read).toMatch(/^0:00\.\d\d$/);
  await page.clock.runFor(120);
  const later = await page.evaluate(() => window.__sw.box.querySelector('.sw-t').textContent);
  expect(later).toMatch(/^0:00\.1\d$/);
  await page.clock.runFor(1000); // more than the frames' 400 ms after the last tick: they stop until the next tick
  const stopped = await page.evaluate(() => window.__sw.box.querySelector('.sw-t').textContent);
  await page.clock.runFor(500);
  expect(await page.evaluate(() => window.__sw.box.querySelector('.sw-t').textContent)).toBe(stopped);
});

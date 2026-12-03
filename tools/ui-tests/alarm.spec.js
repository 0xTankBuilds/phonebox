const { test, expect } = require('@playwright/test');

// The Next alarm widget reads the phone's next Clock alarm through the Android app (AlarmManager.nextAlarmClock) and
// opens the Clock app on a tap. The bridge is stubbed here: window.__alarm is what nextAlarm() answers.
test.use({ timezoneId: 'UTC', locale: 'en-US' });

const NOW = new Date('2026-01-01T12:00:00Z');

async function openWidget(page, { app = true, alarm = null, display = {}, w = 4, h = 2 } = {}) {
  await page.clock.install({ time: NOW });
  await page.addInitScript(({ app, alarm, display, w, h }) => {
    const config = JSON.stringify({
      display: { language: 'en', ...display }, night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'time', title: 'Time', widgets: [{ id: 'al', type: 'alarm', x: 0, y: 0, w, h, options: {} }] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
    if (!app) return;
    window.__alarm = alarm;
    window.__opened = [];
    window.Android = {
      nextAlarm: () => (window.__alarm == null ? 'null' : JSON.stringify({ at: window.__alarm })),
      openAlarms: (key, create) => { window.__opened.push(create); return true; },
      haptic() {},
    };
  }, { app, alarm, display, w, h });
  await page.goto('/panel/');
  const widget = page.locator('.w-alarm');
  await expect(widget).toBeVisible();
  return widget;
}

test('shows the next alarm with its day and the time left', async ({ page }) => {
  // 30 s past the minute, so the countdown reads 7 h 30 min whether it is taken at 12:00:00 or a second later
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:30Z') });
  await expect(widget.locator('.al-time')).toHaveText('19:30');
  await expect(widget.locator('.al-day')).toHaveText('Today');
  await expect(widget.locator('.al-left')).toHaveText('in 7 h 30 min');
  await expect(widget).not.toHaveClass(/\bnone\b/);
  await expect(widget.locator('.al-add')).toBeVisible();
});

test('a 12-hour clock writes AM/PM in English', async ({ page }) => {
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:30Z'), display: { hour12: true } });
  await expect(widget.locator('.al-time')).toHaveText('7:30 pm'); // the panel's English locale, as on the Clock widget
});

test('a 12-hour clock writes AM/PM in the panel language', async ({ page }) => {
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:30Z'), display: { hour12: true, language: 'ja' } });
  await expect(widget.locator('.al-time')).toHaveText('7:30 午後');
});

test('at its smallest size (2×2) nothing is clipped', async ({ page }) => {
  await page.setViewportSize({ width: 915, height: 412 });
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:30Z'), w: 2, h: 2 });
  const box = await widget.boundingBox();
  for (const sel of ['.al-time', '.al-day', '.al-left']) {
    const r = await widget.locator(sel).boundingBox();
    expect(r.height, sel).toBeGreaterThan(8);
    expect(r.y + r.height, sel).toBeLessThanOrEqual(box.y + box.height + 0.5);
  }
});

test('coming back to the panel reads the alarm again at once', async ({ page }) => {
  const widget = await openWidget(page, { alarm: null });
  await expect(widget.locator('.al-day')).toHaveText('No alarm set');
  await page.evaluate(() => {
    window.__alarm = Date.parse('2026-01-01T15:00:00Z');
    document.dispatchEvent(new Event('visibilitychange'));
  });
  await page.clock.runFor(1_000); // well under the 15 s re-read
  await expect(widget.locator('.al-time')).toHaveText('15:00');
});

test('an alarm tomorrow says so', async ({ page }) => {
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-02T07:00:00Z') });
  await expect(widget.locator('.al-day')).toHaveText(/tomorrow/i);
});

test('tapping opens the Clock app, + opens a new alarm', async ({ page }) => {
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:00Z') });
  await widget.locator('.al-time').click();
  await widget.locator('.al-add').click();
  expect(await page.evaluate(() => window.__opened)).toEqual([false, true]);
});

test('the alarm list opens from the keyboard too', async ({ page }) => {
  const widget = await openWidget(page, { alarm: Date.parse('2026-01-01T19:30:00Z') });
  const show = widget.locator('.al-show');
  await expect(show).toHaveAccessibleName(/today/i);
  await show.focus();
  await page.keyboard.press('Enter');
  expect(await page.evaluate(() => window.__opened)).toEqual([false]);
});

test('a clock set back does not hold off the next read', async ({ page }) => {
  const widget = await openWidget(page, { alarm: null });
  await expect(widget.locator('.al-day')).toHaveText('No alarm set');
  await page.evaluate(() => { window.__alarm = Date.parse('2026-01-01T15:00:00Z'); });
  await page.clock.setSystemTime(new Date('2026-01-01T11:30:00Z'));
  await page.clock.runFor(2_000);
  await expect(widget.locator('.al-day')).toHaveText(/today/i);
});

test('without an alarm it says so, and picks up a new one within 15 s', async ({ page }) => {
  const widget = await openWidget(page, { alarm: null });
  await expect(widget).toHaveClass(/\bnone\b/);
  await expect(widget.locator('.al-day')).toHaveText('No alarm set');
  await page.evaluate(() => { window.__alarm = Date.parse('2026-01-01T15:00:00Z'); });
  await page.clock.runFor(16_000);
  await expect(widget.locator('.al-day')).toHaveText(/today/i);
  await expect(widget).not.toHaveClass(/\bnone\b/);
});

test('outside the phone app it only says where it works', async ({ page }) => {
  const widget = await openWidget(page, { app: false });
  await expect(widget).toHaveClass(/\bnone\b/);
  await expect(widget.locator('.al-day')).toHaveText('Only in the phone app');
  await expect(widget.locator('.al-add')).toBeHidden();
  await widget.click(); // nothing to call, and nothing throws
});

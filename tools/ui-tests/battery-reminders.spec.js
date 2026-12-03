const { test, expect } = require('@playwright/test');

// the default night screen (00:30-07:30) holds reminders back, as it should: a run at night must not see it
const MIDDAY = new Date(2026, 5, 15, 12, 0, 0);

async function setup(page) {
  await page.clock.install({ time: MIDDAY });
  await page.goto('/panel/');
  await page.evaluate(async () => {
    const { batteryReminder } = await import('./battery-reminder.js');
    const { store, t } = await import('./main.js');
    window.updateReminder = batteryReminder({ store, t });
  });
  return page.locator('.battery-reminder');
}

function reading(page, { level, plugged, route = 'usb', enabled = false, reminders = true,
  reminderAutoDismiss = false, min = 35, max = 95 }) {
  return page.evaluate(({ options, battery, route }) => window.updateReminder(options, route, battery), {
    options: { enabled, reminders, reminderAutoDismiss, min, max },
    battery: { level, plugged },
    route,
  });
}

async function setupAndroid(page, { route, level, idleDimMin = 0 }) {
  await page.clock.install({ time: MIDDAY });
  await page.addInitScript(({ route, level, idleDimMin }) => {
    window.route = route;
    window.reading = { level, plugged: true };
    window.Android = {
      transport: () => window.route,
      battery: () => JSON.stringify(window.reading),
    };
    localStorage.setItem('pb-demo-config', JSON.stringify({
      charge: { enabled: false, reminders: true, reminderAutoDismiss: true, min: 35, max: 95 },
      display: { idleDimMin },
      pages: [{ id: 'home', title: 'Home', enabled: true, widgets: [] }],
    }));
  }, { route, level, idleDimMin });
  await page.goto('/panel/');
  await page.waitForFunction(async () => (await import('./main.js')).cfg.charge?.reminders === true);
  return page.locator('.battery-reminder');
}

test('the Android panel uses the native transport and cached thresholds after USB falls back to Wi-Fi', async ({ page }) => {
  const card = await setupAndroid(page, { route: 'wifi', level: 95 });
  await expect(card).toHaveCount(0);
  await page.evaluate(() => { window.route = 'usb'; });
  await page.clock.fastForward(10_000);
  await expect(card).toContainText('Unplug your device');
  await page.evaluate(async () => (await import('./main.js')).setAod(true));
  await expect(card).toHaveCount(0);
  await page.clock.fastForward(10_000);
  await expect(card).toHaveCount(0);
  await page.evaluate(async () => (await import('./main.js')).setAod(false));
  await expect(card).toContainText('Unplug your device');
  await page.evaluate(() => { window.route = 'wifi'; });
  await page.clock.fastForward(10_000);
  await expect(card).toHaveCount(0);
  await page.evaluate(() => { window.reading = { level: 35, plugged: false }; });
  await page.clock.fastForward(10_000);
  await expect(card).toContainText('Plug in your device');
});

test('a dimmed Android panel saves the reminder for when it wakes', async ({ page }) => {
  const card = await setupAndroid(page, { route: 'usb', level: 94, idleDimMin: 1 });
  await page.clock.fastForward(65_000);
  await expect(page.locator('body')).toHaveClass(/dimmed/);

  await page.evaluate(() => { window.reading.level = 95; });
  await page.clock.fastForward(10_000);
  await expect(card).toHaveCount(0);
  await expect(page.locator('#batteryReminderStatus')).toBeEmpty();
  await page.clock.fastForward(4000);

  await page.evaluate(async () => (await import('./main.js')).undim());
  await expect(card).toContainText('Unplug your device');
  await page.clock.fastForward(3000);
  await expect(card).toHaveCount(0);
});

for (const { name, selector } of [
  { name: 'permission prompt', selector: '#approval' },
  { name: 'session backdrop', selector: '.session-backdrop' },
]) {
  test(`a ${name} does not consume an unseen reminder`, async ({ page }) => {
    const card = await setupAndroid(page, { route: 'wifi', level: 95 });
    await page.evaluate(() => { window.route = 'usb'; });
    await page.clock.fastForward(10_000);
    await expect(card).toContainText('Unplug your device');

    await page.evaluate((selector) => {
      if (selector === '#approval') {
        window.PhoneBoxDemo.ask({ tool: 'Run command', detail: 'Demo approval' });
      } else {
        const backdrop = document.createElement('div');
        backdrop.className = 'session-backdrop';
        document.body.append(backdrop);
      }
    }, selector);
    const overlay = page.locator(selector);
    await expect(overlay).toBeVisible();
    await page.clock.fastForward(3000);
    await expect(card).toHaveCount(0);
    await page.clock.fastForward(10_000);
    await expect(card).toHaveCount(0);

    if (selector === '#approval') {
      await overlay.getByRole('button', { name: 'Deny' }).click();
    } else {
      await overlay.evaluate((el) => el.remove());
    }
    await expect(overlay).toBeHidden();
    await page.clock.fastForward(10_000);
    await expect(card).toContainText('Unplug your device');
  });
}

test('reminders are opt-in and require a USB charging session', async ({ page }) => {
  const card = await setup(page);
  await reading(page, { level: 100, plugged: true, reminders: false });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 95, plugged: true, route: 'wifi' });
  await reading(page, { level: 35, plugged: false, route: 'none' });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 94, plugged: true });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 95, plugged: true });
  await expect(card).toContainText('Unplug your device');
  await reading(page, { level: 94, plugged: true });
  await expect(card).toContainText('Unplug your device');
  await reading(page, { level: 36, plugged: false, route: '' });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 35, plugged: false, route: 'wifi' });
  await expect(card).toContainText('Plug in your device');
  await reading(page, { level: 35, plugged: true, route: '' });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 35, plugged: false, route: 'wifi' });
  await expect(card).toHaveCount(0);
});

test('snooze rechecks the condition and releases on a cable change', async ({ page }) => {
  const card = await setup(page);
  const high = { level: 96, plugged: true };
  await reading(page, high);
  await card.getByRole('button', { name: 'Snooze for 15 minutes' }).click();
  await page.clock.fastForward(14 * 60_000);
  await reading(page, high);
  await expect(card).toHaveCount(0);
  await page.clock.fastForward(60_000);
  await reading(page, high);
  await expect(card).toContainText('Unplug your device');
  await card.getByRole('button', { name: 'Snooze for 15 minutes' }).click();
  await page.clock.fastForward(15 * 60_000);
  await reading(page, { ...high, level: 94 });
  await expect(card).toHaveCount(0);
  await reading(page, high);
  await card.getByRole('button', { name: 'Snooze for 15 minutes' }).click();
  await reading(page, { level: 96, plugged: false, route: '' });
  await page.clock.fastForward(15 * 60_000);
  await reading(page, { level: 96, plugged: false, route: '' });
  await expect(card).toHaveCount(0);
});

test('route changes preserve snooze and auto-dismiss until the cable or limits change', async ({ page }) => {
  const card = await setup(page);
  const high = { level: 96, plugged: true };
  await reading(page, high);
  await card.getByRole('button', { name: 'Snooze for 15 minutes' }).click();
  for (const route of ['wifi', 'none', '']) {
    await reading(page, { ...high, route });
    await reading(page, high);
    await expect(card).toHaveCount(0);
  }
  await page.clock.fastForward(15 * 60_000);
  await reading(page, { ...high, reminderAutoDismiss: true });
  await expect(card).toBeVisible();
  await page.clock.fastForward(3000);

  for (const route of ['wifi', 'none', '']) {
    await reading(page, { ...high, route });
    await reading(page, { ...high, level: 94 });
    await reading(page, high);
    await expect(card).toHaveCount(0);
  }
  await reading(page, { ...high, max: 96 });
  await expect(card).toContainText('Unplug your device');
});

test('mute lasts until the next observed USB charging connection', async ({ page }) => {
  const card = await setup(page);
  const high = { level: 96, plugged: true };
  await reading(page, high);
  await card.getByRole('button', { name: 'Mute until next USB connection' }).click();
  await reading(page, { ...high, route: 'wifi' });
  await reading(page, high);
  await expect(card).toHaveCount(0);
  await reading(page, { level: 35, plugged: false, route: 'none' });
  await expect(card).toHaveCount(0);
  await reading(page, high);
  await expect(card).toContainText('Unplug your device');
});

test('automatic charge switching suppresses manual reminders', async ({ page }) => {
  const card = await setup(page);
  const high = { level: 96, plugged: true };
  await reading(page, high);
  await expect(card).toBeVisible();
  await reading(page, { ...high, enabled: true });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 35, plugged: false, route: 'wifi', enabled: true });
  await expect(card).toHaveCount(0);
  await reading(page, { level: 35, plugged: false, route: 'wifi' });
  await expect(card).toHaveCount(0);
  await reading(page, high);
  await expect(card).toContainText('Unplug your device');
});

test('changing auto-dismiss updates the visible reminder timer', async ({ page }) => {
  const card = await setup(page);
  const high = { level: 96, plugged: true };
  await reading(page, { ...high, reminderAutoDismiss: true });
  await expect(card).toBeVisible();

  await reading(page, high);
  await page.clock.fastForward(3000);
  await expect(card).toBeVisible();

  await reading(page, { ...high, reminderAutoDismiss: true });
  await reading(page, { ...high, reminderAutoDismiss: true });
  await page.clock.fastForward(3000);
  await expect(card).toHaveCount(0);
});

for (const width of [320, 1280]) {
  test(`reminder fits a ${width}px panel`, async ({ page }, testInfo) => {
    await page.setViewportSize({ width, height: width === 320 ? 568 : 720 });
    const card = await setup(page);
    const status = page.locator('#batteryReminderStatus');
    await expect(status).toBeEmpty();
    await page.evaluate(() => {
      document.body.classList.toggle('controls-top', window.innerWidth === 320);
      document.getElementById('ptitle').textContent = 'Home';
      document.getElementById('ptitle').classList.add('on');
      document.getElementById('navChip').classList.add('on');
    });
    await reading(page, { level: 95, plugged: true });
    await expect(card).toBeVisible();
    await expect(status).toHaveText('Unplug your device · 95%');
    const bounds = await card.boundingBox();
    expect(bounds.y).toBeGreaterThan(0);
    for (const selector of ['#ptitle', '#navChip']) {
      const control = await page.locator(selector).boundingBox();
      expect(bounds.y).toBeGreaterThanOrEqual(control.y + control.height);
    }
    expect(bounds.x).toBeGreaterThan(0);
    expect(bounds.x + bounds.width).toBeLessThan(width);
    await page.screenshot({ path: testInfo.outputPath('battery-reminder.png') });
  });
}

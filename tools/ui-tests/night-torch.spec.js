const { test, expect } = require('@playwright/test');

// The night screen's flashlight (#369), with a fake shell: `flash` says whether the phone has a flash it can light.
async function openNight(page, { torch = 'flash', torchMin = 5, flash = true } = {}) {
  await page.addInitScript((hasFlash) => {
    window.__phoneboxKey = 'k';
    window.__torch = [];
    window.__brightness = [];
    window.Android = {
      setTorch: (key, on) => { window.__torch.push(on); return hasFlash; },
      setBrightness: (key, v) => { window.__brightness.push(v); },
    };
  }, flash);
  await page.clock.install({ time: new Date('2026-01-01T12:00:00') });
  await page.goto('/panel/');
  await expect(page.locator('#dots i')).not.toHaveCount(0);
  await page.evaluate(async ({ torch, torchMin }) => {
    // the demo reloads its saved config every so often: keep the night settings there as well
    const key = 'pb-demo-config';
    const night = { enabled: true, start: '00:00', end: '23:59', brightness: 0.02, torch, torchMin };
    const saved = JSON.parse(localStorage.getItem(key) || '{}');
    localStorage.setItem(key, JSON.stringify({ ...saved, night }));
    const panel = await import('/panel/main.js');
    panel.cfg.night = night;
  }, { torch, torchMin });
  await page.clock.runFor(1_100);
  await expect(page.locator('body')).toHaveClass(/(^|\s)night($|\s)/);
}

const calls = (page) => page.evaluate(() => window.__torch);
const night = /(^|\s)night($|\s)/;

test('the flashlight icon is only on the night screen when it is switched on', async ({ page }) => {
  await openNight(page, { torch: 'off' });
  await expect(page.locator('#nTorch')).toBeHidden();
  await page.evaluate(async () => {
    const key = 'pb-demo-config';
    const saved = JSON.parse(localStorage.getItem(key));
    saved.night.torch = 'flash';
    localStorage.setItem(key, JSON.stringify(saved));
    (await import('/panel/main.js')).cfg.night.torch = 'flash';
  });
  await page.clock.runFor(1_000);
  await expect(page.locator('#nTorch')).toBeVisible();
  await expect(page.locator('#nTorch')).toHaveAttribute('aria-label', 'Flashlight');
});

test('the icon lights the flash without waking the night screen, and a tap anywhere puts it out', async ({ page }) => {
  await openNight(page);
  await page.locator('#nTorch').click();
  await expect(page.locator('#torch')).toBeVisible();
  expect(await calls(page)).toEqual([true]);
  await page.clock.runFor(2_000);
  await expect(page.locator('body')).toHaveClass(night);

  await page.mouse.click(40, 40);
  await expect(page.locator('#torch')).toBeHidden();
  expect(await calls(page)).toEqual([true, false]);
  // back to the night screen, not to the panel
  await page.clock.runFor(2_000);
  await expect(page.locator('body')).toHaveClass(night);
});

test('the flashlight works from the keyboard, with focus on the way out and then back on the icon', async ({ page }) => {
  await openNight(page);
  await page.locator('#nTorch').focus();
  await page.keyboard.press('Enter');
  await expect(page.locator('#torch')).toBeVisible();
  await expect(page.locator('#torch')).toBeFocused();
  await page.keyboard.press('Space');
  await expect(page.locator('#torch')).toBeHidden();
  await expect(page.locator('#nTorch')).toBeFocused();
  expect(await calls(page)).toEqual([true, false]);
  await expect(page.locator('body')).toHaveClass(night);
});

test('the flashlight turns itself off after the chosen minutes', async ({ page }) => {
  await openNight(page, { torchMin: 1 });
  await page.locator('#nTorch').click();
  await page.clock.runFor(59_000);
  await expect(page.locator('#torch')).toBeVisible();
  await page.clock.runFor(2_000);
  await expect(page.locator('#torch')).toBeHidden();
  expect(await calls(page)).toEqual([true, false]);
  await expect(page.locator('body')).toHaveClass(night);
});

test('without a flash it falls back to the white screen at full brightness, then back to night brightness', async ({ page }) => {
  await openNight(page, { flash: false });
  await page.locator('#nTorch').click();
  await expect(page.locator('body')).toHaveClass(/(^|\s)torch-screen($|\s)/);
  expect((await page.evaluate(() => window.__brightness)).at(-1)).toBe(1);

  await page.locator('#torch').click();
  await expect(page.locator('body')).not.toHaveClass(/(^|\s)torch-screen($|\s)/);
  expect((await page.evaluate(() => window.__brightness)).at(-1)).toBe(0.02);
});

test('the white-screen choice never touches the flash, and leaving the app turns it off', async ({ page }) => {
  await openNight(page, { torch: 'screen' });
  await page.locator('#nTorch').click();
  await expect(page.locator('body')).toHaveClass(/(^|\s)torch-screen($|\s)/);
  expect(await calls(page)).toEqual([]);

  await page.evaluate(() => window.onAppPause(true));
  await expect(page.locator('#torch')).toBeHidden();
  await page.evaluate(() => window.onAppPause(false));
});

test('the flashlight goes out when the night screen ends', async ({ page }) => {
  await openNight(page);
  await page.locator('#nTorch').click();
  await page.evaluate(async () => (await import('/panel/main.js')).setNight(false));
  await expect(page.locator('#torch')).toBeHidden();
  expect(await calls(page)).toEqual([true, false]);
});

test("the flashlight's own light does not end a night screen that came from a dark room", async ({ page }) => {
  await openNight(page);
  // night from the dark room alone: the schedule no longer covers now
  await page.evaluate(async () => {
    const key = 'pb-demo-config';
    const saved = JSON.parse(localStorage.getItem(key));
    saved.night = { ...saved.night, start: '03:00', end: '04:00' };
    saved.display = { ...(saved.display || {}), nightWhenDark: true };
    localStorage.setItem(key, JSON.stringify(saved));
    const panel = await import('/panel/main.js');
    panel.cfg.night = saved.night;
    panel.cfg.display = { ...panel.cfg.display, nightWhenDark: true };
    window.onAndroidSensor('light', 1);
  });
  await page.clock.runFor(31_000);
  await expect(page.locator('body')).toHaveClass(night);
  await page.locator('#nTorch').click();
  await page.evaluate(() => window.onAndroidSensor('light', 40)); // the flash lights the sensor
  await page.clock.runFor(2_000);
  await expect(page.locator('body')).toHaveClass(night);
  expect(await calls(page)).toEqual([true]);
});

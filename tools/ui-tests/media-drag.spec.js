const { test, expect } = require('@playwright/test');

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'media-test', title: 'Media', widgets: [
        { id: 'media', type: 'media', x: 0, y: 0, w: 12, h: 6 },
      ] }],
    });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  });
  await page.goto('/panel/');
});

test('a cancelled Media volume drag stops suppressing agent volume updates', async ({ page }) => {
  const media = page.locator('[data-id="media-test"] .w-media');
  await expect(media).toBeVisible();
  await page.evaluate(async () => {
    const main = await import('/panel/main.js');
    const volume = document.querySelector('[data-id="media-test"] .volr');
    volume.value = '81';
    volume.dispatchEvent(new Event('input', { bubbles: true }));
    volume.dispatchEvent(new PointerEvent('pointercancel', { bubbles: true, pointerType: 'touch' }));
    main.D.state = { ...main.D.state, audio: { volume: 42, canControl: true } };
    main.emit('state');
  });
  await expect(media.locator('.vol-val')).toHaveText('42');
  await expect(media.locator('.volr')).toHaveValue('42');
});

test('rebuilding Media during a volume drag releases the old slider', async ({ page }) => {
  const media = page.locator('[data-id="media-test"] .w-media');
  await expect(media).toBeVisible();
  await page.evaluate(async () => {
    const main = await import('/panel/main.js');
    const volume = document.querySelector('[data-id="media-test"] .volr');
    volume.value = '81';
    volume.dispatchEvent(new Event('input', { bubbles: true }));
    const config = JSON.parse(localStorage.getItem('pb-demo-config'));
    config.pages[0].title = 'Rebuilt Media';
    localStorage.setItem('pb-demo-config', JSON.stringify(config));
    await main.loadConfig();
    main.D.state = { ...main.D.state, audio: { volume: 42, canControl: true } };
    main.emit('state');
  });
  await expect(media.locator('.volr')).toHaveValue('42');
});

// Chromium sends no 'change' when a drag ends on the value it began on, so the lift itself must end the drag: a drag
// left open kept the slider from following the computer's volume, and stopped every swipe from wrapping the pages
for (const lift of ['pointerup', 'touchend']) {
  test(`a volume drag that ends where it began is released by the ${lift}`, async ({ page }) => {
    const media = page.locator('[data-id="media-test"] .w-media');
    await expect(media).toBeVisible();
    await page.evaluate(async (lift) => {
      const volume = document.querySelector('[data-id="media-test"] .volr');
      const start = volume.value;
      volume.value = String(Math.min(100, Number(start) + 10));
      volume.dispatchEvent(new Event('input', { bubbles: true }));
      volume.value = start;
      volume.dispatchEvent(new Event('input', { bubbles: true }));
      volume.dispatchEvent(lift === 'pointerup'
        ? new PointerEvent('pointerup', { bubbles: true, pointerType: 'touch' })
        : new Event('touchend', { bubbles: true }));
    }, lift);
    await expect.poll(() => page.evaluate(async () => (await import('/panel/main.js')).volDragging === null)).toBe(true);
    await page.evaluate(async () => {
      const main = await import('/panel/main.js');
      main.D.state = { ...main.D.state, audio: { volume: 42, canControl: true } };
      main.emit('state');
    });
    await expect(media.locator('.volr')).toHaveValue('42');
  });
}

test('a new press within the release delay keeps the volume drag until it lifts', async ({ page }) => {
  await expect(page.locator('[data-id="media-test"] .w-media')).toBeVisible();
  const dragging = () => page.evaluate(async () => (await import('/panel/main.js')).volDragging !== null);
  await page.evaluate(() => {
    const volume = document.querySelector('[data-id="media-test"] .volr');
    volume.value = String(Math.min(100, Number(volume.value) + 10));
    volume.dispatchEvent(new Event('input', { bubbles: true }));
    volume.dispatchEvent(new PointerEvent('pointerup', { bubbles: true, pointerType: 'touch' }));
    // pressed again before the 600 ms release, and held still
    volume.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true, pointerType: 'touch' }));
  });
  await page.waitForTimeout(900);
  expect(await dragging()).toBe(true);
  await page.evaluate(() => document.querySelector('[data-id="media-test"] .volr')
    .dispatchEvent(new PointerEvent('pointerup', { bubbles: true, pointerType: 'touch' })));
  await expect.poll(dragging).toBe(false);
});

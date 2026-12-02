const { test, expect } = require('@playwright/test');

// Rotation page picker: enabling needs two runnable pages, subsets persist,
// and shrinking below two while on is refused.
async function general(page) {
  await page.goto('/settings/');
  await page.getByRole('link', { name: 'General' }).click();
  await expect(page.locator('#rotationPages')).toBeVisible();
}

test('enabling rotation needs two enabled pages', async ({ page }) => {
  await general(page);
  await page.evaluate(() => {
    cfg.pages.filter((p) => p.id).forEach((p, i) => { p.enabled = i < 1; });
    renderPageEditor(); changed();
  });
  await page.locator('#rotationEnabledChk').click();
  await expect(page.locator('#toast')).toContainText('at least two pages');
  expect(await page.evaluate(() => !!cfg.display.rotationEnabled)).toBe(false);
  await page.evaluate(() => {
    cfg.pages.filter((p) => p.id).forEach((p, i) => { p.enabled = i < 2; });
    renderPageEditor(); changed();
  });
  await page.locator('#rotationEnabledChk').click();
  expect(await page.evaluate(() => !!cfg.display.rotationEnabled)).toBe(true);
});

test('a custom subset persists and rechecking all clears it', async ({ page }) => {
  await general(page);
  const ids = await page.evaluate(() => cfg.pages.filter((p) => p.id).map((p) => p.id));
  expect(ids.length).toBeGreaterThanOrEqual(4);
  const box = page.locator('#rotationPages');
  const checks = box.locator('input[type="checkbox"]');
  for (let i = 2; i < ids.length; i++) await checks.nth(i).uncheck({ force: true }); // the settings page ticks live data; force skips pointer-stability waits
  await expect.poll(async () => page.evaluate(() => cfg.display.rotationPages), { timeout: 5000 }).toEqual(ids.slice(0, 2));
  for (let i = 2; i < ids.length; i++) await checks.nth(i).check({ force: true }); // see above
  await expect.poll(async () => page.evaluate(() => cfg.display.rotationPages ?? null), { timeout: 5000 }).toBeNull();
});

test('shrinking below two pages while on is refused', async ({ page }) => {
  await general(page);
  await page.evaluate(() => {
    cfg.pages.filter((p) => p.id).forEach((p, i) => { p.enabled = i < 2; });
    cfg.display.rotationEnabled = true;
    renderPageEditor(); changed();
  });
  // raw DOM click: the settings page ticks live timers and the live preview reloads,
  // which defeat Playwright's pointer-stability and navigation waits
  await page.evaluate(() => {
    document.querySelectorAll('#rotationPages input[type="checkbox"]')[1].click();
  });
  await page.waitForTimeout(500);
  await expect(page.locator('#toast')).toContainText('at least two pages');
  expect(await page.evaluate(() => cfg.display.rotationPages ?? null)).toBeNull();
});

test('ticking a page while on is accepted even when the chosen pages were disabled since', async ({ page }) => {
  await general(page);
  const ids = await page.evaluate(() => {
    const all = cfg.pages.filter((p) => p.id);
    cfg.display.rotationPages = [all[0].id, all[1].id];
    cfg.display.rotationEnabled = true;
    all.forEach((p, i) => { p.enabled = i >= 2; }); // the two chosen pages are disabled now
    renderPageEditor(); changed();
    return all.map((p) => p.id);
  });
  await page.evaluate(() => {
    document.querySelectorAll('#rotationPages input[type="checkbox"]')[2].click();
  });
  await expect.poll(async () => page.evaluate(() => cfg.display.rotationPages), { timeout: 5000 })
    .toEqual([ids[0], ids[1], ids[2]]);
});

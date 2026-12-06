const { test, expect } = require('@playwright/test');

// The GitHub widget lists the unread notifications themselves only with its own "List the unread notifications" option on
// (#1181): their titles come from private and organisation repositories too. Without it the bell keeps the count only.
// The demo's work feed carries three notifications: a review request, a CI run and a mention.
const PAGES = (options, h = 8) => [{ id: 'gh', title: 'GitHub', icon: '', enabled: true,
  widgets: [{ id: 'g', type: 'github', x: 0, y: 0, w: 12, h, options }] }];

async function open(page, options, { h = 8, language } = {}) {
  await page.goto('/panel/');
  await page.evaluate(({ pages, language }) => {
    const cfg = JSON.parse(localStorage.getItem('pb-demo-config') || 'null') || {};
    const display = { ...(cfg.display || {}), ...(language ? { language } : {}) };
    localStorage.setItem('pb-demo-config', JSON.stringify({ ...cfg, display, pages, rules: [], shortcuts: cfg.shortcuts || [] }));
  }, { pages: PAGES(options, h), language });
  await page.reload();
  await expect(page.locator('.w-github .gh-pr .rp').first()).toBeVisible();
}

const noteRows = (page) => page.locator('.w-github .gh-pr', { hasText: 'Deploy failed on main' });

test('without the option only the count shows', async ({ page }) => {
  await open(page, {});
  await expect(page.locator('.w-github .gh-bell')).toContainText('7');
  await expect(noteRows(page)).toHaveCount(0);
  await expect(page.locator('.w-github .gh-pr', { hasText: 'Crash when the config file is empty' })).toHaveCount(0);
});

test('with the option on the notifications are listed with a translated reason and their time', async ({ page }) => {
  await open(page, { notifications: true });
  const ci = noteRows(page);
  await expect(ci).toHaveCount(1);
  await expect(ci.locator('.rv')).toHaveText('CI');
  await expect(ci.locator('.gh-ago')).toHaveText(/20/);
  await expect(page.locator('.w-github .gh-pr', { hasText: 'web#1288' }).first().locator('.rv')).toHaveText('review requested');
});

test('the reason speaks the panel language', async ({ page }) => {
  await open(page, { notifications: true }, { language: 'tr' });
  await expect(page.locator('.w-github .gh-pr', { hasText: 'cli#61' }).locator('.rv')).toHaveText('bahsedildi');
  await expect(page.locator('.w-github .gh-sec').first()).toContainText(/Bildirimler/i);
});

for (const h of [3, 4, 5, 6]) {
  test(`a ${h}-row widget keeps a row for each pull request list and clips nothing`, async ({ page }) => {
    await open(page, { notifications: true }, { h });
    // measured in one go in the page: the widget redraws its rows on every work frame, so a row handle taken in one step
    // can be gone by the next
    const layout = await page.evaluate(() => {
      const box = document.querySelector('.w-github');
      const bottom = box.getBoundingClientRect().bottom;
      const lists = [...box.querySelectorAll('.gh-list')];
      const shown = (el) => el.offsetParent !== null;
      return {
        // the review requests and my pull requests (the last two lists) always show a row
        prRows: lists.slice(-2).map((l) => [...l.querySelectorAll('.gh-pr')].filter(shown).length),
        overflow: [...box.querySelectorAll('.gh-pr')].filter(shown).map((r) => r.getBoundingClientRect().bottom - bottom)
          .filter((d) => d > 0.5),
      };
    });
    expect(layout.prRows.every((n) => n >= 1)).toBe(true);
    expect(layout.overflow).toEqual([]);
  });
}

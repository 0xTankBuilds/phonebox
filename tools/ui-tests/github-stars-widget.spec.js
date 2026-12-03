// The GitHub stars widget: each listed repository's star count and its changes from /api/github-stars (the demo makes
// the numbers up from the names: ersinkoc/phonebox has 10,234 stars, a name with "missing" is not found and one with
// "new" has no earlier count), rows that don't fit left out whole, and what it says without repositories.
const { test, expect } = require('@playwright/test');

const config = (widgets, display = { language: 'en' }) => ({
  night: { enabled: false }, rules: [], shortcuts: [], display,
  pages: [{ id: 'one', title: 'One', widgets }],
});
const widget = (repos, size = { w: 6, h: 6 }, options = {}) =>
  [{ id: 'gs', type: 'github-stars', x: 0, y: 0, ...size, options: { repos, ...options } }];

async function open(page, cfg) {
  await page.goto('/panel/');
  await page.evaluate((c) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
  }, cfg);
  await page.reload();
}

test('each repository gets its star count and the changes since yesterday and over a week', async ({ page }) => {
  await open(page, config(widget(['ersinkoc/phonebox', 'https://github.com/dotnet/runtime.git'])));
  const rows = page.locator('.w-github-stars .gs-row');
  await expect(rows).toHaveCount(2);
  const first = rows.nth(0);
  await expect(first.locator('.gs-name')).toHaveText('ersinkoc/phonebox');
  await expect(first.locator('.gs-count')).toHaveText('★10,234');
  await expect(first.locator('.gs-chg').nth(0)).toHaveText(/^\+\d+ today$/);
  await expect(first.locator('.gs-chg').nth(1)).toHaveText(/^\+\d+ in 7 days$/);
  await expect(first.locator('.gs-chg.up')).toHaveCount(2);
  // a github.com address with .git is read as owner/name
  await expect(rows.nth(1).locator('.gs-name')).toHaveText('dotnet/runtime');
  await expect(rows.nth(1).locator('.gs-count')).toBeVisible();
});

test('without an earlier count there is no change, and a missing or mistyped repository says so', async ({ page }) => {
  await open(page, config(widget(['someone/brand-new', 'someone/missing-repo', 'not a repo'])));
  const rows = page.locator('.w-github-stars .gs-row');
  await expect(rows).toHaveCount(3);
  await expect(rows.nth(0).locator('.gs-count')).toBeVisible();
  await expect(rows.nth(0).locator('.gs-changes')).toHaveCount(0);
  await expect(rows.nth(1).locator('.gs-err')).toHaveText('Not found, or not public');
  await expect(rows.nth(1).locator('.gs-count')).toHaveCount(0);
  await expect(rows.nth(2).locator('.gs-err')).toHaveText('Not a repository: use owner/name');
});

test('the changes can be turned off, and without repositories the widget says how to add them', async ({ page }) => {
  await open(page, config(widget(['ersinkoc/phonebox'], { w: 6, h: 6 }, { changes: false })));
  await expect(page.locator('.w-github-stars .gs-count')).toHaveText('★10,234');
  await expect(page.locator('.w-github-stars .gs-changes')).toHaveCount(0);
  await open(page, config(widget([])));
  await expect(page.locator('.w-github-stars .empty')).toHaveText("List repositories (owner/name) in the widget's options");
});

test('in a small widget the rows that do not fit are left out whole, and a short one drops the changes', async ({ page }) => {
  const repos = ['ersinkoc/phonebox', 'dotnet/runtime', 'microsoft/vscode', 'torvalds/linux', 'rust-lang/rust', 'golang/go'];
  await open(page, config(widget(repos, { w: 3, h: 2 })));
  const box = page.locator('.w-github-stars');
  await expect(box.locator('.gs-count').first()).toBeVisible();
  const shown = box.locator('.gs-row:not([hidden])');
  expect(await shown.count()).toBeLessThan(repos.length);
  expect(await shown.count()).toBeGreaterThan(0);
  // nothing is cut in half: every row that shows ends inside the widget
  const bottom = await box.evaluate((b) => b.getBoundingClientRect().bottom);
  for (const r of await shown.all()) expect((await r.boundingBox()).y + (await r.boundingBox()).height).toBeLessThanOrEqual(bottom + 1);
  await open(page, config(widget(['ersinkoc/phonebox'], { w: 3, h: 1 })));
  await expect(page.locator('.w-github-stars .gs-count')).toBeVisible();
  await expect(page.locator('.w-github-stars .gs-changes')).toBeHidden();
});

test('it speaks the panel language and formats the count for it', async ({ page }) => {
  await open(page, config(widget(['ersinkoc/phonebox']), { language: 'de' }));
  const row = page.locator('.w-github-stars .gs-row').first();
  await expect(page.locator('.w-github-stars .w-title')).toContainText('GitHub-Sterne');
  await expect(row.locator('.gs-count')).toHaveText('★10.234');
  await expect(row.locator('.gs-chg').nth(0)).toHaveText(/^\+\d+ heute$/);
  await expect(row.locator('.gs-chg').nth(1)).toHaveText(/^\+\d+ in 7 Tagen$/);
});

test('a card in a Smart Stack gets its counts, and a "." or ".." name takes no place among the 8', async ({ page }) => {
  const repos = ['owner/.', 'owner/..', 'a/r1', 'a/r2', 'a/r3', 'a/r4', 'a/r5', 'a/r6', 'a/r7', 'a/r8'];
  await open(page, config([{ id: 'st', type: 'stack', x: 0, y: 0, w: 6, h: 6,
    options: { widgets: [{ id: 'c1', type: 'github-stars', options: { repos } }] } }]));
  const box = page.locator('.w-github-stars');
  await expect(box.locator('.gs-row')).toHaveCount(10);
  await expect(box.locator('.gs-row').nth(0).locator('.gs-err')).toHaveText('Not a repository: use owner/name');
  await expect(box.locator('.gs-row').nth(1).locator('.gs-err')).toHaveText('Not a repository: use owner/name');
  // all eight real ones are read: none says there are too many
  await expect(box.locator('.gs-row').nth(9).locator('.gs-count')).toHaveCount(1);
  await expect(box.locator('.gs-err', { hasText: 'Over 8' })).toHaveCount(0);
});

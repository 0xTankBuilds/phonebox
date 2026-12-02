const { test, expect } = require('@playwright/test');

// Settings › Updates › "See changelog" (#1090): the CHANGELOG.md sections between the installed version and the latest.
// The notes come from the internet, so the dialog builds them from text nodes; only https links become links.
async function open(page, answer) {
  await page.goto('/settings/#general');
  await expect(page.locator('#save')).toBeVisible();
  if (answer) {
    await page.evaluate((answer) => {
      const original = window.fetch;
      window.fetch = (url, options) => String(url) === '/api/update/changelog'
        ? Promise.resolve(Response.json(answer.body, { status: answer.status }))
        : original(url, options);
    }, answer);
  }
  const button = page.locator('#updChangelog');
  await expect(button).toBeVisible();
  await button.click();
  return page.locator('#modal');
}

test('the dialog lists the releases newest first, with the version linking to its release page', async ({ page }) => {
  const modal = await open(page);
  await expect(modal).toBeVisible();
  await expect(modal.locator('h3')).toContainText("What's new");
  const versions = modal.locator('.changelog h4 a');
  await expect(versions).toHaveCount(2);
  const first = versions.first();
  await expect(first).toHaveText(/^0\.\d+\.\d+$/);
  const [a, b] = await versions.allTextContents();
  expect(a.localeCompare(b, undefined, { numeric: true })).toBe(1);
  await expect(first).toHaveAttribute('href', /^https:\/\/github\.com\/ersinkoc\/phonebox\/releases\/tag\/v/);
  await expect(first).toHaveAttribute('target', '_blank');
  await expect(first).toHaveAttribute('rel', 'noopener noreferrer');
  // Markdown: bold, code and an https link are elements
  await expect(modal.locator('.changelog li strong').first()).toBeVisible();
  await expect(modal.locator('.changelog li code').first()).toBeVisible();
  await expect(modal.locator('.changelog li a[href^="https://"]').first()).toBeVisible();
  await expect(page.locator('#modalClose')).toHaveText('Close');
  await page.locator('#modalClose').click();
  await expect(modal).toBeHidden();
  await expect(page.locator('#modalClose')).toHaveText('Cancel'); // other dialogs keep their label
});

test('unsafe links and HTML in the notes stay text', async ({ page }) => {
  const notes = '- A [script](javascript:alert(1)) and a [plain](http://example.com/) link.\n'
    + '- An image <img src=x onerror="window.pwned=1"> in the text.\n\n'
    + '### Fixes\n\nA paragraph with *italic* and a [safe](https://example.com/) link.';
  const modal = await open(page, { status: 200, body: { from: '0.10.4', latest: '0.10.5', releases: [
    { version: '0.10.5', date: '2026-06-01', url: 'javascript:alert(2)', notes },
  ] } });
  const log = modal.locator('.changelog');
  await expect(log).toContainText('[script](javascript:alert(1))');
  await expect(log).toContainText('[plain](http://example.com/)');
  await expect(log).toContainText('<img src=x onerror="window.pwned=1">');
  await expect(log.locator('img')).toHaveCount(0);
  await expect(log.locator('a')).toHaveCount(1); // only the https link; the version's javascript: url is no link either
  await expect(log.locator('a')).toHaveAttribute('href', 'https://example.com/');
  await expect(log.locator('h5')).toHaveText('Fixes');
  await expect(log.locator('p em')).toHaveText('italic');
  await expect(modal.locator('h3')).toContainText('0.10.4 → 0.10.5');
  expect(await page.evaluate(() => window.pwned)).toBeUndefined();
});

test('an indented item is nested under its parent, and left-out releases link to GitHub', async ({ page }) => {
  const notes = '- Parent item\n  - first child\n  - second child\n- Next item';
  const modal = await open(page, { status: 200, body: { from: '0.9.0', latest: '0.10.5', more: true,
    releasesUrl: 'https://github.com/ersinkoc/phonebox/releases', releases: [
      { version: '0.10.5', date: '2026-06-01', url: 'https://github.com/ersinkoc/phonebox/releases/tag/v0.10.5', notes },
    ] } });
  const log = modal.locator('.changelog');
  await expect(log.locator(':scope > div > ul > li')).toHaveCount(2);
  await expect(log.locator(':scope > div > ul > li').first().locator('ul > li')).toHaveText(['first child', 'second child']);
  const older = log.locator('p.hint a');
  await expect(older).toHaveText('Older releases are on GitHub');
  await expect(older).toHaveAttribute('href', 'https://github.com/ersinkoc/phonebox/releases');
  await expect(older).toHaveAttribute('rel', 'noopener noreferrer');
});

test('without left-out releases there is no GitHub line', async ({ page }) => {
  const modal = await open(page, { status: 200, body: { from: '0.10.4', latest: '0.10.5', more: false,
    releasesUrl: 'https://github.com/ersinkoc/phonebox/releases', releases: [
      { version: '0.10.5', date: '2026-06-01', url: null, notes: '- one' },
    ] } });
  await expect(modal.locator('.changelog li')).toHaveText(['one']);
  await expect(modal.locator('.changelog p.hint')).toHaveCount(0);
});

test('a failure says so in the dialog, in the interface language', async ({ page }) => {
  const modal = await open(page, { status: 502, body: { error: 'GitHub did not answer.' } });
  await expect(modal).toBeVisible();
  await expect(modal.locator('.changelog')).toContainText("Couldn't load the release notes.");
  await expect(modal.locator('.changelog')).not.toContainText('GitHub did not answer.');
});

test('the dialog fits a phone screen and scrolls', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 568 });
  const long = Array.from({ length: 40 }, (_, i) => `- Item ${i} with \`some code\` and a long https://example.com/a/very/long/path/that/must/wrap/${'x'.repeat(60)}`).join('\n');
  const modal = await open(page, { status: 200, body: { from: '0.10.4', latest: '0.10.5', releases: [
    { version: '0.10.5', date: '2026-06-01', url: 'https://github.com/ersinkoc/phonebox/releases/tag/v0.10.5', notes: long },
  ] } });
  const box = modal.locator('.modal-box');
  await expect(box.locator('li')).toHaveCount(40);
  const size = await box.evaluate((e) => ({ scroll: e.scrollHeight, client: e.clientHeight, width: e.scrollWidth, cw: e.clientWidth }));
  expect(size.scroll).toBeGreaterThan(size.client);
  expect(size.width).toBeLessThanOrEqual(size.cw);
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
});

test.describe('west of UTC', () => {
  test.use({ timezoneId: 'America/Argentina/Buenos_Aires', locale: 'en-US' });
  test('a CHANGELOG date shows its own day, not the day before', async ({ page }) => {
    const modal = await open(page);
    await expect(modal.locator('.changelog h4').first()).toContainText('6/2/2026');
  });
});

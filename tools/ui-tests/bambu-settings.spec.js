// The Bambu Lab printers card in Settings: the first Test only reads the printer's certificate (the page shows and pins
// it), the second goes with the code to that certificate; a changed certificate is pinned only on the user's press, which
// does not test again (the agent would check the saved pin), and a printer's live error says which kind it is.
const { test, expect } = require('@playwright/test');

const OLD = 'a'.repeat(64), NEW = 'b'.repeat(64);

const config = (printers) => ({
  display: { language: 'en', theme: 'default' },
  pages: [],
  bambu: { enabled: true, printers },
});

async function open(page, cfg) {
  await page.goto('/panel/style.css');
  await page.evaluate((c) => localStorage.setItem('pb-demo-config', JSON.stringify(c)), cfg);
  await page.goto('/settings/#general');
  await page.evaluate(() => {
    const real = window.fetch;
    window.__tests = [];
    window.__answer = null;
    window.__live = { enabled: true, printers: [] };
    const json = (body) => new Response(JSON.stringify(body), { headers: { 'Content-Type': 'application/json' } });
    window.fetch = async (input, init) => {
      const url = String(input);
      if (url.endsWith('/api/bambu/test')) { window.__tests.push(JSON.parse(init.body)); return json(window.__answer); }
      if (url.endsWith('/api/bambu')) return json(window.__live);
      return real(input, init);
    };
  });
}

const row = (page) => page.locator('#bambuPrinters .bambu-printer').first();

test('the first Test reads the certificate, and the second sends the code to it', async ({ page }) => {
  await open(page, config([{ name: 'X2D', host: '192.168.1.20', serial: '01P00A123456789' }]));
  await row(page).locator('input[type="password"]').fill('12345678');
  await page.evaluate((fp) => { window.__answer = { ok: false, errorKind: 'unpinned', fingerprint: fp }; }, OLD);
  await row(page).getByRole('button', { name: 'Test', exact: true }).click();
  await expect(row(page).locator('.bambu-state')).toHaveText(/^Certificate read and shown below; nothing else was sent/);
  await expect(row(page).locator('code')).toHaveText(OLD);
  await page.evaluate((fp) => { window.__answer = { ok: true, errorKind: null, fingerprint: fp }; }, OLD);
  await row(page).getByRole('button', { name: 'Test', exact: true }).click();
  await expect(row(page).locator('.bambu-state')).toHaveText('Connected, certificate pinned. Save to keep it.');
  const sent = await page.evaluate(() => window.__tests);
  expect(sent.map((s) => s.fingerprint ?? null)).toEqual([null, OLD]);
  expect(sent[1].accessCode).toBe('12345678');
});

test('pinning a changed certificate does not test again', async ({ page }) => {
  await open(page, config([{ name: 'X2D', host: '192.168.1.20', serial: '01P00A123456789', fingerprint: OLD, accessCodeSet: true }]));
  await page.evaluate((fp) => { window.__answer = { ok: false, errorKind: 'pinChanged', fingerprint: fp }; }, NEW);
  await row(page).getByRole('button', { name: 'Test', exact: true }).click();
  const repin = row(page).getByRole('button', { name: 'Pin the new certificate' });
  await expect(repin).toBeVisible();
  await repin.click();
  await expect(row(page).locator('code')).toHaveText(NEW);
  await expect(row(page).locator('.bambu-state')).toHaveText('New certificate pinned. Save, then press Test to check it.');
  await expect(repin).toBeHidden();
  expect(await page.evaluate(() => window.__tests.length)).toBe(1);
});

test('a changed certificate and another failure of the secure connection are told apart', async ({ page }) => {
  await open(page, config([
    { name: 'X2D', host: '192.168.1.20', serial: '01P00A123456789', fingerprint: OLD, accessCodeSet: true },
    { name: 'A1', host: '192.168.1.21', serial: '03919A000000000', fingerprint: NEW, accessCodeSet: true },
  ]));
  await page.evaluate(() => {
    window.__live = { enabled: true, printers: [
      { name: 'X2D', state: 'error', errorKind: 'pinChanged', updated: null, job: null },
      { name: 'A1', state: 'error', errorKind: 'tls', updated: null, job: null },
    ] };
  });
  const states = page.locator('#bambuPrinters .bambu-state');
  await expect(states.nth(0)).toHaveText("The printer's certificate is not the pinned one. Press Test in Settings again.");
  await expect(states.nth(1)).toHaveText(/^A secure connection to the printer could not be made/);
});

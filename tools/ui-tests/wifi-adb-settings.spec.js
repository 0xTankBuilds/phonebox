// Settings › Phone connection › Wi-Fi ADB (#1213): pairing sends the address and the code once and clears the code field,
// connecting sends the address alone, every field is disabled until the agent answers, and the agent's kinds of error
// are shown in the page's language (the agent never sends adb's own text).
const { test, expect } = require('@playwright/test');

async function open(page, language = 'en') {
  await page.goto('/panel/style.css');
  await page.evaluate((language) => localStorage.setItem('pb-demo-config',
    JSON.stringify({ display: { language, theme: 'default' }, pages: [] })), language);
  await page.goto('/settings/#s/system/conn');
  await page.evaluate(() => {
    const real = window.fetch;
    window.__sent = [];
    window.__answer = { status: 200, body: { ok: true } };
    window.__hold = null;
    window.fetch = async (input, init) => {
      const url = String(input);
      if (!url.includes('/api/adb/wifi/')) return real(input, init);
      window.__sent.push({ url, body: JSON.parse(init.body) });
      if (window.__hold) await window.__hold;
      const a = window.__answer;
      return new Response(JSON.stringify(a.body), { status: a.status, headers: { 'Content-Type': 'application/json' } });
    };
  });
  await expect(page.locator('#wifiAdbPair')).toBeVisible();
}

test('pairing sends the address and code once, clears the code and starts the connection address off', async ({ page }) => {
  await open(page);
  await expect(page.locator('#wifiAdbCode')).toHaveAttribute('type', 'text');
  await page.fill('#wifiAdbPairAddress', ' 192.168.1.20:37000 ');
  await page.fill('#wifiAdbCode', '246810');
  await page.click('#wifiAdbPair');
  await expect(page.locator('#wifiAdbStatus')).toHaveText(/^Paired\./);
  const sent = await page.evaluate(() => window.__sent);
  expect(sent).toEqual([{ url: '/api/adb/wifi/pair', body: { address: '192.168.1.20:37000', code: '246810' } }]);
  await expect(page.locator('#wifiAdbCode')).toHaveValue('');
  await expect(page.locator('#wifiAdbAddress')).toHaveValue('192.168.1.20:');
});

test('connecting sends the address alone, and every field waits for the answer', async ({ page }) => {
  await open(page);
  await page.fill('#wifiAdbCode', '135799');
  await page.fill('#wifiAdbAddress', '192.168.1.20:41000');
  await page.evaluate(() => { window.__hold = new Promise((resolve) => { window.__release = resolve; }); });
  await page.click('#wifiAdbConnect');
  await expect(page.locator('#wifiAdbStatus')).toHaveText('Waiting for ADB…');
  for (const id of ['wifiAdbPairAddress', 'wifiAdbCode', 'wifiAdbPair', 'wifiAdbAddress', 'wifiAdbConnect'])
    await expect(page.locator('#' + id)).toBeDisabled();
  // Enter in a disabled field does nothing either: one request at a time
  await page.evaluate(() => document.getElementById('wifiAdbAddress').dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' })));
  await page.evaluate(() => window.__release());
  await expect(page.locator('#wifiAdbStatus')).toHaveText(/^Connected\./);
  for (const id of ['wifiAdbPairAddress', 'wifiAdbCode', 'wifiAdbPair', 'wifiAdbAddress', 'wifiAdbConnect'])
    await expect(page.locator('#' + id)).toBeEnabled();
  const sent = await page.evaluate(() => window.__sent);
  expect(sent).toEqual([{ url: '/api/adb/wifi/connect', body: { address: '192.168.1.20:41000' } }]);
  await expect(page.locator('#wifiAdbCode')).toHaveValue('135799'); // a connect leaves a typed code alone
});

test('the agent\'s kinds of error read as short messages, and anything else as a plain failure', async ({ page }) => {
  await open(page);
  const cases = [
    ['pair', 'wrongCode', /^Wrong code, or the pairing dialog was closed\./],
    ['pair', 'unreachable', /^The phone did not answer at that address\./],
    ['pair', 'code', /^Enter the six-digit pairing code/],
    ['connect', 'notPaired', /^The phone refused the connection\. Pair this computer first\./],
    ['connect', 'busy', /^Another Wi-Fi ADB request is still running\./],
    ['connect', 'adb', /^ADB is unavailable\./],
    ['pair', '<img src=x>', /^Pairing failed\./],
    ['connect', undefined, /^Connection failed\./],
  ];
  for (const [action, errorKind, text] of cases) {
    await page.evaluate((errorKind) => { window.__answer = { status: 400, body: { ok: false, errorKind, error: 'adb said: 246810' } }; }, errorKind);
    await page.fill('#wifiAdbPairAddress', '192.168.1.20:37000');
    await page.fill('#wifiAdbCode', '246810');
    await page.fill('#wifiAdbAddress', '192.168.1.20:41000');
    await page.click(action === 'pair' ? '#wifiAdbPair' : '#wifiAdbConnect');
    await expect(page.locator('#wifiAdbStatus')).toHaveText(text);
    await expect(page.locator('#wifiAdbStatus')).not.toContainText('246810');
  }
  await page.evaluate(() => { window.fetch = () => Promise.reject(new TypeError('offline')); });
  await page.click('#wifiAdbConnect');
  await expect(page.locator('#wifiAdbStatus')).toHaveText('Could not reach the agent.');
});

test('the section and its messages are translated', async ({ page }) => {
  await open(page, 'de');
  await expect(page.locator('[data-i18n="s.conn.wifiAdb"]')).toHaveText('ADB über WLAN');
  await expect(page.locator('#wifiAdbPair')).toHaveText('Koppeln');
  await page.evaluate(() => { window.__answer = { status: 400, body: { ok: false, errorKind: 'wrongCode' } }; });
  await page.fill('#wifiAdbPairAddress', '192.168.1.20:37000');
  await page.fill('#wifiAdbCode', '246810');
  await page.click('#wifiAdbPair');
  await expect(page.locator('#wifiAdbStatus')).toHaveText(/^Falscher Code/);
});

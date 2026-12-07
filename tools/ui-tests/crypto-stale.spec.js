const { test, expect } = require('@playwright/test');

// A panel that starts before its network is up shows the prices it cached last time. Those must be refreshed as soon
// as the network answers (the one-minute retry), not after the widget's whole five-minute interval.
const markets = (price) => [{ id: 'bitcoin', symbol: 'btc', current_price: price, price_change_percentage_24h: 1.5,
  sparkline_in_7d: { price: [1, 2, 3] } }];

test('crypto refreshes stale cached prices once the network is back', async ({ page }) => {
  await page.clock.install();
  await page.addInitScript((stale) => {
    const config = JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [],
      pages: [{ id: 'crypto-test', title: 'Crypto', widgets: [
        { id: 'prices', type: 'crypto', x: 0, y: 0, w: 12, h: 6, options: { coins: ['bitcoin'] } },
      ] }] });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
    localStorage.setItem('nc:cg:usd:bitcoin', JSON.stringify({ at: Date.now() - 3600e3, data: stale }));
  }, markets(11));
  let online = false;
  await page.route('https://api.coingecko.com/**', (route) => (online
    ? route.fulfill({ json: markets(250), headers: { 'Access-Control-Allow-Origin': '*' } })
    : route.abort()));
  await page.route('**/proxy?**', (route) => route.abort());
  await page.goto('/panel/');
  const price = page.locator('[data-id="crypto-test"] .fx-v');
  await expect(price).toHaveText('11.00');
  online = true;
  // just past the one-minute retry: a longer jump would also run out the 10 s deadline of the request it starts
  // before the (real-time) answer arrives
  await page.clock.runFor(61_000);
  await expect(price).toHaveText('250.00');
});

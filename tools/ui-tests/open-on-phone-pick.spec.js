// Open on phone for the phones ticked in the arrow's list (#1320). Against the web demo, with /api/phones answered by
// two connected phones and a third one that left a while ago.
const { test, expect } = require('@playwright/test');

async function settings(page, phones) {
  await page.goto('/settings/#pages');
  await page.waitForFunction(() => typeof cfg === 'object' && cfg && typeof refreshOpenPhonePick === 'function');
  await page.evaluate(async (phones) => {
    const original = window.fetch;
    window.__gotos = [];
    window.fetch = (url, init) => {
      const u = String(url);
      if (u === '/api/phones') {
        const now = Date.now();
        return Promise.resolve(Response.json(phones.map((p) => ({ ...p, lastSeen: now - p.ago }))));
      }
      if (u.startsWith('/api/goto/')) window.__gotos.push(u);
      return original(url, init);
    };
    await refreshOpenPhonePick();
  }, phones);
}

const TWO = [
  { id: 'tablet01', model: 'samsung SM-X200', ago: 2000, via: 'Wi-Fi', name: null, pages: null },
  { id: 'phone02', model: 'Pixel 8', ago: 3000, via: 'Wi-Fi', name: 'Desk phone', pages: null },
  { id: 'gone03', model: 'Moto G', ago: 600000, via: 'Wi-Fi', name: null, pages: null },
];

test('the arrow lists the connected phones and Open on phone switches only the ticked ones', async ({ page }) => {
  await settings(page, TWO);
  const pick = page.locator('#openPhonePick');
  await expect(pick).toBeVisible();
  await pick.click();
  const menu = page.locator('#openPhoneMenu');
  await expect(menu).toBeVisible();
  await expect(menu.getByRole('checkbox')).toHaveCount(2); // the phone seen ten minutes ago is not offered
  await expect(menu.getByText('With none ticked, it opens on every connected phone.')).toBeVisible();
  await menu.getByRole('checkbox', { name: 'Desk phone' }).check();
  await expect(menu.getByText('With none ticked, it opens on every connected phone.')).toBeHidden();

  await page.locator('#openPhone').click();
  await expect.poll(() => page.evaluate(() => window.__gotos)).toHaveLength(1);
  const [url] = await page.evaluate(() => window.__gotos);
  expect(new URL(url, 'http://x').searchParams.getAll('device')).toEqual(['phone02']);
});

test('with nothing ticked Open on phone switches every phone, as before', async ({ page }) => {
  await settings(page, TWO);
  await page.locator('#openPhone').click();
  await expect.poll(() => page.evaluate(() => window.__gotos)).toHaveLength(1);
  const [url] = await page.evaluate(() => window.__gotos);
  expect(new URL(url, 'http://x').searchParams.getAll('device')).toEqual([]);
});

test('with one phone connected there is no arrow', async ({ page }) => {
  await settings(page, TWO.slice(0, 1));
  await expect(page.locator('#openPhone')).toBeVisible();
  await expect(page.locator('#openPhonePick')).toBeHidden();
});

test('a click outside closes the list', async ({ page }) => {
  await settings(page, TWO);
  await page.locator('#openPhonePick').click();
  await expect(page.locator('#openPhoneMenu')).toBeVisible();
  await page.locator('#hdr h1').click();
  await expect(page.locator('#openPhoneMenu')).toBeHidden();
  await expect(page.locator('#openPhonePick')).toHaveAttribute('aria-expanded', 'false');
});

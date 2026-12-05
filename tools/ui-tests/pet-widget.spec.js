const { test, expect } = require('@playwright/test');

// The Pet widget on the panel (web demo): it draws at any size, takes its colours from its options, reacts to a tap,
// animates only while it is on screen, and keeps still when the system asks for reduced motion.
const QUIET = { reactAi: false, reactPc: false, reactCi: false, reactMusic: false, reactQuota: false };

async function layout(page, pages) {
  await page.goto('/panel/');
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], pages }));
  }, pages);
  await page.reload();
}
const pet = (id, options = {}, size = { x: 0, y: 0, w: 6, h: 6 }) => ({ id, type: 'pet', ...size, options });

test('draws small and large without errors, in the colours of its options', async ({ page }) => {
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  page.on('console', (m) => {
    if (m.type() !== 'error') return;
    // The panel's default demo also asks the public weather API; a shared CI runner can get a 429 there.
    // That is outside this pet-widget test, so do not fail this test on that one external response.
    const externalRateLimit = /429 \(Too Many Requests\)/.test(m.text()) && m.location().url.includes('api.open-meteo.com');
    if (!externalRateLimit) errors.push(m.text());
  });
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [
    pet('big', { ...QUIET, color: '#ff8800', eyeColor: '#2233ff', mouthColor: '#aa0011' }),
    pet('small', QUIET, { x: 6, y: 0, w: 2, h: 2 }),
  ] }]);
  const pets = page.locator('.w-pet');
  await expect(pets).toHaveCount(2);
  for (const i of [0, 1]) {
    const box = await pets.nth(i).locator('svg').boundingBox();
    expect(box.width).toBeGreaterThan(20);
    expect(box.height).toBeGreaterThan(20);
  }
  const big = pets.nth(0);
  await expect(big.locator('stop').nth(1)).toHaveAttribute('stop-color', '#ff8800');
  await expect(big.locator('.pt-pupil').first()).toHaveAttribute('fill', '#2233ff');
  await expect(big.locator('.pt-brow').first()).toHaveAttribute('stroke', '#2233ff');
  await expect(big.locator('.pt-mouth')).toHaveAttribute('stroke', '#aa0011');
  // the mouth has its own colour: without it, it stays dark whatever the eyes are
  await expect(pets.nth(1).locator('.pt-mouth')).toHaveAttribute('stroke', '#111111');
  // two pets on one page do not share a gradient
  const ids = await pets.locator('radialGradient').evaluateAll((g) => g.map((x) => x.id));
  expect(new Set(ids).size).toBe(2);
  // a bad colour falls back to the default instead of breaking the drawing
  await expect(pets.nth(1).locator('stop').nth(1)).toHaveAttribute('stop-color', '#4ade80');
  await expect(big).toHaveAttribute('data-running', '1');
  expect(errors).toEqual([]);
});

test('a tap changes its face, then it goes back to its own mood', async ({ page }) => {
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', QUIET)] }]);
  const w = page.locator('.w-pet');
  await expect(w).toHaveAttribute('data-reason', 'free');
  await w.locator('svg').click();
  await expect(w).toHaveAttribute('data-reason', 'touch');
  expect(['happy', 'love', 'surprised']).toContain(await w.getAttribute('data-mood'));
  await expect(w).toHaveAttribute('data-reason', 'free', { timeout: 4000 });
});

test('reacts to the demo computer: a waiting AI session wins over everything else it sees', async ({ page }) => {
  // the demo has a Claude Code session waiting for a file edit to be approved, other sessions working, and music
  // playing; with every reaction on, the waiting session is what shows
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', {}), pet('b', { reactAi: false }, { x: 6, y: 0, w: 6, h: 6 })] }]);
  const [all, noAi] = [page.locator('.w-pet').nth(0), page.locator('.w-pet').nth(1)];
  await expect(all).toHaveAttribute('data-reason', 'ai-waiting', { timeout: 8000 });
  await expect(all).toHaveAttribute('data-mood', 'surprised');
  // with the AI reactions off, the same computer shows the next thing down the list
  await expect(noAi).not.toHaveAttribute('data-reason', /^ai-/, { timeout: 8000 });
  await expect(noAi).not.toHaveAttribute('data-reason', 'free');
});

test('animates only on the page on screen', async ({ page }) => {
  await layout(page, [
    { id: 'one', title: 'One', enabled: true, widgets: [pet('a', QUIET)] },
    { id: 'two', title: 'Two', enabled: true, widgets: [pet('b', QUIET)] },
  ]);
  const [a, b] = [page.locator('.w-pet').nth(0), page.locator('.w-pet').nth(1)];
  await expect(a).toHaveAttribute('data-running', '1');
  await expect(b).not.toHaveAttribute('data-running', '1');
  const shape = () => b.locator('.pt-blob').getAttribute('d');
  const before = await shape();
  await page.waitForTimeout(300);
  expect(await shape()).toBe(before);
  await page.evaluate(async () => (await import('/panel/main.js')).goPage(1, true));
  await expect(b).toHaveAttribute('data-running', '1', { timeout: 3000 });
  await expect(a).toHaveAttribute('data-running', '0', { timeout: 3000 });
  await expect.poll(shape).not.toBe(before);
});

test('keeps still with reduced motion, but still changes its face', async ({ page }) => {
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', QUIET)] }]);
  const w = page.locator('.w-pet');
  await expect(w).toHaveAttribute('data-still', '1');
  await expect(w).toHaveAttribute('data-running', 'still');
  const shape = () => w.locator('.pt-blob').getAttribute('d');
  const before = await shape();
  await page.waitForTimeout(400);
  expect(await shape()).toBe(before);
  const mouth = await w.locator('.pt-mouth').getAttribute('d');
  await w.locator('svg').click();
  await expect(w).toHaveAttribute('data-reason', 'touch');
  expect(await w.locator('.pt-mouth').getAttribute('d')).not.toBe(mouth);
});

test('with something playing it puts on headphones and listens, and takes them off when it stops', async ({ page }) => {
  // the demo's player is playing; only the audio reaction is on
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', { ...QUIET, reactMusic: true })] }]);
  const w = page.locator('.w-pet');
  await expect(w).toHaveAttribute('data-reason', 'music', { timeout: 8000 });
  await expect(w).toHaveAttribute('data-mood', 'headphones');
  await expect.poll(async () => +(await w.locator('.pt-phones').getAttribute('opacity'))).toBe(1);
  expect(await w.locator('.pt-band').getAttribute('d')).toMatch(/^M[\d.]+,[\d.]+ C/);
  await page.evaluate(() => fetch('/api/media/playpause', { method: 'POST' }));
  await expect(w).not.toHaveAttribute('data-reason', 'music', { timeout: 8000 });
  await expect.poll(async () => +(await w.locator('.pt-phones').getAttribute('opacity'))).toBe(0);
});

test('the pet is a button: Enter or Space on it does what a tap does', async ({ page }) => {
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', QUIET)] }]);
  const w = page.locator('.w-pet');
  const svg = w.locator('.pet-svg');
  await expect(svg).toHaveAttribute('role', 'button');
  await expect(svg).toHaveAttribute('aria-label', /.+/);
  await svg.focus();
  await page.keyboard.press('Enter');
  await expect(w).toHaveAttribute('data-reason', 'touch');
  await expect(w).toHaveAttribute('data-reason', 'free', { timeout: 4000 });
  const scroll = await page.evaluate(() => document.scrollingElement.scrollTop);
  await page.keyboard.press(' ');
  await expect(w).toHaveAttribute('data-reason', 'touch');
  expect(await page.evaluate(() => document.scrollingElement.scrollTop)).toBe(scroll);
});

test('an activation with no pointer behind it (a screen reader) is a tap too', async ({ page }) => {
  await layout(page, [{ id: 'p', title: 'P', enabled: true, widgets: [pet('a', QUIET)] }]);
  const w = page.locator('.w-pet');
  await w.locator('.pet-svg').evaluate((svg) => svg.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 0 })));
  await expect(w).toHaveAttribute('data-reason', 'touch');
  await expect(w).toHaveAttribute('data-reason', 'free', { timeout: 4000 });
  await w.locator('.pet-svg').click();
  await expect(w).toHaveAttribute('data-reason', 'touch');
});

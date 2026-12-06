const { test, expect } = require('@playwright/test');

// The Equalizer widget (Linux with PipeWire): ten faders and an on/off button over the agent's
// /api/controls/command/equalizer. Elsewhere the agent says it is unavailable and the widget shows that. Like the other
// widgets that control the computer, the phone may change it only with the widget's "control" option ticked.
async function show(page, os, { control = true, language = 'en', on = false } = {}) {
  await page.addInitScript(([os, on]) => { window.__demoOs = os; window.__demoEqOn = on; }, [os, on]);
  await page.goto('/panel/style.css');
  await page.evaluate(([control, language]) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], display: { language },
      pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'eq', type: 'equalizer', x: 0, y: 0, w: 12, h: 6, options: control ? { control: true } : {} }] }] }));
  }, [control, language]);
  await page.goto('/panel/');
}
const state = (page) => page.evaluate(async () => (await (await fetch('/agent/api/controls/state')).json()).equalizer);
const command = (page, query) => page.evaluate(async (q) => (await fetch('/agent/api/controls/command/equalizer?' + q, { method: 'POST' })).json(), query);

test('the equalizer says it is Linux-only on Windows', async ({ page }) => {
  await show(page, 'windows');
  await expect(page.getByText('The equalizer is available on Linux only', { exact: true })).toBeVisible();
  await expect(page.getByRole('slider')).toHaveCount(0);
});

test('the equalizer turns on, moves a band and resets on Linux', async ({ page }) => {
  await show(page, 'linux');
  await expect(page.getByText('Equalizer off', { exact: true })).toBeVisible();
  await expect(page.getByRole('slider')).toHaveCount(10);
  await page.getByRole('button', { name: 'Turn on', exact: true }).click();
  await expect(page.getByText('Equalizer on', { exact: true })).toBeVisible();
  const band = page.getByRole('slider', { name: '1000 Hz', exact: true });
  await band.focus(); await band.press('ArrowRight'); await band.press('ArrowRight');
  // half-dB steps: two presses are +1 dB, sent to the agent in tenths of a dB
  await expect.poll(async () => (await state(page)).gains[5]).toBe(1);
  await page.getByRole('button', { name: 'Reset', exact: true }).click();
  await expect.poll(async () => (await state(page)).gains[5]).toBe(0);
  await page.getByRole('button', { name: 'Turn off', exact: true }).click();
  await expect(page.getByText('Equalizer off', { exact: true })).toBeVisible();
});

test('a fader tells assistive technology its gain in dB, not the half-dB count', async ({ page }) => {
  await show(page, 'linux');
  const band = page.getByRole('slider', { name: '1000 Hz', exact: true });
  await expect(band).toHaveAttribute('aria-valuetext', '0 dB');
  await band.focus(); await band.press('ArrowRight'); await band.press('ArrowRight'); await band.press('ArrowRight');
  await expect(band).toHaveValue('3');
  await expect(band).toHaveAttribute('aria-valuetext', '+1.5 dB');
  await band.press('Home');
  await expect(band).toHaveAttribute('aria-valuetext', '-12 dB');
});

test('without the control option the phone cannot turn it on or change it, and the agent refuses too', async ({ page }) => {
  await show(page, 'linux', { control: false });
  await expect(page.getByText('Equalizer off', { exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Turn on', exact: true })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Reset', exact: true })).toBeDisabled();
  await expect(page.getByRole('slider', { name: '1000 Hz', exact: true })).toBeDisabled();
  for (const q of ['op=on', 'op=band&id=5&value=10', 'op=reset']) {
    const r = await command(page, q);
    expect(r.ok, q).toBe(false);
    expect(r.error).toContain('equalizer');
  }
  expect((await state(page)).enabled).toBe(false);
  expect((await command(page, 'op=off')).ok).toBe(true); // turning it off is always allowed
});

test('a read-only equalizer that is turned off from the phone cannot be turned back on', async ({ page }) => {
  await show(page, 'linux', { control: false, on: true });
  const off = page.getByRole('button', { name: 'Turn off', exact: true });
  await expect(off).toBeEnabled();
  await off.click();
  await expect(page.getByRole('button', { name: 'Turn on', exact: true })).toBeDisabled();
  expect((await state(page)).enabled).toBe(false);
});

test('the agent keeps a band in half-dB steps, a midpoint going to the even step', async ({ page }) => {
  await show(page, 'linux');
  // value is tenths of a dB: 7 -> 0.5 dB, 10 -> 1 dB, 25 -> 2.5 dB, 75 -> 7.5 dB, 125 would be out of range
  for (const [value, gain] of [[7, 0.5], [10, 1], [12, 1], [13, 1.5], [-7, -0.5], [-120, -12]]) {
    expect((await command(page, `op=band&id=3&value=${value}`)).ok).toBe(true);
    expect((await state(page)).gains[3], `value ${value}`).toBe(gain);
  }
  expect((await command(page, 'op=band&id=3&value=121')).ok).toBe(false);
  expect((await command(page, 'op=band&id=10&value=5')).ok).toBe(false);
});

test('the vertical faders still rise upwards in an Arabic (right-to-left) interface', async ({ page }) => {
  await show(page, 'linux', { language: 'ar' });
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
  const faders = page.locator('.deck-eq-band input[type="range"]');
  await expect(faders).toHaveCount(10);
  // the right-to-left rule for sliders (direction: ltr) must not win over the vertical faders' own direction
  expect(await faders.first().evaluate((e) => getComputedStyle(e).direction)).toBe('rtl');
  expect(await faders.first().evaluate((e) => getComputedStyle(e).writingMode)).toBe('vertical-lr');
});

test('the PipeWire-missing message and the control option are translated in every language', () => {
  // the agent's message goes through the panel's PANEL table (empty() calls tp()), and the option label through the
  // catalog: neither can be left in English in any of the 23 interface languages
  const fs = require('fs'), path = require('path');
  const dir = path.join(__dirname, '..', '..', 'android', 'app', 'src', 'main', 'assets', 'www');
  const files = fs.readdirSync(dir).filter((f) => /^locale-(?!zz-|workbuddy).*\.js$/.test(f));
  for (const key of ['The equalizer needs PipeWire (pipewire, pw-cli, pw-dump and pactl)', 'Allow turning the equalizer on and changing it from the phone']) {
    const values = [];
    for (const f of files) {
      const text = fs.readFileSync(path.join(dir, f), 'utf8');
      for (const m of text.matchAll(new RegExp('^\\s*"' + key.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '": "((?:[^"\\\\]|\\\\.)*)",?$', 'gm'))) values.push(m[1]);
    }
    expect(values.length, key).toBe(23);
    expect(values.filter((v) => v === key), key).toEqual([]);
  }
});

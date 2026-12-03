// Weather: relative humidity after the feels-like temperature, behind a widget option that is off by default (#977).
// It comes from the same Open-Meteo request; a forecast without the field shows nothing rather than "--" or NaN.
const { test, expect } = require('@playwright/test');

const FORECAST = (current) => ({
  current: { temperature_2m: 12.4, apparent_temperature: 10.2, weather_code: 0, is_day: 1, ...current },
  hourly: { time: [], temperature_2m: [], weather_code: [], precipitation_probability: [], is_day: [] },
  daily: { time: ['2026-01-01'], weather_code: [0], temperature_2m_max: [15], temperature_2m_min: [5] },
});

async function open(page, options, current = { relative_humidity_2m: 78.4 }) {
  page.asked = [];
  await page.route('https://api.open-meteo.com/**', (route) => { page.asked.push(route.request().url()); return route.fulfill({ json: FORECAST(current) }); });
  await page.goto('/panel/style.css');
  await page.evaluate((options) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      weather: { city: 'Testville', lat: 1.5, lon: 2.5, unit: 'celsius', model: '' },
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 'wx', type: 'weather', x: 0, y: 0, w: 6, h: 3, options }] }],
    }));
  }, options);
  await page.goto('/panel/');
  const range = page.locator('.wx-range').first();
  await expect(range).toContainText('10');
  return range;
}

test('with the option on, the humidity follows the feels-like temperature', async ({ page }) => {
  const range = await open(page, { humidity: true });
  await expect(range).toContainText('💧 78%');
  expect(page.asked.some((u) => u.includes('relative_humidity_2m'))).toBe(true);
});

test('off by default: the widget looks as before', async ({ page }) => {
  const range = await open(page, {});
  await page.waitForTimeout(200);
  await expect(range).not.toContainText('💧');
});

test('a forecast without the field shows no humidity, not a placeholder', async ({ page }) => {
  const range = await open(page, { humidity: true }, {});
  await page.waitForTimeout(200);
  const text = await range.textContent();
  expect(text).not.toContain('💧');
  expect(text).not.toContain('NaN');
  expect(text).not.toContain('--');
});

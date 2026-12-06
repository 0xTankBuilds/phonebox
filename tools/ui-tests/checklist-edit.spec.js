const { test, expect } = require('@playwright/test');

// A Checklist's items edited on the phone (#1252): each add, rename or remove is one write to the agent (here the web
// demo, which keeps the same rules and versions), and the widget, its ticks and the saved settings follow it.
async function setup(page, { widgets, ticks = null } = {}) {
  await page.goto('/panel/style.css');
  await page.evaluate(({ widgets, ticks }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-version', '1');
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      display: { language: 'en', idleReturnSec: 0 },
      pages: [{ id: 'one', title: 'One', enabled: true, widgets: widgets || [
        { id: 'cl', type: 'checklist', x: 0, y: 0, w: 6, h: 6, options: { title: 'Shopping', items: ['Milk', 'Eggs', 'Bread'], daily: false } },
      ] }],
    }));
    if (ticks) localStorage.setItem('cl:one/cl', JSON.stringify({ day: new Date().toDateString(), ...ticks }));
  }, { widgets, ticks });
  await page.goto('/panel/');
  await expect(page.locator('.cl-i').first()).toBeVisible();
}

const savedItems = (page) => page.evaluate(() =>
  JSON.parse(localStorage.getItem('pb-demo-config')).pages[0].widgets.find((w) => w.id === 'cl').options.items);
const rowTexts = (page) => page.locator('.cl-i .cl-t');
const editorTexts = (page) => page.locator('.cl-ed-t');

async function openEditor(page) {
  await page.getByRole('button', { name: 'Edit the list' }).click();
  await expect(page.locator('.cl-edit')).toBeVisible();
}

test('items can be added, renamed and removed from the phone', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await setup(page);
  await openEditor(page);
  await expect(editorTexts(page)).toHaveText(['Milk', 'Eggs', 'Bread']);

  const add = page.getByPlaceholder('New item');
  await add.fill('  Butter ');
  await add.press('Enter');
  await expect(editorTexts(page)).toHaveText(['Milk', 'Eggs', 'Bread', 'Butter']);
  await expect(add).toHaveValue('');
  await expect(rowTexts(page)).toHaveText(['Milk', 'Eggs', 'Bread', 'Butter']);
  expect(await savedItems(page)).toEqual(['Milk', 'Eggs', 'Bread', 'Butter']);

  await editorTexts(page).nth(1).click();
  const entry = page.locator('.cl-ed-row.editing input');
  await expect(entry).toHaveValue('Eggs');
  await entry.fill('Brown eggs');
  await page.locator('.cl-ed-row.editing').getByRole('button', { name: 'Save' }).click();
  await expect(editorTexts(page)).toHaveText(['Milk', 'Brown eggs', 'Bread', 'Butter']);
  expect(await savedItems(page)).toEqual(['Milk', 'Brown eggs', 'Bread', 'Butter']);

  // Cancel leaves the item as it was
  await editorTexts(page).nth(0).click();
  await page.locator('.cl-ed-row.editing input').fill('Oat milk');
  await page.locator('.cl-ed-row.editing').getByRole('button', { name: 'Cancel' }).click();
  await expect(editorTexts(page)).toHaveText(['Milk', 'Brown eggs', 'Bread', 'Butter']);

  await page.getByRole('button', { name: 'Remove' }).nth(2).click();
  await expect(editorTexts(page)).toHaveText(['Milk', 'Brown eggs', 'Butter']);
  expect(await savedItems(page)).toEqual(['Milk', 'Brown eggs', 'Butter']);

  await page.getByRole('button', { name: 'Done' }).click();
  await expect(page.locator('.cl-edit')).toHaveCount(0);
  await expect(rowTexts(page)).toHaveText(['Milk', 'Brown eggs', 'Butter']);
  await expect(page.locator('.w-sub')).toHaveText('0 / 3');

  // the saved settings hold the list: it is still there after a reload
  await page.reload();
  await expect(rowTexts(page)).toHaveText(['Milk', 'Brown eggs', 'Butter']);
  expect(errors).toEqual([]);
});

test('Escape closes the editor', async ({ page }) => {
  await setup(page);
  await openEditor(page);
  await page.keyboard.press('Escape');
  await expect(page.locator('.cl-edit')).toHaveCount(0);
});

test('a list changed elsewhere is reported and reloaded, and the next change goes on top of it', async ({ page }) => {
  await setup(page);
  await openEditor(page);
  // another phone (or Settings) saves a new list while this editor is open
  await page.evaluate(() => {
    const c = JSON.parse(localStorage.getItem('pb-demo-config'));
    c.pages[0].widgets[0].options.items = ['Milk', 'Eggs', 'Bread', 'Jam'];
    c.pages[0].widgets[0].options.title = 'Groceries';
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
    localStorage.setItem('pb-demo-version', '7');
  });
  // the panel itself has not read the new settings yet
  await expect(page.locator('.w-checklist .w-title')).toContainText('Shopping');
  await page.getByRole('button', { name: 'Remove' }).nth(0).click();
  await expect(page.locator('#toast')).toContainText('The list was changed elsewhere');
  await expect(editorTexts(page)).toHaveText(['Milk', 'Eggs', 'Bread', 'Jam']);
  expect(await savedItems(page)).toEqual(['Milk', 'Eggs', 'Bread', 'Jam']);

  // the reloaded list carries the agent's version, so the same remove now goes through
  await page.getByRole('button', { name: 'Remove' }).nth(0).click();
  await expect(editorTexts(page)).toHaveText(['Eggs', 'Bread', 'Jam']);
  expect(await savedItems(page)).toEqual(['Eggs', 'Bread', 'Jam']);
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(rowTexts(page)).toHaveText(['Eggs', 'Bread', 'Jam']);
  // the change went over newer settings than the panel had: it reads them all, so the other change shows too
  await expect(page.locator('.w-checklist .w-title')).toContainText('Groceries');
});

test('a tick stays on its item when a row above it is removed here', async ({ page }) => {
  await setup(page, { ticks: { done: [2], items: ['Milk', 'Eggs', 'Bread'] } });
  const rows = page.locator('.cl-i');
  await expect(rows.nth(2)).toHaveClass(/done/);
  await openEditor(page);
  await page.getByRole('button', { name: 'Remove' }).nth(0).click();
  await expect(editorTexts(page)).toHaveText(['Eggs', 'Bread']);
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(rowTexts(page)).toHaveText(['Eggs', 'Bread']);
  await expect(rows.nth(0)).not.toHaveClass(/done/);
  await expect(rows.nth(1)).toHaveClass(/done/);
  await expect(page.locator('.w-sub')).toHaveText('1 / 2');
});

test('a renamed item keeps its tick, and a removed ticked twin takes only its own tick', async ({ page }) => {
  await setup(page, { widgets: [{ id: 'cl', type: 'checklist', x: 0, y: 0, w: 6, h: 6, options: { items: ['Stretch', 'Walk', 'Stretch'], daily: false } }],
    ticks: { done: [1, 2], items: ['Stretch', 'Walk', 'Stretch'] } });
  const rows = page.locator('.cl-i');
  await openEditor(page);
  await editorTexts(page).nth(1).click();
  await page.locator('.cl-ed-row.editing input').fill('Run');
  await page.locator('.cl-ed-row.editing input').press('Enter');
  await expect(editorTexts(page)).toHaveText(['Stretch', 'Run', 'Stretch']);
  await page.getByRole('button', { name: 'Remove' }).nth(2).click();
  await expect(editorTexts(page)).toHaveText(['Stretch', 'Run']);
  await page.getByRole('button', { name: 'Done' }).click();
  await expect(rows.nth(0)).not.toHaveClass(/done/);
  await expect(rows.nth(1)).toHaveClass(/done/);
  await expect(page.locator('.w-sub')).toHaveText('1 / 2');
});

test('ticks follow their items when the list was changed elsewhere', async ({ page }) => {
  await setup(page, { ticks: { done: [2], items: ['Milk', 'Eggs', 'Bread'] } });
  // Settings or another phone removed the first item; this phone loads the new list
  await page.evaluate(() => {
    const c = JSON.parse(localStorage.getItem('pb-demo-config'));
    c.pages[0].widgets[0].options.items = ['Eggs', 'Bread'];
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
    localStorage.setItem('pb-demo-version', '2');
  });
  await page.reload();
  const rows = page.locator('.cl-i');
  await expect(rowTexts(page)).toHaveText(['Eggs', 'Bread']);
  await expect(rows.nth(0)).not.toHaveClass(/done/);
  await expect(rows.nth(1)).toHaveClass(/done/);
});

test('the editor fits a landscape phone, and the widget inside a Smart Stack has no edit button', async ({ page }) => {
  await setup(page, { widgets: [
    { id: 'cl', type: 'checklist', x: 0, y: 0, w: 6, h: 6, options: { items: Array.from({ length: 12 }, (_, i) => `Item ${i + 1}`), daily: false } },
    { id: 'stk', type: 'stack', x: 6, y: 0, w: 6, h: 6, options: { interval: 0, widgets: [{ id: 'inner', type: 'checklist', enabled: true, options: { items: ['Inner'] } }] } },
  ] });
  await expect(page.locator('.cl-i .cl-t', { hasText: 'Inner' })).toBeVisible();
  await expect(page.locator('.cl-edit-b')).toHaveCount(1);
  await openEditor(page);
  const viewport = page.viewportSize();
  for (const target of [page.getByPlaceholder('New item'), page.getByRole('button', { name: 'Done' }), page.getByRole('button', { name: 'Add' })]) {
    const box = await target.boundingBox();
    expect(box && box.y >= 0 && box.y + box.height <= viewport.height && box.x + box.width <= viewport.width).toBe(true);
  }
  // twelve rows do not fit: the list scrolls inside the card
  expect(await page.locator('.cl-ed-list').evaluate((el) => el.scrollHeight > el.clientHeight)).toBe(true);
  // the app's full screen does not shrink for the keyboard (#1110): what is typed in stays in the top part of the screen
  const bottom = async (locator) => { const b = await locator.boundingBox(); return b.y + b.height; };
  expect(await bottom(page.getByPlaceholder('New item'))).toBeLessThanOrEqual(150);
  await page.locator('.cl-ed-list').evaluate((el) => { el.scrollTop = el.scrollHeight; });
  await editorTexts(page).last().click();
  const entry = page.locator('.cl-ed-row.editing input');
  await expect(entry).toHaveValue('Item 12');
  await expect(entry).toBeFocused();
  expect(await bottom(entry)).toBeLessThanOrEqual(150);
});

test('the add field keeps its focus while an item is saved, and a failed rename stays open', async ({ page }) => {
  await setup(page);
  await openEditor(page);
  const add = page.getByPlaceholder('New item');
  await add.fill('Butter');
  await add.press('Enter');
  await expect(editorTexts(page)).toHaveText(['Milk', 'Eggs', 'Bread', 'Butter']);
  await expect(add).toBeFocused();
  await expect(add).toBeEnabled();

  await page.evaluate(() => {
    const original = window.fetch;
    window.fetch = (url, init) => String(url).includes('/checklist?op=rename')
      ? Promise.resolve(new Response(JSON.stringify({ error: 'refused' }), { status: 400, headers: { 'Content-Type': 'application/json' } }))
      : original(url, init);
  });
  await editorTexts(page).nth(0).click();
  const entry = page.locator('.cl-ed-row.editing input');
  await entry.fill('Oat milk');
  await entry.press('Enter');
  await expect(page.locator('#toast')).toContainText('Could not save the change');
  await expect(entry).toHaveValue('Oat milk');
  await expect(page.locator('.cl-ed-row.editing').getByRole('button', { name: 'Save' })).toBeEnabled();
  expect(await savedItems(page)).toEqual(['Milk', 'Eggs', 'Bread', 'Butter']);
});

test('after a conflict reload, renaming a ticked item keeps its tick', async ({ page }) => {
  await setup(page, { ticks: { done: [2], items: ['Milk', 'Eggs', 'Bread'] } });
  await openEditor(page);
  // another phone removes Milk while this editor is open
  await page.evaluate(() => {
    const c = JSON.parse(localStorage.getItem('pb-demo-config'));
    c.pages[0].widgets[0].options.items = ['Eggs', 'Bread'];
    localStorage.setItem('pb-demo-config', JSON.stringify(c));
    localStorage.setItem('pb-demo-version', '7');
  });
  await page.getByRole('button', { name: 'Remove' }).nth(0).click(); // refused: the list changed, and it reloads
  await expect(editorTexts(page)).toHaveText(['Eggs', 'Bread']);
  await editorTexts(page).nth(1).click();
  await page.locator('.cl-ed-row.editing .cl-ed-in').fill('Toast');
  await page.locator('.cl-ed-row.editing .cl-ed-in').press('Enter');
  await expect(editorTexts(page)).toHaveText(['Eggs', 'Toast']);
  await page.getByRole('button', { name: 'Done' }).click();
  const rows = page.locator('.cl-i');
  await expect(rowTexts(page)).toHaveText(['Eggs', 'Toast']);
  await expect(rows.nth(0)).not.toHaveClass(/done/);
  await expect(rows.nth(1)).toHaveClass(/done/);
});

test('entries the agent skips (null, a list) are skipped on the panel too, so a remove finds its row', async ({ page }) => {
  await setup(page, { widgets: [{ id: 'cl', type: 'checklist', x: 0, y: 0, w: 6, h: 6,
    options: { title: 'Shopping', items: [null, 'Milk', ['x'], 'Eggs'], daily: false } }] });
  await expect(rowTexts(page)).toHaveText(['Milk', 'Eggs']);
  await openEditor(page);
  await page.getByRole('button', { name: 'Remove' }).nth(1).click();
  await expect(editorTexts(page)).toHaveText(['Milk']);
  expect(await savedItems(page)).toEqual(['Milk']);
});

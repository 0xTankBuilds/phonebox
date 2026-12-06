// The Settings index: every setting of the General section is reachable from a list that stays on screen,
// one setting is open at a time under a breadcrumb, a filter narrows that list without closing what is open,
// and the old section links (`#general`, `#pages`, …) keep showing every card they show today.
const { test, expect } = require('@playwright/test');

const generalCards = (page) => page.locator('#nav a[data-slug]');
const card = (page, slug) => page.locator(`#general .card[data-slug="${slug}"]`);

test('the index groups every general setting under its area', async ({ page }) => {
  await page.goto('/settings/#s/layout');
  const groups = page.locator('#nav .idx-group');
  await expect(groups).toHaveCount(6);
  await expect(page.locator('#nav .idx-title')).toHaveText([
    'Layout', 'Widgets & data', 'Connections', 'Device', 'AI agents', 'System',
  ]);
  await expect(generalCards(page)).toHaveCount(41);
  // One row per card in the DOM, and each row sits in the area its card declares.
  await expect(page.locator('#nav .idx-group[data-area="device"] a[data-slug]')).toHaveCount(9);
  await expect(page.locator('#nav a[data-slug="night"]')).toBeVisible();
});

test('every card declares its area, so a new card cannot drop out of the index', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  // `layout` is not a card area: its rows are the Pages, Shortcuts and Rules editors, which stay their own sections.
  const areas = ['data', 'connections', 'device', 'ai', 'system'];
  const strays = await page.evaluate((known) => [...document.querySelectorAll('#general .card')]
    .filter((c) => !known.includes(c.dataset.area))
    .map((c) => c.dataset.slug || c.id || c.textContent.trim().slice(0, 24)), areas);
  expect(strays).toEqual([]);
  // and the index holds one row for each of them, so none of those areas is a list of leftovers
  expect(await generalCards(page).count()).toBe(await page.locator('#general .card').count());
});

test('choosing a setting opens only that setting, under a breadcrumb', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await expect(card(page, 'display')).toBeVisible();
  // exactly one card open: a card the page hides per system (phone mic on macOS, device batteries) must not leak back in
  await expect(page.locator('#general .card:visible')).toHaveCount(1);
  await expect(card(page, 'night')).toBeHidden();
  await expect(card(page, 'kiosk')).toBeHidden();
  await expect(page.locator('#crumb')).toHaveText('Device › Display');
  await expect(page.locator('#nav a[data-slug="display"]')).toHaveClass(/on/);
});

test('a setting opens from the index without leaving it', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await page.locator('#nav a[data-slug="night"]').click();
  await expect(page).toHaveURL(/#s\/device\/night$/);
  await expect(card(page, 'night')).toBeVisible();
  await expect(card(page, 'display')).toBeHidden();
  await expect(page.locator('#nav a[data-slug="display"]')).toBeVisible();
});

test('the filter narrows the index and keeps the open setting open', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await page.locator('#idxFilter').fill('night');
  await expect(page.locator('#nav a[data-slug="night"]')).toBeVisible();
  await expect(page.locator('#nav a[data-slug="stocks"]')).toBeHidden();
  await expect(page.locator('#nav a[data-slug="display"]')).toBeHidden();
  await expect(card(page, 'display')).toBeVisible();
  await page.locator('#idxFilter').fill('');
  await expect(generalCards(page)).toHaveCount(41);
});

test('a filter with no match says so and keeps a way back', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await page.locator('#idxFilter').fill('zzzz');
  await expect(page.locator('#idxEmpty')).toBeVisible();
  await page.locator('#idxClear').click();
  await expect(page.locator('#idxEmpty')).toBeHidden();
  await expect(generalCards(page)).toHaveCount(41);
});

test('the old section links still show every card of the section', async ({ page }) => {
  for (const id of ['pages', 'shortcuts', 'rules', 'webhooks', 'advanced']) {
    await page.goto('/settings/#' + id);
    await expect(page.locator('#' + id)).toHaveClass(/on/);
    await expect(page.locator('#crumb')).toBeHidden();
    // a section route opens every card of its own section and none of General's
    await expect(page.locator('#general .card:visible')).toHaveCount(0);
  }
  await page.goto('/settings/#general');
  await expect(page.locator('#mqttCard')).toBeVisible();
  await expect(card(page, 'display')).toBeVisible();
  await expect(card(page, 'night')).toBeVisible();
  // focus mode must not leak into the section route: every card of the section is there, not one. The exact count is
  // platform-dependent (the macOS-only cards stay hidden elsewhere), so it is a floor.
  expect(await page.locator('#general .card:visible').count()).toBeGreaterThan(30);
  await expect(page.locator('#crumb')).toBeHidden();
  await page.goto('/settings/#pages');
  await expect(page.locator('#pages')).toHaveClass(/on/);
});

test('one Save still applies every setting', async ({ page }) => {
  await page.goto('/settings/#s/device/night');
  await expect(page.locator('#save')).toHaveCount(1);
  await expect(page.locator('#save')).toBeVisible();
});

test('on a narrow screen the index stacks above the setting instead of a fixed column', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 900 });
  await page.goto('/settings/#s/device/display');
  const idx = await page.locator('#nav').boundingBox();
  const main = await page.locator('main').boundingBox();
  expect(idx.y + idx.height).toBeLessThanOrEqual(main.y + 2);
  await expect(card(page, 'display')).toBeVisible();
});

// A seeded config: night on, LAN off and nothing else, so the index has to tell three different states apart.
const seeded = { display: { language: 'en', theme: 'default' }, pages: [], night: { enabled: true }, lan: { enabled: false } };
async function seed(page, cfg) {
  await page.goto('/panel/style.css');
  await page.evaluate((c) => localStorage.setItem('pb-demo-config', JSON.stringify(c)), cfg);
}

test('a closed setting states its own value in the index', async ({ page }) => {
  await seed(page, seeded);
  await page.goto('/settings/#s/device/display');
  await expect(page.locator('#nav a[data-slug="night"] .st')).toHaveText('On');
  await expect(page.locator('#nav a[data-slug="wifi"] .st')).toHaveText('Off');
  await expect(page.locator('#nav a[data-slug="weather"] .st')).toHaveText('Not set');
  // a setting with no single value to report shows no label rather than an empty or invented one
  await expect(page.locator('#nav a[data-slug="calendars"] .st')).toHaveText('');
});

test('the index label follows an edit without a reload', async ({ page }) => {
  await seed(page, seeded);
  await page.goto('/settings/#s/device/night');
  await expect(page.locator('#nav a[data-slug="night"] .st')).toHaveText('On');  await page.locator('.switch:has([data-bind="night.enabled"])').click();
  await expect(page.locator('#nav a[data-slug="night"] .st')).toHaveText('Off');
});

test('a locale that has no translation for the new strings keeps the English ones', async ({ page }) => {
  await seed(page, { ...seeded, display: { language: 'de', theme: 'default' } });
  await page.goto('/settings/#s/device/display');
  // every shipped locale is complete, so drop the two keys at runtime and re-render: the fallback itself is what this
  // checks, not a half-translated dictionary that the completeness specs would reject
  await page.evaluate(() => {
    delete window.PhoneBoxI18n.STRINGS.de['s.area.device'];
    delete window.PhoneBoxI18n.STRINGS.de['s.idx.filter'];
    window.PhoneBoxI18n.applyDom();
    buildIndex();
  });
  await expect(page.locator('#nav .idx-title').nth(3)).toHaveText('Device');
  await expect(page.locator('#idxFilter')).toHaveAttribute('placeholder', 'Filter settings');
  await expect(page.locator('#nav')).not.toContainText('s.area.');
  await expect(page.locator('#nav')).not.toContainText('s.idx.');
});

test('a status label comes from a control inside its own card', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  const strays = await page.evaluate(() => [...document.querySelectorAll('#general .card[data-status]')]
    .filter((card) => !card.querySelector(`[data-bind="${card.dataset.status}"]`))
    .map((card) => `${card.dataset.slug}: ${card.dataset.status}`));
  expect(strays).toEqual([]);
});

test('at phone width nothing spills past the window', async ({ page }) => {
  await page.setViewportSize({ width: 512, height: 720 });
  for (const route of ['/settings/#webhooks', '/settings/#s/device/display']) {
    await page.goto(route);
    // a vertical scrollbar already shrinks clientWidth, so the honest bound is "never wider", not "exactly equal"
    const spill = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    expect(spill, route).toBeLessThanOrEqual(0);
  }
});

test('the open setting takes focus and exactly one row says it is the open one', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await expect(page.locator('#nav a[data-slug="display"]')).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('#nav a[aria-current]')).toHaveCount(1);
  await expect(card(page, 'display')).toBeFocused();
  await page.locator('#nav a[data-slug="night"]').click();
  await expect(page.locator('#nav a[data-slug="night"]')).toHaveAttribute('aria-current', 'page');
  await expect(page.locator('#nav a[data-slug="display"]')).not.toHaveAttribute('aria-current', 'page');
  await expect(card(page, 'night')).toBeFocused();
});

test('a setting address works as a bookmark and with Back', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await page.locator('#nav a[data-slug="night"]').click();
  await expect(page).toHaveURL(/#s\/device\/night$/);
  await page.goBack();
  await expect(page).toHaveURL(/#s\/device\/display$/);
  await expect(card(page, 'display')).toBeVisible();
  await expect(card(page, 'night')).toBeHidden();
  await expect(page.locator('#nav a[data-slug="display"]')).toHaveAttribute('aria-current', 'page');
});

test('a closed entry never states a secret', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  // A label is the value of the path a card declares in `data-status`, and nothing else. A token, a password, a key, a
  // calendar or webhook address and a command are never such a path, so a card that names one fails here instead of
  // putting its contents in the list.
  const leaks = await page.evaluate(() => {
    const secret = /(token|password|passwd|secret|apikey|key|url|uri|command|cmd|address|user|login|ssid|code)$/i;
    return [...document.querySelectorAll('#general .card[data-status]')]
      .map((c) => c.dataset.status)
      .filter((path) => secret.test(path));
  });
  expect(leaks).toEqual([]);
  // and the filter matches names and those labels only, so typing a token finds nothing
  await page.locator('#idxFilter').fill('xoxp-');
  await expect(page.locator('#idxEmpty')).toBeVisible();
  await expect(page.locator('#nav a[data-slug]:visible')).toHaveCount(0);
});

test('the index reads in Arabic and stays inside the window at phone width', async ({ page }) => {
  await page.goto('/settings/');
  await page.evaluate(async () => {
    const cfg = await (await fetch('/api/settings')).json();
    cfg.display = { ...cfg.display, language: 'ar' };
    await fetch('/api/settings', { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(cfg) });
  });
  // a page that only changes its hash keeps the document it already has, so the language needs a full load
  await page.reload();
  await page.setViewportSize({ width: 512, height: 720 });
  await page.goto('/settings/#s/device/display');
  await expect(page.locator('html')).toHaveAttribute('lang', 'ar');
  await expect(card(page, 'display')).toBeVisible();
  await expect(page.locator('#crumb')).toContainText('›');
  await expect(page.locator('#nav')).not.toContainText('s.area.');
  await expect(page.locator('#nav')).not.toContainText('s.idx.');
  const spill = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  expect(spill).toBeLessThanOrEqual(0);
});
// the page learns which system it runs on from the agent, and shows those settings only there
async function openOn(page, os, hash) {
  await page.goto('/settings/' + hash);
  await page.evaluate(async (osName) => {
    const real = window.fetch;
    window.fetch = async (input, init) => {
      const url = String(input);
      const r = await real(input, init);
      if (url.endsWith('/api/info')) {
        const d = await r.json();
        d.os = osName;
        return new Response(JSON.stringify(d), { headers: { 'Content-Type': 'application/json' } });
      }
      return r;
    };
    await loadInfo();
  }, os);
}
test('a card this system does not have keeps no row, and its link opens one that is here', async ({ page }) => {
  // loadInfo() hides the cards that only exist on one system: the phone mic and the Corsair reader are Windows only
  await openOn(page, 'linux', '#s/device/display');
  for (const slug of ['phoneMic', 'deviceBatteries']) {
    await expect(page.locator(`#general .card[data-slug="${slug}"]`), slug + ' must be hidden here').toBeHidden();
    await expect(page.locator(`#nav a[data-slug="${slug}"]`), slug + ' must not be offered').toBeHidden();
  }
  // a bookmark to a setting this system does not have opens one that exists, never an empty pane
  for (const hash of ['#s/device/phoneMic', '#s/device/not-a-setting']) {
    await page.goto('/settings/' + hash);
    await expect(page.locator('#general .card:visible'), hash + ' must open one setting').toHaveCount(1);
    await expect(page.locator('#general .card[data-slug="phoneMic"]'), hash).toBeHidden();
    await expect(page.locator('#crumb b'), hash + ' must name the setting it opened').not.toHaveText('');
  }
  // an area this build does not have opens the list of pages, not a settings pane with nothing in it
  await page.goto('/settings/#s/not-an-area/phoneMic');
  await expect(page.locator('section#pages')).toBeVisible();
  await expect(page.locator('#general .card:visible')).toHaveCount(0);
});
test('a setting detection takes away does not leave the page on its empty pane', async ({ page }) => {
  // the page opens the address before it knows the system, so a link to the Windows-only battery reader opens, then the
  // reader turns out not to exist here: the page must move to a setting this system has instead of showing nothing
  await openOn(page, 'linux', '#s/device/deviceBatteries');
  await expect(page.locator('#general .card:visible')).toHaveCount(1);
  await expect(page.locator('#general .card[data-slug="deviceBatteries"]')).toBeHidden();
  await expect(page.locator('#crumb b')).not.toHaveText('');
});
test('a value that changes under a filter drops its row out of the list', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  const first = page.locator('#nav a[data-slug]').filter({ has: page.locator('.st', { hasText: /^Off$/ }) }).first();
  const href = await first.getAttribute('href');
  const slug = href.split('/').pop();
  const row = page.locator(`#nav a[data-slug="${slug}"]`); // the filter below would move `first` to another row
  await page.goto('/settings/' + href);
  const path = await page.locator(`#general .card[data-slug="${slug}"]`).getAttribute('data-status');
  await page.locator('#idxFilter').fill('off');
  await expect(row).toBeVisible();
  // the switch hides its input behind a span, so the finger lands on the label, as in the rest of these tests
  await page.locator(`#general .card[data-slug="${slug}"] label.switch`, { has: page.locator(`[data-bind="${path}"]`) }).click();
  await expect(row.locator('.st')).toHaveText('On');
  await expect(row, 'the label no longer says off, so the filter must drop the row').toBeHidden();
});

test('an index row carries no icon box, and the open entry stays in the column', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/settings/#s/layout');
  const box = await page.evaluate(() => getComputedStyle(document.querySelector('#nav a[href^="#s/"]'), '::before').content);
  expect(box, 'a setting row is a name and a value, not an empty icon box').toBe('none');
  const tall = await page.evaluate(() => { const n = document.getElementById('nav'); return n.scrollHeight > n.clientHeight + 1; });
  expect(tall, 'the index is taller than the window at this size, or this test says nothing').toBe(true);
  const row = page.locator('#nav a[data-slug]').last();
  const slug = await row.getAttribute('data-slug');
  await row.click();
  await expect(page.locator(`#nav a[data-slug="${slug}"]`)).toHaveClass(/on/);
  const gaps = await page.evaluate((slug) => {
    const rb = document.querySelector(`#nav a[data-slug="${slug}"]`).getBoundingClientRect();
    return { above: Math.round(rb.top), below: Math.round(window.innerHeight - rb.bottom) };
  }, slug);
  expect(gaps.above, 'the open row must not sit above the window').toBeGreaterThanOrEqual(-1);
  expect(gaps.below, 'the open row must not sit below the window').toBeGreaterThanOrEqual(-1);
  // a fresh load of the same address, with the window at the top, puts the row there as well
  await page.goto('about:blank');
  await page.goto('/settings/#s/system/updates');
  await expect(page.locator('#nav a[data-slug="updates"]')).toHaveClass(/on/);
  const fresh = await page.evaluate(() => {
    const rb = document.querySelector('#nav a[data-slug="updates"]').getBoundingClientRect();
    return { above: Math.round(rb.top), below: Math.round(window.innerHeight - rb.bottom) };
  });
  expect(fresh.above, 'a fresh load must not leave the open row above the window').toBeGreaterThanOrEqual(-1);
  expect(fresh.below, 'a fresh load must not leave the open row below the window').toBeGreaterThanOrEqual(-1);
  // the column also clears the sticky header above it and the window's bottom edge
  const box2 = await page.evaluate(() => {
    const n = document.getElementById('nav').getBoundingClientRect();
    const hdr = document.getElementById('hdr').getBoundingClientRect();
    return { top: Math.round(n.top), bottom: Math.round(n.bottom), headerBottom: Math.round(hdr.bottom), window: window.innerHeight };
  });
  expect(box2.top, 'the column must start below the sticky header').toBeGreaterThanOrEqual(box2.headerBottom - 1);
  expect(box2.bottom, 'the column must end above the window edge').toBeLessThanOrEqual(box2.window);
});

test('the column follows the header when the header grows', async ({ page }) => {
  // above 800 px the header still sticks and its buttons wrap onto a second line at 820: a fixed offset would leave the
  // filter under it
  await page.setViewportSize({ width: 820, height: 700 });
  await page.goto('/settings/#s/layout'); // the list's own scroll is not part of this: the column is at its top
  await expect.poll(() => page.evaluate(() => document.getElementById('hdr').offsetHeight)).toBeGreaterThan(61);
  const header = await page.evaluate(() => document.getElementById('hdr').offsetHeight);
  await expect(page.locator('#nav'), 'the column starts under the header, whatever its height').toHaveCSS('top', `${header}px`);
  await expect.poll(() => page.evaluate(() => Math.round(document.querySelector('.idx-filter input').getBoundingClientRect().top)))
    .toBeGreaterThanOrEqual(await page.evaluate(() => Math.round(document.getElementById('hdr').getBoundingClientRect().bottom) - 1));
});

test('stacked at a narrow width, the setting that opens is on screen', async ({ page }) => {
  for (const [width, height] of [[780, 740], [512, 900]]) {
    await page.setViewportSize({ width, height });
    await page.goto('/settings/#s/device/night');
    const box = await page.locator('#general .card[data-slug="night"]').boundingBox();
    expect(box.y, `at ${width}px the card must start inside the window`).toBeGreaterThanOrEqual(0);
    expect(box.y, `at ${width}px the card must not start a screen away`).toBeLessThan(height);
    const navLimit = await page.evaluate(() => getComputedStyle(document.getElementById('nav')).maxHeight);
    expect(navLimit, 'the stacked index keeps a height limit').not.toBe('none');
    // the row of the setting that opened is brought inside the stacked column, which is shorter than the list
    const gaps = await page.evaluate(() => {
      const nav = document.getElementById('nav');
      const on = nav.querySelector('a.on');
      const nb = nav.getBoundingClientRect(), rb = on.getBoundingClientRect();
      return { above: Math.round(rb.top - nb.top), below: Math.round(nb.bottom - rb.bottom) };
    });
    expect(gaps.above, `at ${width}px the open row must not sit above the column`).toBeGreaterThanOrEqual(-1);
    expect(gaps.below, `at ${width}px the open row must not sit below the column`).toBeGreaterThanOrEqual(-1);
    // a second setting, opened while the column is already scrolled: the row that opens is the one brought into view
    await page.evaluate(() => { location.hash = '#s/system/updates'; });
    await page.evaluate(() => { location.hash = '#s/connections/mqtt'; });
    await expect(page.locator('#nav a[data-slug="mqtt"]')).toHaveClass(/on/);
    const second = await page.evaluate(() => {
      const nav = document.getElementById('nav');
      const nb = nav.getBoundingClientRect(), rb = nav.querySelector('a.on').getBoundingClientRect();
      return { above: Math.round(rb.top - nb.top), below: Math.round(nb.bottom - rb.bottom) };
    });
    expect(second.above, `at ${width}px the second open row must not sit above the column`).toBeGreaterThanOrEqual(-1);
    expect(second.below, `at ${width}px the second open row must not sit below the column`).toBeGreaterThanOrEqual(-1);
  }
});

// The first read of the settings draws the page again and scrolls to the top: a test that scrolls or reads values
// waits for it first. The weather row prints its city only once that read is in.
const settled = (page) => page.waitForFunction(() => {
  const card = document.querySelector('.card[data-status="weather.city"]');
  const st = card && document.querySelector(`#nav a[data-slug="${card.dataset.slug}"] .st`);
  return !!st && st.textContent.trim() !== '';
});

test('an area can collapse without closing the setting inside it', async ({ page }) => {
  await page.goto('/settings/#s/device/night');
  await settled(page);
  const toggle = page.getByRole('button', { name: 'Device', exact: true });
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await toggle.focus();
  await page.keyboard.press('Space');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await expect(page.locator('#nav a[data-slug="night"]')).toBeHidden();
  await expect(page.locator('#nav a[data-slug="weather"]')).toBeVisible();
  await expect(card(page, 'night')).toBeVisible();
  await toggle.press('Enter');
  await expect(page.locator('#nav a[data-slug="night"]')).toBeVisible();
});

test('filtering temporarily reveals a collapsed area and clearing restores it', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const toggle = page.locator('#idx-toggle-connections');
  const mqtt = page.locator('#nav a[data-slug="mqtt"]');
  await toggle.click();
  await expect(mqtt).toBeHidden();
  const filter = page.locator('#idxFilter');
  await filter.fill('mqtt');
  await expect(mqtt).toBeVisible();
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await expect(toggle).toBeDisabled();
  await filter.press('Escape');
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await expect(toggle).toBeEnabled();
  await expect(mqtt).toBeHidden();
  await expect(card(page, 'display')).toBeVisible();
  await page.reload();
  await settled(page);
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
});

test('filtering by an area shows its available settings', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  await page.locator('#idxFilter').fill('Connections');
  await expect(page.locator('#nav a[data-slug="mqtt"]')).toBeVisible();
  await expect(page.locator('#nav a[data-slug="discord"]')).toBeVisible();
  await expect(page.locator('#nav a[data-slug="night"]')).toBeHidden();
  await expect(card(page, 'display')).toBeVisible();
});

test('opening a deep link expands its collapsed area', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const toggle = page.locator('#idx-toggle-connections');
  await toggle.click();
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await page.goto('/settings/#s/connections/mqtt');
  await expect(toggle).toHaveAttribute('aria-expanded', 'true');
  await expect(page.locator('#nav a[data-slug="mqtt"]')).toHaveAttribute('aria-current', 'page');
  await expect(card(page, 'mqtt')).toBeVisible();
});

test('opening a setting in a closed area shows it open for that visit only', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const layout = page.locator('#idx-toggle-layout');
  await layout.click();
  await expect(layout).toHaveAttribute('aria-expanded', 'false');
  const stored = () => page.evaluate(() => JSON.parse(localStorage.getItem('pb-settings-index-collapsed') || '[]'));
  // plain /settings/ lands on the Pages editor, inside Layout
  await page.goto('/settings/');
  await expect(layout).toHaveAttribute('aria-expanded', 'true');
  expect(await stored()).toContain('layout');
  await page.goto('/settings/#s/device/display');
  await expect(layout).toHaveAttribute('aria-expanded', 'false');
  await page.reload();
  await settled(page);
  await expect(layout).toHaveAttribute('aria-expanded', 'false');
  expect(await stored()).toContain('layout');
});

test('an area shown for the open setting can still be closed and opened', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const connections = page.locator('#idx-toggle-connections');
  await connections.click();
  await page.goto('/settings/#s/connections/mqtt');
  await expect(connections).toHaveAttribute('aria-expanded', 'true');
  await connections.click();
  await expect(connections).toHaveAttribute('aria-expanded', 'false');
  await connections.click();
  await expect(connections).toHaveAttribute('aria-expanded', 'true');
  expect(await page.evaluate(() => JSON.parse(localStorage.getItem('pb-settings-index-collapsed') || '[]')))
    .not.toContain('connections');
});

test('a setting opened while filtering moves the visit-only area to its own', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const layout = page.locator('#idx-toggle-layout');
  const connections = page.locator('#idx-toggle-connections');
  await layout.click();
  await connections.click();
  await page.goto('/settings/#s/connections/mqtt');
  await expect(connections).toHaveAttribute('aria-expanded', 'true');
  await page.locator('#idxFilter').fill('pages');
  await page.locator('#nav a[href="#pages"]').click();
  await page.locator('#idxFilter').fill('');
  await expect(layout).toHaveAttribute('aria-expanded', 'true');
  await expect(connections).toHaveAttribute('aria-expanded', 'false');
  await expect(page.locator('#nav a[href="#pages"]')).toBeVisible();
});

test('an area name matches only from the start of a word, so a value filter keeps working', async ({ page }) => {
  await page.goto('/settings/#s/device/display');
  await settled(page);
  const filter = page.locator('#idxFilter');
  // "Connections" contains "on", but that must not list every Connections row
  await filter.fill('on');
  await expect(page.locator('#nav a[data-slug="mqtt"]')).toBeHidden();
  await filter.fill('conn');
  await expect(page.locator('#nav a[data-slug="mqtt"]')).toBeVisible();
});

test('a language change keeps the scroll and the field', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto('/settings/#s/connections/mqtt');
  await settled(page);
  // the field first, then the window: focusing scrolls the field into view, and this test scrolls on purpose
  await page.evaluate(() => { document.querySelector('#general .card[data-slug="mqtt"] input[data-bind="mqtt.host"]').focus(); window.scrollTo(0, 400); });
  const before = await page.evaluate(() => ({ y: window.scrollY, field: document.activeElement?.dataset?.bind }));
  expect(before.y).toBeGreaterThan(0);
  await page.locator('#langSel').selectOption('es');
  await expect(page.locator('html')).toHaveAttribute('lang', 'es');
  const after = await page.evaluate(() => ({ y: window.scrollY, field: document.activeElement?.dataset?.bind }));
  // translated text is a different length, so the browser's scroll anchoring may adjust the number a little: what
  // this test rules out is the jump to the top
  expect(after.y, 'a language change must not send the reader back to the top').toBeGreaterThan(before.y - 60);
  expect(after.field, 'nor take the pointer out of the field being edited').toBe('mqtt.host');
});

test('a save keeps the scroll and the field in one-setting mode', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 });
  await page.goto('/settings/#s/connections/mqtt');
  await settled(page);
  const field = page.locator('#general .card[data-slug="mqtt"] input[data-bind="mqtt.host"]');
  await field.fill('broker.local'); // a change, so Save is not disabled
  await page.evaluate(() => { window.scrollTo(0, 400); document.querySelector('#general .card[data-slug="mqtt"] input[data-bind="mqtt.host"]').focus(); });
  const before = await page.evaluate(() => ({ y: window.scrollY, field: document.activeElement?.dataset?.bind }));
  expect(before.y, 'the test says nothing if the page did not scroll').toBeGreaterThan(0);
  expect(before.field).toBe('mqtt.host');
  await expect(page.locator('#save')).toBeEnabled();
  await page.keyboard.press('Control+s');
  // the demo answers the save from localStorage, so there is no request to wait for: the button is disabled again once
  // the page has read the saved settings back, which is the load() and route() this test is about
  await expect(page.locator('#save')).toBeDisabled();
  await page.waitForTimeout(300);
  const after = await page.evaluate(() => ({ y: window.scrollY, field: document.activeElement?.dataset?.bind }));
  expect(after.y, 'a save must not send the reader back to the top').toBe(before.y);
  expect(after.field, 'a save must not take the pointer out of the field being edited').toBe('mqtt.host');
});

test('a save keeps the focused index link and the index scroll', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 600 });
  await page.goto('/settings/#s/connections/mqtt');
  await settled(page);
  await page.locator('#general .card[data-slug="mqtt"] input[data-bind="mqtt.host"]').fill('broker.local');
  // a link far from the open one, focused, with the list scrolled to it
  const link = page.locator('#nav a[data-slug]').last();
  const href = await link.getAttribute('href');
  await link.focus();
  await page.evaluate(() => { const nav = document.getElementById('nav'); nav.scrollTop = nav.scrollHeight; });
  const before = await page.evaluate(() => document.getElementById('nav').scrollTop);
  expect(before, 'the test says nothing if the list did not scroll').toBeGreaterThan(0);
  await page.keyboard.press('Control+s');
  await expect(page.locator('#save')).toBeDisabled();
  await page.waitForTimeout(300);
  const after = await page.evaluate(() => ({ top: document.getElementById('nav').scrollTop, href: document.activeElement?.getAttribute('href') }));
  expect(after.href, 'a save must not drop the focus out of the index').toBe(href);
  expect(Math.abs(after.top - before), 'a save must not scroll the index back to the open setting').toBeLessThan(2);
});

test('the index prints a value only for the paths it allows', async ({ page }) => {
  await page.goto('/settings/#s/layout');
  await settled(page);
  const allowed = await page.evaluate(() => STATUS_VALUES);
  expect(allowed).toEqual(['weather.city']);
  const rows = await page.evaluate(() => [...document.querySelectorAll('#nav a[data-slug]')].map((a) => {
    const card = cardBySlug(a.dataset.slug);
    return { slug: a.dataset.slug, path: card?.dataset.status || '', text: a.querySelector('.st')?.textContent || '' };
  }));
  const weather = rows.find((r) => r.path === 'weather.city');
  expect(weather, 'the weather card must be in the index').toBeTruthy();
  expect(weather.text, 'the path the list allows must print its value').not.toBe('');
  for (const row of rows.filter((r) => r.text && !['On', 'Off', 'Not set'].includes(r.text))) {
    expect(allowed, row.slug + ' prints "' + row.text + '" and its path is not in the list').toContain(row.path);
  }
});

test('undoing a website name edit keeps the saved id', async ({ page }) => {
  const site = { id: 'status-2', name: 'Status', url: 'https://status.example' };
  await seed(page, { display: { language: 'en' }, websites: { enabled: true, everySec: 60, sites: [site] }, pages: [], night: { enabled: false }, rules: [], shortcuts: [] });
  await page.goto('/settings/#s/connections/websites');
  const name = page.locator('.website-site input[aria-label="Name"]');
  await expect(name).toHaveValue('Status');
  await name.fill('Other');
  await name.fill('Status');
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  await page.reload();
  const saved = await page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config') || '{}').websites?.sites?.[0]);
  expect(saved?.id).toBe('status-2');
  expect(saved?.name).toBe('Status');
});

test('undoing a name edit keeps the saved id after rows are rebuilt', async ({ page }) => {
  const cfg = { display: { language: 'en' }, websites: { enabled: true, everySec: 60, sites: [
    { id: 'home-server', name: 'Home-Server', url: 'https://a.example' },
    { id: 'home-server-2', name: 'Home Server', url: 'https://b.example' },
  ] }, pages: [], night: { enabled: false }, rules: [], shortcuts: [] };
  await seed(page, cfg);
  await page.goto('/settings/#s/connections/websites');
  const name = (n) => page.locator('.website-site').nth(n).locator('input[aria-label="Name"]');
  await name(1).fill('Temporary'); // the second site's saved id must survive this edit
  await page.locator('.website-site').first().locator('button').first().click(); // removing the first rebuilds both rows
  await page.locator('.website-site input[aria-label="Name"]').fill('Home Server'); // undo the edit before saving
  await page.locator('#save').click();
  await expect(page.locator('#save')).toBeDisabled();
  const saved = await page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config') || '{}').websites?.sites);
  expect(saved).toHaveLength(1);
  expect(saved[0].id).toBe('home-server-2');
});

const { test, expect } = require('@playwright/test');

// #852 B: the finish toast says "changed 3 files · +127 −40", and tapping it lists the files with their own counts.
// The names the agent sends are only worth sending if the phone reads them out, so these tests hold the tap to that.
async function load(page, language = 'en') {
  await page.addInitScript((lang) => {
    const config = JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [],
      display: { language: lang }, pages: [{ id: 'p', title: 'P', widgets: [] }] });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  }, language);
  await page.goto('/panel/');
  await page.evaluate(() => import('/panel/main.js'));
}

const CHANGE_AT = 1_700_000_000_000;

// Moves one made-up WorkBuddy chat from busy to completed carrying the given change summary, as the work poll would.
const finish = (page, change, busy = [{ since: CHANGE_AT - 1 }], end = {}) => page.evaluate(async ({ c, busyRows, terminal }) => {
  const { notifyTransitions } = await import('/panel/main.js');
  window.onAppPause(true);
  document.getElementById('toast').className = 'toast';
  const row = { id: 'workbuddy:tap-test', tool: 'workbuddy', name: 'Night build', recent: true };
  for (const b of busyRows) notifyTransitions([{ ...row, status: 'busy', ...b }]);
  notifyTransitions([{ ...row, status: 'completed', ...terminal }], { [row.id]: c });
  const t = document.getElementById('toast');
  return { on: t.classList.contains('on'), tap: t.classList.contains('tap'), text: t.textContent };
}, { c: change, busyRows: busy, terminal: end });

const summary = (files, additions, deletions, names) => ({ files, additions, deletions, at: CHANGE_AT, names });

const three = summary(3, 127, 40, [
  { name: 'main.js', action: 'modify', additions: 96, deletions: 31 },
  { name: 'style.css', action: 'modify', additions: 28, deletions: 9 },
  { name: 'i18n.js', action: 'create', additions: 3, deletions: 0 },
]);

test('a finish toast carrying a change summary offers a tap, and tapping it lists the files', async ({ page }) => {
  await load(page);
  const before = await finish(page, three);
  expect(before.on).toBe(true);
  expect(before.tap).toBe(true);
  expect(before.text).toContain('Night build finished');
  expect(before.text).toContain('changed 3 files · +127 −40');
  // the list is what the tap is for: it must not be there before the tap
  await expect(page.locator('#toast .tchg-row')).toHaveCount(0);

  await page.locator('#toast').click();

  const rows = page.locator('#toast .tchg-row');
  await expect(rows).toHaveCount(3);
  // each row is the file's own name and that file's own counts, not the turn's totals repeated three times
  await expect(rows.nth(0)).toContainText('main.js');
  await expect(rows.nth(0)).toContainText('+96');
  await expect(rows.nth(0)).toContainText('−31');
  await expect(rows.nth(1)).toContainText('style.css');
  await expect(rows.nth(1)).toContainText('+28');
  await expect(rows.nth(1)).toContainText('−9');
  await expect(rows.nth(2)).toContainText('i18n.js');
  // the greeting the toast already showed stays as the list's header
  await expect(page.locator('#toast .tmsg')).toContainText('changed 3 files · +127 −40');
  // the toast is still up while it is open, and the chevron has turned
  await expect(page.locator('#toast')).toHaveClass(/\bopen\b/);
});

test('an earlier turn’s summary is not reused when the same chat finishes again', async ({ page }) => {
  await load(page);
  const first = await finish(page, three, [{ since: CHANGE_AT }]);
  expect(first.tap).toBe(true);
  const second = await finish(page, three, [{ since: CHANGE_AT + 1 }], { status: 'stopped' });
  expect(second).toEqual({ on: true, tap: false, text: 'Night build finished' });
});

test('later busy heartbeats do not move the change cutoff', async ({ page }) => {
  await load(page);
  const r = await finish(page, three, [{ since: CHANGE_AT - 1 }, { since: CHANGE_AT + 1 }]);
  expect(r.tap).toBe(true);
  expect(r.text).toContain('changed 3 files');
});

test('a valid turn start takes precedence over the first busy row’s since', async ({ page }) => {
  await load(page);
  const r = await finish(page, three, [{ since: CHANGE_AT + 1, turnStartedAt: CHANGE_AT }]);
  expect(r.tap).toBe(true);
});

test('missing times leave a plain finish toast', async ({ page }) => {
  await load(page);
  const noBusyTime = await finish(page, three, [{ since: 0 }, { since: CHANGE_AT - 1 }], { since: CHANGE_AT });
  expect(noBusyTime).toEqual({ on: true, tap: false, text: 'Night build finished' });
  const { at, ...noAt } = three;
  const noChangeTime = await finish(page, noAt);
  expect(noChangeTime).toEqual({ on: true, tap: false, text: 'Night build finished' });
});

test('the file list shows names only, never the folder a path would name', async ({ page }) => {
  await load(page);
  // the agent already cuts a recorded path down to its own name, but the record comes from another program: a row
  // must not be the one place a folder (which names this computer's user) reaches the screen
  await finish(page, summary(1, 4, 1, [{ name: 'C:\\Users\\someone\\project\\app.js', action: 'modify', additions: 4, deletions: 1 }]));
  await page.locator('#toast').click();
  const name = page.locator('#toast .tchg-row .tchg-n');
  await expect(name).toHaveCount(1);
  await expect(name).toHaveText('app.js');
  await expect(page.locator('#toast')).not.toContainText('someone');
});

test('a long turn lists the first eight files and counts the rest instead of growing without end', async ({ page }) => {
  await load(page);
  const names = Array.from({ length: 13 }, (_, i) => ({ name: `file${i + 1}.js`, action: 'modify', additions: i + 1, deletions: i }));
  await finish(page, summary(13, 91, 78, names));
  await page.locator('#toast').click();
  // eight files plus the "more" line, not thirteen rows
  await expect(page.locator('#toast .tchg-row')).toHaveCount(9);
  await expect(page.locator('#toast .tchg-row.more')).toHaveText('5 more files');
  await expect(page.locator('#toast .tchg-row').first()).toContainText('file1.js');
  await expect(page.locator('#toast .tchg-row').nth(7)).toContainText('file8.js');
});

test('a turn that kept fewer names than it touched says how many it is not showing', async ({ page }) => {
  await load(page);
  // the agent keeps only so many names for a long turn: 30 files touched, 3 names recorded. The header already says
  // 30, so a three-row list with no remainder line would read as the whole turn.
  const names = [
    { name: 'main.js', action: 'modify', additions: 10, deletions: 2 },
    { name: 'style.css', action: 'modify', additions: 5, deletions: 1 },
    { name: 'i18n.js', action: 'create', additions: 2, deletions: 0 },
  ];
  await finish(page, summary(30, 411, 96, names));
  await expect(page.locator('#toast')).toContainText('changed 30 files');
  await page.locator('#toast').click();
  await expect(page.locator('#toast .tchg-row')).toHaveCount(4);
  await expect(page.locator('#toast .tchg-row.more')).toHaveText('27 more files');
});

test('an opened list folds on a tap outside it and a new toast takes it down', async ({ page }) => {
  await load(page);
  await finish(page, three);
  await page.locator('#toast').click();
  await expect(page.locator('#toast .tchg-row')).toHaveCount(3);

  // a tap on the panel, outside the toast, puts it away
  await page.locator('body').click({ position: { x: 12, y: 12 } });
  await expect(page.locator('#toast .tchg-row')).toHaveCount(0);
  await expect(page.locator('#toast')).not.toHaveClass(/\bopen\b/);

  // reopening and then showing another toast replaces the list rather than leaving it under a new line
  await finish(page, three);
  await page.locator('#toast').click();
  await expect(page.locator('#toast .tchg-row')).toHaveCount(3);
  await page.evaluate(async () => {
    const { toast } = await import('/panel/main.js');
    toast('Saved', 'ok');
  });
  await expect(page.locator('#toast .tchg-row')).toHaveCount(0);
  await expect(page.locator('#toast')).toHaveText('Saved');
});

test('a finish toast with no file names, and every other toast, stays untappable', async ({ page }) => {
  await load(page);
  // counts with no names behind them: there is nothing to open, so no tap is offered
  const countsOnly = await finish(page, summary(3, 127, 40, []));
  expect(countsOnly.tap).toBe(false);
  expect(countsOnly.text).toContain('changed 3 files');

  const startup = await page.evaluate(async () => {
    const { toast } = await import('/panel/main.js');
    toast('Saved', 'ok');
    const t = document.getElementById('toast');
    return { tap: t.classList.contains('tap'), click: t.onclick === null };
  });
  expect(startup.tap).toBe(false);
  // the handler from the tappable toast must not survive on the shared element
  expect(startup.click).toBe(true);
});

test('the "more files" line is translated in every language', async ({ page }) => {
  await load(page);
  const missing = await page.evaluate(async () => {
    const I18n = window.PhoneBoxI18n;
    const bad = [];
    for (const { code } of I18n.LANGUAGES) {
      if (code === 'en') continue;
      I18n.setLang(code);
      const out = I18n.tp('{n} more files');
      if (out === '{n} more files' || !out.includes('{n}')) bad.push(`${code}: ${out}`);
    }
    return bad;
  });
  expect(missing).toEqual([]);
});

const { test, expect } = require('@playwright/test');

// C6: the WorkBuddy light. It sits in the AI sessions widget's own header, follows only WorkBuddy's rows, and exists
// only when WorkBuddy sessions and progress are shared. Its colour must never animate, and it must show nothing at all
// before a work frame has arrived (a green dot would claim "all clear" about a computer it cannot see).
async function load(page, { sessions = true, showProgress = true } = {}) {
  await page.addInitScript((workBuddy) => {
    const config = JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { language: 'en' },
      workBuddy,
      pages: [{ id: 'one', title: 'One', widgets: [{ id: 's', type: 'sessions', x: 0, y: 0, w: 7, h: 6, options: {} }] }],
    });
    localStorage.clear();
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  }, { sessions, showProgress, phoneApprovals: false, onlyWhenAway: false });
  await page.goto('/panel/');
  await expect(page.locator('.w-sessions')).toBeVisible();
}

/** One work frame of rows; `status` decides the colour, `age` how long ago the status changed. */
const setRows = (page, rows) => page.evaluate(async (list) => {
  const { D, emit, agentClock } = await import('/panel/main.js');
  window.onAppPause(true);
  const now = agentClock();
  D.work = {
    sessions: list.map((s, i) => ({
      id: 'workbuddy:' + i, tool: s.tool || 'workbuddy', name: 's' + i, project: 'p', status: s.status,
      since: now - (s.age ?? 5000), startedAt: now - 60000, heartbeat: now,
      recent: s.recent ?? s.status !== 'unknown', outcome: s.outcome || null,
    })),
    workbuddy: { installed: true, approvals: false, sessions: true },
  };
  emit('work');
}, rows);

test('the light is not drawn until a work frame arrives', async ({ page }) => {
  await load(page);
  // the demo panel is fed a work frame as it loads, so the no-frame case is made by taking the rows away and
  // stopping the poll: the dot must go back to hidden rather than keep the colour of a frame it no longer has
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    window.onAppPause(true);
    D.work = { sessions: undefined };
    emit('work');
  });
  await expect(page.locator('.w-sessions .wb-light')).toBeHidden();

  await setRows(page, [{ status: 'busy' }]);
  await expect(page.locator('.w-sessions .wb-light')).toBeVisible();
});

test('the light turns red, amber and green with WorkBuddy rows', async ({ page }) => {
  await load(page);
  const light = page.locator('.w-sessions .wb-light');

  await setRows(page, [{ status: 'busy' }]);
  await expect(light).toBeVisible();
  await expect(light).toHaveAttribute('data-light', 'amber');
  await setRows(page, [{ status: 'failed' }]);
  await expect(light).toHaveAttribute('data-light', 'red');
  await setRows(page, [{ status: 'unknown' }]);
  await expect(light).toHaveAttribute('data-light', 'red');
  await setRows(page, [{ status: 'completed', age: 3 * 3_600_000 }]);
  await expect(light).toHaveAttribute('data-light', 'green');
  await setRows(page, [{ status: 'completed', age: 60_000 }]);
  await expect(light).toHaveAttribute('data-light', 'amber');
});

// The point of the change: the light is WorkBuddy's, so another tool's work must not repaint it. A Claude prompt on
// the same page already has its own card and its own red row below, and a light inside this widget going red for it
// would answer a question this header never asked.
test('rows of other tools leave the light alone', async ({ page }) => {
  await load(page);
  const light = page.locator('.w-sessions .wb-light');

  await setRows(page, [{ status: 'completed', age: 3 * 3_600_000 }]);
  await expect(light).toHaveAttribute('data-light', 'green');

  await setRows(page, [{ tool: 'claude', status: 'waiting' }, { status: 'completed', age: 3 * 3_600_000 }]);
  await expect(light).toHaveAttribute('data-light', 'green');

  await setRows(page, [{ tool: 'claude', status: 'unknown' }, { status: 'busy' }]);
  await expect(light).toHaveAttribute('data-light', 'amber');
});

// The switch is the one the settings page draws from the same field, so a phone with it off must not carry the dot at
// all: a dimmed one would say "nothing to report" where the truth is "this is turned off".
test('the light is absent while the show-progress switch is off', async ({ page }) => {
  await load(page, { showProgress: false });
  await setRows(page, [{ status: 'failed' }]);
  await expect(page.locator('.w-sessions')).toBeVisible();
  await expect(page.locator('.w-sessions .wb-light')).toHaveCount(0);
});

test('turning session sharing off removes the light without a page reload', async ({ page }) => {
  await load(page, { sessions: false });
  const light = page.locator('.w-sessions .wb-light');
  await setRows(page, [{ status: 'busy' }]);
  await expect(light).toHaveCount(0);

  const shareSessions = (sessions) => page.evaluate(async (enabled) => {
    const config = JSON.parse(localStorage.getItem('pb-demo-config'));
    config.workBuddy.sessions = enabled;
    localStorage.setItem('pb-demo-config', JSON.stringify(config));
    await (await import('/panel/main.js')).loadConfig();
  }, sessions);

  await shareSessions(true);
  await setRows(page, [{ status: 'busy' }]);
  await expect(light).toHaveAttribute('data-light', 'amber');
  await shareSessions(false);
  await expect(page.locator('.w-sessions')).toBeVisible();
  await expect(light).toHaveCount(0);
});

// A WorkBuddy chat sitting on a question still reads `busy` in its row, so the row alone can never say "this needs a
// decision". Issue #852 lists a pending WorkBuddy approval as one of the red conditions, and this is the test that
// holds the light to it. The prompt goes in through the demo's own store and then through the real list request the
// panel polls: a page.route stub would never fire, because the demo answers every same-origin path itself.
const askApproval = async (page, sample) => page.evaluate(async (s) => {
  window.PhoneBoxDemo.ask(s);
  await (await import('/panel/main.js')).loadApprovals();
}, sample);

test('a pending WorkBuddy approval turns the light red', async ({ page }) => {
  await load(page);
  await setRows(page, [{ status: 'busy' }]);
  const light = page.locator('.w-sessions .wb-light');
  await expect(light).toHaveAttribute('data-light', 'amber');

  await askApproval(page, { source: 'WorkBuddy', tool: 'Edit a file', detail: 'src/app.ts', session: 's1' });
  // the row is still busy, so red here can only have come from the prompt
  await expect(light).toHaveAttribute('data-light', 'red');
});

// The other half of the same rule: an agent of another tool dropping a prompt must leave this header alone. The name is
// the only field that tells them apart, so the comparison is folded — a hook that capitalises it differently still
// counts as WorkBuddy, and one that is not WorkBuddy never does.
test('a pending approval from another tool leaves the light alone', async ({ page }) => {
  await load(page);
  const light = page.locator('.w-sessions .wb-light');

  await setRows(page, [{ status: 'busy' }]);
  for (const source of ['Claude Code', 'Codex', 'OpenCode', 'Cursor']) {
    await askApproval(page, { source, tool: 'Run a command', detail: 'git push', session: 's' });
    await expect(light).toHaveAttribute('data-light', 'amber');
  }

  // a finished, long-looked-at chat would read green: four foreign prompts must not drag it to red either
  await setRows(page, [{ status: 'completed', age: 3 * 3_600_000 }]);
  await expect(light).toHaveAttribute('data-light', 'green');

  // and WorkBuddy's own, spelled with other capitals and padding, still counts
  await askApproval(page, { source: '  workbuddy ', tool: 'Edit a file', detail: 'x', session: 's' });
  await expect(light).toHaveAttribute('data-light', 'red');
});

test('the light never animates', async ({ page }) => {
  await load(page);
  await setRows(page, [{ status: 'busy' }]);
  const running = await page.evaluate(() => [...document.querySelectorAll('.wb-light')]
    .flatMap((e) => e.getAnimations()).filter((a) => a.playState === 'running').length);
  expect(running).toBe(0);
  // and no CSS transition either: the colour must change at once, in one step
  const transition = await page.evaluate(() => getComputedStyle(document.querySelector('.wb-light')).transitionDuration);
  expect(['0s', '', '0s, 0s']).toContain(transition);
});

// It is a dot in the header, not a band across every screen: no fixed layer may be left behind, and the dot itself
// must stay inside the widget's own box.
test('the light sits inside the widget header, not over the screen', async ({ page }) => {
  await load(page);
  await setRows(page, [{ status: 'busy' }]);
  const box = await page.evaluate(() => {
    const dot = document.querySelector('.wb-light');
    const head = dot.closest('.w-head');
    const w = dot.getBoundingClientRect(), h = head.getBoundingClientRect();
    return {
      position: getComputedStyle(dot).position,
      inside: w.left >= h.left - 0.5 && w.right <= h.right + 0.5,
      square: Math.abs(w.width - w.height) < 1.5,
      band: document.querySelectorAll('#verdict').length,
    };
  });
  expect(box.position).toBe('static');
  expect(box.inside).toBe(true);
  expect(box.square).toBe(true);
  expect(box.band).toBe(0);
});

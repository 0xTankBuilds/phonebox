const { test, expect } = require('@playwright/test');

async function stubAudio(page) {
  await page.addInitScript(() => {
    window.__tones = [];
    const param = (set) => ({ setValueAtTime: set, linearRampToValueAtTime: set, exponentialRampToValueAtTime() {} });
    window.AudioContext = class {
      constructor() { this.currentTime = 0; this.state = 'running'; this.destination = {}; window.__audio = this; }
      resume() { this.state = 'running'; return Promise.resolve(); }
      suspend() { this.state = 'suspended'; return Promise.resolve(); }
      createGain() { const g = { peak: 0, connect() {} }; g.gain = param((v) => { g.peak = Math.max(g.peak, v); }); return g; }
      createOscillator() {
        const o = { freq: 0, gain: null, stop() {} };
        o.frequency = param((v) => { o.freq = v; });
        o.connect = (g) => { o.gain = g; };
        o.start = () => window.__tones.push({ freq: o.freq, peak: o.gain ? o.gain.peak : 0 });
        return o;
      }
    };
  });
}

const tones = (page) => page.evaluate(() => window.__tones);

// A session that finishes shows a "finished" toast unless Settings › Display turns it off (#275). The "needs input" toast
// always shows: it asks the user to do something.
async function load(page, display, night = { enabled: false }) {
  await stubAudio(page);
  await page.addInitScript(({ d, n }) => {
    const config = JSON.stringify({ night: n, rules: [], shortcuts: [], display: d, pages: [{ id: 'p', title: 'P', widgets: [] }] });
    localStorage.setItem('cfg', config);
    localStorage.setItem('pb-demo-config', config);
  }, { d: display, n: night });
  await page.goto('/panel/');
  await page.evaluate(() => import('/panel/main.js'));
}
// moves one made-up session through the given states, as the work poll would
const run = (page, ...states) => page.evaluate(async (list) => {
  const { notifyTransitions } = await import('/panel/main.js');
  document.getElementById('toast').className = 'toast';
  for (const status of list) notifyTransitions([{ id: 'claude:toast-test', name: 'Build', status, waitingFor: status === 'waiting' ? 'permission prompt' : null }]);
  const t = document.getElementById('toast');
  return { on: t.classList.contains('on'), text: t.textContent };
}, states);

test('a finished session shows a toast by default', async ({ page }) => {
  await load(page, { vibrate: true });
  const r = await run(page, 'busy', 'idle');
  expect(r.on).toBe(true);
  expect(r.text).toContain('Build finished');
});

test('the finished toast can be turned off, and the needs-input toast still shows', async ({ page }) => {
  await load(page, { vibrate: true, finishToast: false });
  expect((await run(page, 'busy', 'idle')).on, 'EXPECTED: no toast when a session finishes').toBe(false);
  const r = await run(page, 'waiting');
  expect(r.on).toBe(true);
  expect(r.text).toContain('permission prompt');
});

// #1164: the finished toast stays as long as Settings › Display says (3 s by default, up to 30 s, or until tapped). The
// needs-input toast keeps its own timing.
const toastOn = (page) => page.evaluate(() => document.getElementById('toast').classList.contains('on'));

test('the finished toast clears after about 3 s by default', async ({ page }) => {
  await page.clock.install();
  await load(page, {});
  expect((await run(page, 'busy', 'idle')).on).toBe(true);
  await page.clock.runFor(2_800);
  expect(await toastOn(page), 'EXPECTED: still up just before 3 s').toBe(true);
  await page.clock.runFor(400);
  expect(await toastOn(page)).toBe(false);
});

test('the finished toast stays as many seconds as chosen', async ({ page }) => {
  await page.clock.install();
  await load(page, { finishToastSec: 10 });
  expect((await run(page, 'busy', 'idle')).on).toBe(true);
  await page.clock.runFor(5_000);
  expect(await toastOn(page), 'EXPECTED: a 10 s toast still up at 5 s').toBe(true);
  await page.clock.runFor(5_200);
  expect(await toastOn(page)).toBe(false);
});

test('"Until tapped" keeps the finished toast up until a tap dismisses it', async ({ page }) => {
  await page.clock.install();
  await load(page, { finishToastSec: 0 });
  expect((await run(page, 'busy', 'idle')).on).toBe(true);
  await page.clock.runFor(60_000);
  expect(await toastOn(page), 'EXPECTED: still up after a minute').toBe(true);
  await expect(page.locator('#toast')).toHaveAttribute('role', 'button');
  await page.locator('#toast').click();
  expect(await toastOn(page)).toBe(false);
  await expect(page.locator('#toast')).not.toHaveAttribute('tabindex');
});

test('the needs-input toast keeps its own timing whatever the finished toast is set to', async ({ page }) => {
  await page.clock.install();
  await load(page, { finishToastSec: 0 });
  expect((await run(page, 'busy', 'waiting')).on).toBe(true);
  await page.clock.runFor(3_000);
  expect(await toastOn(page)).toBe(false);
});

test('a finish plays one chime when finishSound is enabled, and multiple finishes in one update play only one chime', async ({ page }) => {
  await load(page, { finishSound: true, finishSoundVolume: 70 });
  await run(page, 'busy', 'idle');
  const t1 = await tones(page);
  expect(t1.length).toBe(3);
  expect(t1.map((x) => x.freq)).toEqual([660, 880, 1100]);

  // multiple sessions finishing in the same update play only one chime
  await page.evaluate(() => { window.__tones = []; });
  await page.evaluate(async () => {
    const { notifyTransitions } = await import('/panel/main.js');
    notifyTransitions([
      { id: 's1', name: 'One', status: 'busy' },
      { id: 's2', name: 'Two', status: 'busy' }
    ]);
    notifyTransitions([
      { id: 's1', name: 'One', status: 'idle' },
      { id: 's2', name: 'Two', status: 'idle' }
    ]);
  });
  const t2 = await tones(page);
  expect(t2.length).toBe(3);
  expect(t2.map((x) => x.freq)).toEqual([660, 880, 1100]);
});

test('without finishSound a finished session stays silent', async ({ page }) => {
  await load(page, {});
  await run(page, 'busy', 'idle');
  expect(await tones(page)).toEqual([]);
});

const codexFrames = (page, ...frames) => page.evaluate(async (updates) => {
  const { applyWork } = await import('/panel/main.js');
  const toast = document.getElementById('toast');
  toast.className = 'toast';
  for (const sessions of updates) {
    applyWork({ sessions: sessions.map(s => ({ id: 'codex:toast', name: 'Build', tool: 'codex', ...s })) });
  }
  return { notes: window.__tones.length, toast: toast.classList.contains('on'), text: toast.textContent };
}, frames);

test('Codex chimes for a completion even when the next turn already started', async ({ page }) => {
  await load(page, { finishSound: true });
  const busy = { status: 'busy', codexCompletedAt: 0 };
  await codexFrames(page, [busy]);
  const next = { status: 'busy', codexCompletedAt: Date.now() + 1000 };
  const completed = await codexFrames(page, [next]);
  expect(completed.notes).toBe(3);
  expect(completed.text).toContain('Build finished');
  expect((await codexFrames(page, [], [busy], [next])).notes).toBe(3);
  expect((await codexFrames(page, [{ ...next, codexCompletedAt: next.codexCompletedAt + 1 }])).notes).toBe(6);
});

test('Codex stays silent on inactivity and cancellation, then chimes for a late completion', async ({ page }) => {
  await load(page, { finishSound: true });
  const busy = { status: 'busy', codexCompletedAt: 0 };
  const idle = { ...busy, status: 'idle' };
  const quiet = await codexFrames(page, [busy], [{ ...idle, outcome: 'aborted' }], [busy], [idle]);
  expect(quiet.notes).toBe(0);
  expect(quiet.toast).toBe(false);
  expect((await codexFrames(page, [{ ...idle, outcome: 'completed', codexCompletedAt: Date.now() + 1000 }])).notes).toBe(3);
});

test('Codex ignores old completions and chimes for a new session that finishes between updates', async ({ page }) => {
  await load(page, { finishSound: true });
  const now = Date.now();
  const old = { status: 'idle', codexCompletedAt: now - 60_000 };
  expect((await codexFrames(page, [old], [{ ...old, id: 'codex:old' }])).notes).toBe(0);
  expect((await codexFrames(page, [{ ...old, id: 'codex:new', codexCompletedAt: now + 1_000 }])).notes).toBe(3);
});

test('older Codex feeds still chime when a busy turn reports completion', async ({ page }) => {
  await load(page, { finishSound: true });
  const busy = { status: 'busy' };
  const aborted = { status: 'idle', outcome: 'aborted' };
  expect((await codexFrames(page, [busy], [aborted])).notes).toBe(0);
  expect((await codexFrames(page, [busy], [{ ...aborted, outcome: 'completed' }])).notes).toBe(3);
});

test('upgrading the agent does not replay a Codex completion already delivered by the old agent', async ({ page }) => {
  await load(page, { finishSound: true });
  const busy = { status: 'busy' };
  const done = { status: 'idle', outcome: 'completed', since: Date.now() + 1000 };
  expect((await codexFrames(page, [busy], [done])).notes).toBe(3);
  expect((await codexFrames(page, [{ ...done, codexCompletedAt: done.since }])).notes).toBe(3);
  expect((await codexFrames(page, [{ ...busy, codexCompletedAt: done.since + 1000 }])).notes).toBe(6);
});

test('the night screen keeps the chime silent', async ({ page }) => {
  const NOON = new Date(2026, 0, 1, 12, 0, 0).getTime();
  await page.clock.install({ time: NOON });
  await load(page, { finishSound: true }, { enabled: true, start: '11:00', end: '13:00' });
  await expect(page.locator('body')).toHaveClass(/night/);
  await run(page, 'busy', 'idle');
  expect(await tones(page)).toEqual([]);
});

// A permission prompt can chime too (#497): two beeps, so it sounds different from the finish tune, once per prompt,
// at the finish sound's volume.
const ask = (page) => page.evaluate(() => window.PhoneBoxDemo.ask());

test('a permission prompt plays two beeps once when approvalSound is enabled', async ({ page }) => {
  await load(page, { approvalSound: true, finishSoundVolume: 50 });
  await ask(page);
  await expect(page.locator('#approval')).toBeVisible();
  const t = await tones(page);
  expect(t.map((x) => x.freq)).toEqual([880, 880]);
  expect(t[0].peak).toBeCloseTo(0.2);
  // the same prompt drawn again (as the next poll does) doesn't chime again
  await page.evaluate(async () => (await import('/panel/main.js')).renderApproval());
  expect(await tones(page)).toHaveLength(2);
});

test('without approvalSound a permission prompt stays silent', async ({ page }) => {
  await load(page, {});
  await ask(page);
  await expect(page.locator('#approval')).toBeVisible();
  expect(await tones(page)).toEqual([]);
});

test('a permission prompt that wakes the night screen stays silent', async ({ page }) => {
  const NOON = new Date(2026, 0, 1, 12, 0, 0).getTime();
  await page.clock.install({ time: NOON });
  await load(page, { approvalSound: true }, { enabled: true, start: '11:00', end: '13:00' });
  await expect(page.locator('body')).toHaveClass(/night/);
  await ask(page);
  await expect(page.locator('#approval')).toBeVisible();
  await expect(page.locator('body')).not.toHaveClass(/night/); // the prompt still wakes the screen
  expect(await tones(page)).toEqual([]);
});

// A notification can chime too (#1126): the option, or the notification's own "sound", which wins over the option.
const notify = (page, extra = {}) => page.evaluate((x) => window.PhoneBoxDemo.emit('notify', { title: 'Deploy', text: 'live', ...x }), extra);

for (const [name, display, extra, beeps] of [
  ['stays silent by default', {}, {}, 0],
  ['plays two beeps when notifySound is enabled', { notifySound: true }, {}, 2],
  ['with sound true chimes with the option off', {}, { sound: true }, 2],
  ['with sound false stays silent with the option on', { notifySound: true }, { sound: false }, 0],
  ['with sound null follows the option', { notifySound: true }, { sound: null }, 2],
  ['with a sound that is not true or false follows the option', {}, { sound: 'yes' }, 0],
]) test(`a notification ${name}`, async ({ page }) => {
  await load(page, { finishSoundVolume: 50, ...display });
  await notify(page, extra);
  await expect(page.locator('#toast')).toContainText('live');
  const t = await tones(page);
  expect(t.map((x) => x.freq)).toEqual(Array(beeps).fill(880));
  if (beeps) expect(t[0].peak).toBeCloseTo(0.2);
});

test('notifications that arrive together chime once, and a paused panel does not chime', async ({ page }) => {
  await load(page, { notifySound: true });
  await notify(page);
  await notify(page, { text: 'second' });
  await notify(page, { text: 'third' });
  await expect(page.locator('#toast')).toContainText('third');
  expect((await tones(page)).length).toBe(2); // one chime: two beeps
  await page.evaluate(() => { window.__tones.length = 0; window.onAppPause(true); });
  await page.waitForTimeout(1600);
  await notify(page, { text: 'while paused' });
  expect(await tones(page)).toEqual([]);
});

test('a notification that wakes the night screen stays silent', async ({ page }) => {
  await page.clock.install({ time: new Date(2026, 0, 1, 12, 0, 0).getTime() });
  await load(page, { notifySound: true }, { enabled: true, start: '11:00', end: '13:00' });
  await expect(page.locator('body')).toHaveClass(/night/);
  await notify(page, { wake: true, sound: true });
  await expect(page.locator('body')).not.toHaveClass(/night/);
  expect(await tones(page)).toEqual([]);
  // the chime kept quiet at night starts no window: the next one, right after, plays on the panel that is awake now
  await notify(page, { title: 'Next', text: 'awake now', sound: true });
  await page.clock.runFor(200);
  await expect(page.locator('#toast')).toContainText('awake now');
  expect((await tones(page)).length).toBe(2);
});

// Each sound has its own tone (#1210): the one chosen in Settings › Display, or, for a missing or unknown choice, what
// that sound has always played.
const TONES = { beeps: [880, 880], rising: [660, 880, 1100], falling: [1100, 880, 660], dingdong: [988, 784], bell: [1047] };
const SOUNDS = {
  finish: { was: 'rising', play: (page) => run(page, 'busy', 'idle') },
  approval: { was: 'beeps', play: async (page) => { await ask(page); await expect(page.locator('#approval')).toBeVisible(); } },
  notify: { was: 'beeps', play: async (page) => { await notify(page); await expect(page.locator('#toast')).toContainText('live'); } },
};

for (const [sound, { was, play }] of Object.entries(SOUNDS)) {
  for (const tone of Object.keys(TONES)) test(`the ${sound} sound plays the ${tone} tone when it is chosen`, async ({ page }) => {
    // the other two sounds get another tone, so a sound reading the wrong setting would show
    const other = tone === 'bell' ? 'falling' : 'bell';
    await load(page, { finishSound: true, approvalSound: true, notifySound: true, finishSoundVolume: 50,
      finishTone: other, approvalTone: other, notifyTone: other, [sound + 'Tone']: tone });
    await play(page);
    const t = await tones(page);
    expect(t.map((x) => x.freq)).toEqual(TONES[tone]);
    expect(t[0].peak).toBeCloseTo(0.2); // the volume applies to every tone
  });

  for (const [name, value] of [['no tone', undefined], ['an unknown tone', 'trumpet'], ['a tone that is not text', 3], ['an inherited name', 'constructor']])
    test(`the ${sound} sound with ${name} set plays what it always played`, async ({ page }) => {
      await load(page, { [sound + 'Sound']: true, [sound + 'Tone']: value });
      await play(page);
      expect((await tones(page)).map((x) => x.freq)).toEqual(TONES[was]);
    });
}

test('the timers keep their tones: two beeps, or the rising notes when a sequence ends', async ({ page }) => {
  await load(page, { finishTone: 'bell', approvalTone: 'bell', notifyTone: 'bell' });
  const freqs = (arg) => page.evaluate(async (a) => { window.__tones = []; (await import('/panel/main.js')).chime(60, ...a); return window.__tones.map((x) => x.freq); }, arg);
  expect(await freqs([])).toEqual(TONES.beeps);
  expect(await freqs([false])).toEqual(TONES.beeps);
  expect(await freqs([true])).toEqual(TONES.rising);
});

test('Settings: a tone can be chosen and played only while its sound is on, and Play uses the unsaved choice', async ({ page }) => {
  await stubAudio(page);
  await page.goto('/panel/style.css');
  await page.evaluate(() => { localStorage.clear(); localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], rules: [],
    display: { notifySound: true, finishSoundVolume: 50 }, pages: [{ id: 'p', title: 'P', widgets: [] }] })); });
  await page.goto('/settings/#general');
  const tone = (sound) => page.locator(`#${sound}Tone`), playBtn = (sound) => page.locator(`#${sound}TonePlay`);
  // nothing chosen yet: each select shows what the sound plays today
  await expect(tone('finish')).toHaveValue('rising');
  await expect(tone('approval')).toHaveValue('beeps');
  await expect(tone('notify')).toHaveValue('beeps');
  await expect(tone('finish')).toBeDisabled();
  await expect(playBtn('finish')).toBeDisabled();
  await expect(tone('approval')).toBeDisabled();
  await expect(tone('notify')).toBeEnabled();
  await expect(tone('notify').locator('option')).toHaveText(['Two beeps', 'Rising', 'Falling', 'Ding-dong', 'Soft bell']);
  // the three selects offer exactly the tones tones.js can play
  const offered = await page.evaluate(() => ['finish', 'approval', 'notify'].map((s) => [...document.querySelectorAll(`#${s}Tone option`)].map((o) => o.value)));
  const names = await page.evaluate(() => [...PhoneBoxTones.names]);
  expect(offered).toEqual([names, names, names]);

  await playBtn('notify').click();
  expect((await tones(page)).map((x) => x.freq)).toEqual(TONES.beeps);
  await tone('notify').selectOption('dingdong');
  await page.evaluate(() => { window.__tones = []; });
  await playBtn('notify').click();
  const t = await tones(page);
  expect(t.map((x) => x.freq)).toEqual(TONES.dingdong);
  expect(t[0].peak).toBeCloseTo(0.2);
  expect(await page.evaluate(() => cfg.display.notifyTone)).toBe('dingdong');

  await page.locator('[data-bind="display.finishSound"]').check();
  await expect(tone('finish')).toBeEnabled();
  await expect(playBtn('finish')).toBeEnabled();
  await page.locator('[data-bind="display.notifySound"]').uncheck();
  await expect(tone('notify')).toBeDisabled();
  await expect(playBtn('notify')).toBeDisabled();
  await expect(tone('notify')).toHaveValue('dingdong'); // turning the sound off keeps the choice
});

test('without Web Audio, each sound and Play stay quiet and the panel and settings page keep working', async ({ page }) => {
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  await page.addInitScript(() => { window.AudioContext = undefined; window.webkitAudioContext = undefined; });
  const config = { night: { enabled: false }, rules: [], shortcuts: [], pages: [{ id: 'p', title: 'P', widgets: [] }],
    display: { finishSound: true, approvalSound: true, notifySound: true, finishTone: 'bell', approvalTone: 'dingdong', notifyTone: 'falling' } };
  await page.addInitScript((c) => { localStorage.setItem('cfg', c); localStorage.setItem('pb-demo-config', c); }, JSON.stringify(config));
  await page.goto('/panel/');
  await page.evaluate(() => import('/panel/main.js'));
  expect(await page.evaluate(() => typeof window.AudioContext)).toBe('undefined');
  expect((await run(page, 'busy', 'idle')).text).toContain('Build finished');
  await notify(page);
  await expect(page.locator('#toast')).toContainText('live');
  await ask(page);
  await expect(page.locator('#approval')).toBeVisible();

  await page.goto('/settings/#general');
  for (const sound of ['finish', 'approval', 'notify']) await page.locator(`#${sound}TonePlay`).click();
  await expect(page.locator('#notifyTone')).toHaveValue('falling');
  expect(errors).toEqual([]);
});

test('the Sound box shows only on notify rules, and a tick is saved in the rule', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => { localStorage.clear(); localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], display: {}, pages: [{ id: 'p', title: 'P', widgets: [] }],
    rules: [{ id: 'a', name: 'A', when: 'always', then: 'notify', text: 'x' }, { id: 'b', name: 'B', when: 'always', then: 'push', key: 'k' }] })); });
  await page.goto('/settings/#rules');
  const box = page.locator('.rule').getByRole('checkbox', { name: 'Sound', exact: true });
  await expect(box).toHaveCount(1);
  await expect(box).not.toBeChecked();
  await box.check();
  await expect.poll(() => page.evaluate(() => cfg.rules.map((r) => r.sound))).toEqual([true, undefined]);
});

// WorkBuddy turns end as completed, stopped or failed (#701): a failure reads as one (an error toast, shown even with the
// finish toast off), and a feed that went quiet (unknown) is not a finish, so it says nothing.
const runWorkBuddy = (page, ...states) => page.evaluate(async (list) => {
  const { notifyTransitions } = await import('/panel/main.js');
  document.getElementById('toast').className = 'toast';
  for (const status of list) notifyTransitions([{ id: 'workbuddy:toast-test', tool: 'workbuddy', name: 'Night build', status, recent: status !== 'unknown' }]);
  const t = document.getElementById('toast');
  return { on: t.classList.contains('on'), err: t.classList.contains('err'), ok: t.classList.contains('ok'), text: t.textContent };
}, states);

test('a WorkBuddy turn that completes shows the finished toast and chimes', async ({ page }) => {
  await load(page, { finishSound: true });
  const r = await runWorkBuddy(page, 'busy', 'completed');
  expect(r.on && r.ok).toBe(true);
  expect(r.text).toContain('Night build finished');
  expect(await tones(page)).toHaveLength(3);
});

test('a failed WorkBuddy turn reads as a failure, not as finished', async ({ page }) => {
  await load(page, { finishSound: true, finishToast: false });
  const r = await runWorkBuddy(page, 'busy', 'failed');
  expect(r.on && r.err).toBe(true);
  expect(r.text).toContain('Night build');
  expect(r.text).toContain('Failed');
  expect(r.text).not.toContain('finished');
  expect(await tones(page)).toEqual([]);
});

test('a WorkBuddy feed that goes quiet stays quiet', async ({ page }) => {
  await load(page, { finishSound: true });
  expect((await runWorkBuddy(page, 'busy', 'unknown')).on).toBe(false);
  expect(await tones(page)).toEqual([]);
});

test('a completed WorkBuddy turn follows the finished toast time too', async ({ page }) => {
  await page.clock.install();
  await load(page, { finishToastSec: 0 });
  expect((await runWorkBuddy(page, 'busy', 'completed')).on).toBe(true);
  await page.clock.runFor(60_000);
  expect(await toastOn(page), 'EXPECTED: still up after a minute').toBe(true);
});

test('custom uploaded notification sound plays on the panel and falls back to the built-in tone when unavailable (#1339)', async ({ page }) => {
  await load(page, { finishSound: true, finishSoundVolume: 80, finishTone: 'rising', notifySound: true, notifyTone: 'bell' });
  await page.evaluate(async () => {
    window.__decoded = [];
    window.__playedBuf = 0;
    window.AudioContext.prototype.decodeAudioData = function (ab) {
      window.__decoded.push(ab.byteLength);
      return Promise.resolve({ duration: 0.42 });
    };
    window.AudioContext.prototype.createBufferSource = function () {
      return { buffer: null, connect() {}, start() { window.__playedBuf += 1; } };
    };
    const real = window.fetch;
    window.fetch = (url, opts) => {
      const target = String(url);
      if (target.includes('/api/sound/finish')) {
        return Promise.resolve(new Response(new Uint8Array([82, 73, 70, 70, 36, 0, 0, 0, 87, 65, 86, 69, 102, 109, 116, 32]), { status: 200, headers: { 'Content-Type': 'audio/wav' } }));
      }
      if (target.includes('/api/sound/notify')) {
        return Promise.resolve(new Response('', { status: 404 }));
      }
      return real(url, opts);
    };
    const { cfg } = await import('/panel/main.js');
    cfg.soundRevs = { finish: '123', approval: null, notify: '456' };
  });

  await run(page, 'busy', 'idle');
  await expect.poll(() => page.evaluate(() => window.__playedBuf)).toBe(1);
  expect(await page.evaluate(() => window.__decoded)).toEqual([16]);

  // If the custom sound cannot be fetched for another kind, it falls back to the built-in tone
  await page.evaluate(async () => {
    window.__tones = [];
    const { playConfiguredSound } = await import('/panel/main.js');
    playConfiguredSound('notify', 70);
  });
  await expect.poll(async () => (await tones(page)).map((x) => x.freq)).toEqual([1047]);
});

test('Settings allows uploading, previewing, and clearing a custom notification sound (#1339)', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], pages: [{ id: 'p', title: 'P', widgets: [] }],
      display: { finishSound: true, approvalSound: false, notifySound: false, finishTone: 'rising' },
    }));
  });
  await page.goto('/settings/#general');
  await page.evaluate(() => {
    window.__soundDeleted = false;
    window.__soundUploaded = null;
    const real = window.fetch;
    window.fetch = (url, opts) => {
      const target = String(url);
      if (target.includes('/api/settings/sound')) {
        if (opts?.method === 'DELETE') {
          window.__soundDeleted = true;
          return Promise.resolve(new Response(JSON.stringify({ version: '3' }), { status: 200, headers: { 'Content-Type': 'application/json' } }));
        }
        window.__soundUploaded = opts?.headers?.['Content-Type'] || '';
        return Promise.resolve(new Response(JSON.stringify({ version: '2', rev: '999' }), { status: 200, headers: { 'Content-Type': 'application/json' } }));
      }
      return real(url, opts);
    };
  });

  await expect(page.locator('#finishToneUpload')).toBeEnabled();
  await expect(page.locator('#finishToneClear')).toBeHidden();

  await page.locator('#finishToneFile').setInputFiles({
    name: 'chime.wav',
    mimeType: 'audio/wav',
    buffer: Buffer.from('RIFF\x24\0\0\0WAVEfmt '),
  });
  await expect.poll(() => page.evaluate(() => window.__soundUploaded)).toBe('audio/wav');
  await expect(page.locator('#finishToneClear')).toBeVisible();
  await expect(page.locator('#finishToneCustom')).toBeVisible();

  await page.locator('#finishToneClear').click();
  await expect.poll(() => page.evaluate(() => window.__soundDeleted)).toBe(true);
  await expect(page.locator('#finishToneClear')).toBeHidden();
  await expect(page.locator('#finishToneCustom')).toBeHidden();
});

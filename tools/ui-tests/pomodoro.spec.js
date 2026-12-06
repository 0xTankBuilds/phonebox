// Pomodoro: focus / break, long breaks, an own sequence with rounds, against the web demo with a mocked clock.
const { test, expect } = require('@playwright/test');

const MIN = 60_000;

// Midday, not the real time: the widget counts today's sessions, so a run that started a few minutes before midnight
// crossed into a new day while the tests fast-forward and lost its tomatoes.
const NOON = new Date(2026, 0, 15, 12, 0, 0);

async function show(page, options, state = null) {
  await page.clock.install({ time: NOON });
  await page.goto('/panel/style.css');
  await page.evaluate(({ options, state }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'p', title: 'Focus', widgets: [{ id: 'pomo', type: 'pomodoro', x: 0, y: 0, w: 6, h: 6, options }] }],
    }));
    if (state) localStorage.setItem('pomo:p/pomo', JSON.stringify({ ...state, endsAt: state.endsAt && Date.now() + state.endsAt, day: new Date().toDateString() }));
  }, { options, state });
  await page.goto('/panel/');
  const w = page.locator('.w-pomodoro');
  await expect(w).toBeVisible();
  return {
    w,
    label: w.locator('.g-label'),
    sub: w.locator('.g-sub'),
    play: () => w.locator('.pb.main').click(),
    reset: () => w.locator('.pb').first().click(),
    skip: () => w.locator('.pb').last().click(),
  };
}

test('the icon-only buttons have names, and the start button follows the state', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1 });
  await expect(p.w.getByRole('button', { name: 'Restart', exact: true })).toBeVisible();
  await expect(p.w.getByRole('button', { name: 'Skip to the next step' })).toBeVisible();
  await expect(p.w.getByRole('button', { name: 'Start', exact: true })).toBeVisible();
  await p.play();
  await expect(p.w.getByRole('button', { name: 'Pause', exact: true })).toBeVisible();
});

test('Pomodoro fixture configuration survives delayed default initialization', async ({ page }) => {
  const { gatedLayout } = require('./layout-ordering');
  expect(await gatedLayout(page, p => show(p, { sequence: '25 focus, lunch' }))).toEqual(['p']);
});

test('without new options it alternates focus and break as before', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1 });
  await expect(p.label).toHaveText('Focus');
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  await expect(p.sub.locator('.ico')).toHaveCount(1);
  await expect(p.sub.locator('.sr-only')).toHaveText('Sessions completed today: 1'); // the icons are hidden from screen readers
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Focus');
  await expect(p.w).toHaveClass(/run/);
});

test('a long break comes after every N focus sessions', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, longEvery: 2, longBreak: 2 });
  await expect(p.label).toHaveText('Focus 1/2');
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Focus 2/2');
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Long break');
  await expect(p.w).toHaveClass(/long/);
  await expect(page.locator('#toast')).toContainText('long break');
  await page.clock.fastForward(2 * MIN + 1500);
  await expect(p.label).toHaveText('Focus 1/2');
});

test('an own sequence runs its rounds and then stops', async ({ page }) => {
  const p = await show(page, { sequence: '1 focus, 1 long', rounds: 2 });
  await expect(p.sub).toHaveText('Round 1/2 · No sessions yet today');
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Long break');
  await page.clock.fastForward(MIN + 1500);
  await expect(p.sub).toHaveText(/^Round 2\/2 ·/);
  await expect(p.sub.locator('.ico')).toHaveCount(1);
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Long break');
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Sequence finished');
  await expect(p.label).toHaveText('Focus');
  await expect(p.w).not.toHaveClass(/run/);
  await expect(p.sub).toHaveText(/^Round 1\/2 ·/);
  await expect(p.sub.locator('.ico')).toHaveCount(2);
});

test('reset restarts the step, and pressed again the whole sequence', async ({ page }) => {
  const p = await show(page, { sequence: 'focus 1, break 1, focus 1' });
  await p.skip();
  await p.skip();
  await expect(p.label).toHaveText('Focus 2/2');
  await p.play();
  await page.clock.fastForward(20_000);
  await p.reset();
  await expect(p.label).toHaveText('Focus 2/2'); // this step again
  await p.reset();
  await expect(p.label).toHaveText('Focus 1/2'); // the sequence again
});

test('a sequence it cannot read says so and falls back to focus and break', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, sequence: '25 focus, lunch' });
  await expect(p.sub).toHaveText('Sequence not understood: "lunch"');
  await expect(p.label).toHaveText('Focus');
});

test('a timer running before the update keeps running', async ({ page }) => {
  // state saved by the earlier focus / break widget: a break with 30 s to go, two sessions today
  const p = await show(page, { focus: 1, break: 1 }, { phase: 'break', endsAt: 30_000, left: MIN, count: 2 });
  await expect(p.label).toHaveText('Break');
  await expect(p.w).toHaveClass(/run/);
  await expect(p.sub.locator('.ico')).toHaveCount(2);
  await page.clock.fastForward(31_000);
  await expect(p.label).toHaveText('Focus');
});

test('the message names the step that starts next', async ({ page }) => {
  const p = await show(page, { sequence: '1 break, 1 long, 1 focus, 1 focus' });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Time for a long break');
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Back to focus');
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Next focus session');
});

test('a sequence longer than 48 steps is refused, not cut short', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, sequence: Array(49).fill('1 focus').join(', ') });
  await expect(p.sub).toHaveText('Sequence not understood: "more than 48 steps"');
});

// Sound when a step ends (#267). The AudioContext is stubbed: each started tone is recorded with its pitch and loudness.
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
        o.start = (at) => window.__tones.push({ freq: o.freq, peak: o.gain ? o.gain.peak : 0, at });
        return o;
      }
    };
  });
}
const tones = (page) => page.evaluate(() => window.__tones);

test('with the sound option on, a step end plays a tone at the chosen volume', async ({ page }) => {
  await stubAudio(page);
  const p = await show(page, { focus: 1, break: 1, sound: true, soundVolume: 50 });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  const half = await tones(page);
  expect(half.length).toBeGreaterThan(0);
  // the same chime at full volume is twice as loud
  await page.evaluate(async () => { window.__tones = []; (await import('/panel/main.js')).chime(100); });
  const full = await tones(page);
  expect(half[0].peak).toBeGreaterThan(0);
  expect(half[0].peak / full[0].peak).toBeCloseTo(0.5, 5);
});

test('without the sound option a step end stays silent, as before', async ({ page }) => {
  await stubAudio(page);
  const p = await show(page, { focus: 1, break: 1 });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  expect(await tones(page)).toEqual([]);
});

test('the end of the whole sequence sounds different from a step end', async ({ page }) => {
  await stubAudio(page);
  const p = await show(page, { sequence: '1 focus, 1 break', rounds: 1, sound: true });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  const step = (await tones(page)).map((x) => x.freq);
  await page.evaluate(() => { window.__tones = []; });
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Sequence finished');
  const done = (await tones(page)).map((x) => x.freq);
  expect(step.length).toBeGreaterThan(0);
  expect(done.length).toBeGreaterThan(0);
  expect(done).not.toEqual(step);
});

test('the night screen keeps the chime silent, as it does the vibration', async ({ page }) => {
  await stubAudio(page);
  await page.clock.install({ time: NOON });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: true, start: '11:00', end: '13:00' }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'p', title: 'Focus', widgets: [{ id: 'pomo', type: 'pomodoro', x: 0, y: 0, w: 6, h: 6, options: { sound: true } }] }],
    }));
  });
  await page.goto('/panel/');
  await expect(page.locator('body')).toHaveClass(/night/);
  await page.evaluate(async () => (await import('/panel/main.js')).chime(100));
  expect(await tones(page)).toEqual([]);
});

// A focus step that ended while the panel was closed is counted when the panel opens. With the schedule saying night,
// that must not ring: nightOn is still unset while the widgets are first built (#305 review).
async function openWithExpiredStep(page, night) {
  await stubAudio(page);
  await page.addInitScript(() => {
    window.__buzz = []; // the phone bridge, recording vibrations
    window.Android = { battery: () => '{}', transport: () => 'usb', version: () => 'test', haptic() {}, buzz: (p) => window.__buzz.push(p),
      setBrightness() {}, setVolumeKeys() {}, is24Hour: () => true };
  });
  await page.clock.install({ time: NOON });
  await page.goto('/panel/style.css');
  await page.evaluate((night) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: night ? { enabled: true, start: '11:00', end: '13:00' } : { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'p', title: 'Focus', widgets: [{ id: 'pomo', type: 'pomodoro', x: 0, y: 0, w: 6, h: 6, options: { focus: 1, break: 1, sound: true } }] }],
    }));
    localStorage.setItem('pomo:p/pomo', JSON.stringify({ phase: 'focus', step: 0, round: 0, endsAt: Date.now() - 60_000, left: 60_000, count: 0, day: new Date().toDateString() }));
  }, night);
  await page.goto('/panel/');
  await expect(page.locator('.w-pomodoro .g-label')).toHaveText('Break'); // the finished step was counted
}

test('a step that ended while the panel was closed stays silent when the panel opens at night', async ({ page }) => {
  await openWithExpiredStep(page, true);
  await expect(page.locator('body')).toHaveClass(/night/);
  expect(await tones(page)).toEqual([]);
  expect(await page.evaluate(() => window.__buzz)).toEqual([]);
});

test('the same step rings once when the panel opens in the day, as before', async ({ page }) => {
  await openWithExpiredStep(page, false);
  await expect(page.locator('body')).not.toHaveClass(/night/);
  expect((await tones(page)).length).toBeGreaterThan(0);
  expect(await page.evaluate(() => window.__buzz.length)).toBe(1);
});

test('the audio output is let go a moment after the chime, and the next chime takes it again', async ({ page }) => {
  await stubAudio(page);
  await show(page, { focus: 1, break: 1, sound: true });
  await page.evaluate(async () => (await import('/panel/main.js')).chime(60));
  expect(await page.evaluate(() => window.__audio.state)).toBe('running');
  await page.clock.fastForward(2000);
  expect(await page.evaluate(() => window.__audio.state)).toBe('suspended');
  await page.evaluate(async () => { window.__tones = []; (await import('/panel/main.js')).chime(60); });
  expect(await page.evaluate(() => window.__audio.state)).toBe('running');
  expect((await tones(page)).length).toBeGreaterThan(0);
});

// A slow phone's output plays only 0.3 to 0.4 s after the context is resumed: tones scheduled before the resume has
// finished, or right after it, were lost and the whole chime stayed silent.
test('a chime on the resumed audio output waits for the resume and starts later, so a slow phone plays all of it', async ({ page }) => {
  await stubAudio(page);
  await show(page, { focus: 1, break: 1, sound: true });
  await page.evaluate(async () => (await import('/panel/main.js')).chime(60));
  expect((await tones(page)).map(t => t.at)).toEqual([0.02, 0.27]); // already running: right away
  await page.clock.fastForward(2000);
  expect(await page.evaluate(() => window.__audio.state)).toBe('suspended');

  await page.evaluate(async () => {
    const audio = window.__audio;
    window.__tones = [];
    audio.currentTime = 10;
    audio.resume = () => new Promise((done) => { window.__resumed = () => { audio.state = 'running'; done(); }; });
    (await import('/panel/main.js')).chime(60);
  });
  expect(await tones(page)).toEqual([]); // nothing is scheduled on an output that isn't running yet
  await page.evaluate(() => window.__resumed());
  const at = (await tones(page)).map(t => t.at);
  expect(at.length).toBe(2);
  expect(at[0]).toBeCloseTo(10.4);
  expect(at[1]).toBeCloseTo(10.65);
  // and the output is let go again after the later tones
  await page.clock.fastForward(1700);
  expect(await page.evaluate(() => window.__audio.state)).toBe('running');
  await page.clock.fastForward(300);
  expect(await page.evaluate(() => window.__audio.state)).toBe('suspended');
});

// A resume that takes over 3 s (a browser waiting for a tap) drops the chime, and still lets the output sleep again.
test('a chime whose resume comes too late is dropped and the output is let go again', async ({ page }) => {
  await stubAudio(page);
  await show(page, { focus: 1, break: 1, sound: true });
  await page.evaluate(async () => (await import('/panel/main.js')).chime(60));
  await page.clock.fastForward(2000);
  expect(await page.evaluate(() => window.__audio.state)).toBe('suspended');
  await page.evaluate(async () => {
    const audio = window.__audio;
    window.__tones = [];
    audio.resume = () => new Promise((done) => { window.__resumed = () => { audio.state = 'running'; done(); }; });
    (await import('/panel/main.js')).chime(60);
  });
  await page.clock.fastForward(3500);
  await page.evaluate(() => window.__resumed());
  expect(await tones(page)).toEqual([]);
  expect(await page.evaluate(() => window.__audio.state)).toBe('running');
  await page.clock.fastForward(1100);
  expect(await page.evaluate(() => window.__audio.state)).toBe('suspended');
});

test('Pomodoro widgets with the same sequence share one timer across pages, and another sequence keeps its own (#741)', async ({ page }) => {
  await page.clock.install({ time: NOON });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    const pomo = (id, options) => ({ id, type: 'pomodoro', x: 0, y: 0, w: 6, h: 6, options });
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'a', title: 'A', widgets: [pomo('one', { focus: 25, break: 5 })] },
        { id: 'b', title: 'B', widgets: [pomo('two', { focus: 25, break: 5 }), { ...pomo('other', { focus: 50, break: 10 }), x: 6 }] }],
    }));
  });
  await page.goto('/panel/');
  const one = page.locator('.page').nth(0).locator('.w-pomodoro');
  const two = page.locator('.page').nth(1).locator('.w-pomodoro').nth(0);
  const other = page.locator('.page').nth(1).locator('.w-pomodoro').nth(1);
  await expect(one).toBeVisible();
  await one.locator('.pb.main').click();
  await page.clock.fastForward(MIN);
  await expect(two).toHaveClass(/\brun\b/);
  await expect(two.locator('.g-val')).toHaveText('24:00');
  await expect(other).not.toHaveClass(/\brun\b/);
  await expect(other.locator('.g-val')).toHaveText('50:00');
  // the state saved last survives a reload, whichever widget it was saved by
  await two.evaluate((el) => el.querySelector('.pb.main').click()); // paused from page B
  await page.reload();
  await expect(page.locator('.page').nth(0).locator('.w-pomodoro .g-val')).toHaveText('24:00');
  await expect(page.locator('.page').nth(0).locator('.w-pomodoro')).not.toHaveClass(/\brun\b/);
});

// ---- "Start each step with a tap" (#1072): when a step ends the timer waits on the next one until ▶ is tapped

test('with "Start each step with a tap" it waits after focus, break and long break until ▶ starts the next step', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, longEvery: 2, longBreak: 1, tapToStart: true });
  const time = p.w.locator('.g-val');
  const waitsOn = async (label) => {
    await expect(p.label).toHaveText(label);
    await expect(p.w).not.toHaveClass(/\brun\b/);
    await expect(time).toHaveText('1:00');
    await page.clock.fastForward(5 * MIN); // nobody is there: it still waits
    await expect(p.label).toHaveText(label);
    await expect(time).toHaveText('1:00');
    await expect(p.w.getByRole('button', { name: 'Start', exact: true })).toBeVisible();
  };
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(page.locator('#toast')).toContainText('Time for a break'); // it still says what comes next
  await waitsOn('Break');
  await expect(p.sub.locator('.sr-only')).toHaveText('Sessions completed today: 1');
  await p.play();
  await expect(p.w).toHaveClass(/\brun\b/);
  await page.clock.fastForward(MIN + 1500);
  await waitsOn('Focus 2/2');
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await waitsOn('Long break');
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await waitsOn('Focus 1/2');
});

test('with "Start each step with a tap" off, the next step starts by itself, as before', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, tapToStart: false });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  await expect(p.w).toHaveClass(/\brun\b/);
});

test('a step waiting for a tap still waits after the panel restarts', async ({ page }) => {
  const p = await show(page, { focus: 1, break: 1, tapToStart: true });
  await p.play();
  await page.clock.fastForward(MIN + 1500);
  await expect(p.label).toHaveText('Break');
  await page.reload();
  const w = page.locator('.w-pomodoro');
  await expect(w.locator('.g-label')).toHaveText('Break');
  await page.clock.fastForward(5 * MIN);
  await expect(w).not.toHaveClass(/\brun\b/);
  await expect(w.locator('.g-val')).toHaveText('1:00');
});

test('a Pomodoro that waits for a tap and one that does not keep their own timers, even with the same sequence', async ({ page }) => {
  await page.clock.install({ time: NOON });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    const pomo = (id, x, options) => ({ id, type: 'pomodoro', x, y: 0, w: 6, h: 6, options });
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], display: { idleReturnSec: 0 },
      pages: [{ id: 'a', title: 'A', widgets: [pomo('auto', 0, { focus: 25, break: 5 }), pomo('tap', 6, { focus: 25, break: 5, tapToStart: true })] }],
    }));
  });
  await page.goto('/panel/');
  const auto = page.locator('.w-pomodoro').nth(0), tap = page.locator('.w-pomodoro').nth(1);
  await auto.locator('.pb.main').click();
  await page.clock.fastForward(MIN);
  await expect(auto.locator('.g-val')).toHaveText('24:00');
  await expect(tap).not.toHaveClass(/\brun\b/);
  await expect(tap.locator('.g-val')).toHaveText('25:00');
});

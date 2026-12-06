const { test, expect } = require('@playwright/test');

// The Pet widget's sounds (widgets/pet-voice.js and its "sound" option, off by default): a bloop on a tap, a babble in
// its mood when something happens, silence with the option off and on the night screen. The AudioContext is faked so
// the tests can see what would have played.
const QUIET = { reactAi: false, reactPc: false, reactCi: false, reactMusic: false, reactQuota: false };

async function voice(page, fn) {
  await page.goto('/panel/');
  return page.evaluate(async (src) => {
    const m = await import('/panel/widgets/pet-voice.js');
    const mood = await import('/panel/widgets/pet-mood.js');
    return new Function('m', 'mood', `return (${src})(m, mood);`)(m, mood);
  }, fn.toString());
}

test('each mood has its own babble: sad is low and slow, happy high and quick, surprised rises', async ({ page }) => {
  const out = await voice(page, ({ babblePlan, touchPlan, planLength, VOICE_MOODS }, { MOODS }) => {
    const avg = (p) => p.reduce((s, x) => s + x.to, 0) / p.length;
    const by = Object.fromEntries(VOICE_MOODS.map((m) => [m, babblePlan(m, 42)]));
    return {
      everyMood: MOODS.every((m) => VOICE_MOODS.includes(m)),
      sadLower: avg(by.sad) < avg(by.idle) && avg(by.idle) < avg(by.happy),
      sadSlower: by.sad[1].at - by.sad[0].at > by.happy[1].at - by.happy[0].at,
      sadFalls: by.sad[0].to > by.sad.at(-1).to,
      surprisedRises: by.surprised.at(-1).to > by.surprised[0].to,
      same: JSON.stringify(babblePlan('love', 7)) === JSON.stringify(babblePlan('love', 7)),
      seeded: JSON.stringify(babblePlan('happy', 1)) !== JSON.stringify(babblePlan('happy', 2)),
      unknownIsIdle: JSON.stringify(babblePlan('nonsense', 42)) === JSON.stringify(by.idle),
      short: Object.values(by).every((p) => planLength(p) < 1.5),
      sane: Object.values(by).flat().concat(touchPlan('happy'), touchPlan('love'), touchPlan('surprised'))
        .every((x) => x.to > 100 && x.to < 2000 && x.from > 100 && x.len > 0),
    };
  });
  expect(out).toEqual({ everyMood: true, sadLower: true, sadSlower: true, sadFalls: true, surprisedRises: true, same: true,
    seeded: true, unknownIsIdle: true, short: true, sane: true });
});

test('it babbles only when something starts, with the sound on, and not more than once in 20 s', async ({ page }) => {
  const out = await voice(page, (_, { babbles, petOptions, BABBLE_GAP_MS }) => {
    const on = petOptions({ sound: true }), off = petOptions({});
    const now = 100_000;
    return {
      off: babbles('free', 'ai-waiting', off, 0, now),
      starts: ['ai-waiting', 'ci-failed', 'pc-hot', 'quota-high', 'ai-done', 'ci-passed'].every((r) => babbles('free', r, on, 0, now)),
      // what lasts and comes and goes keeps quiet, and so do a tap (it bloops instead), sleep and its own moods
      quiet: ['ai-busy', 'music', 'touch', 'sleep', 'free'].some((r) => babbles('ai-waiting', r, on, 0, now)),
      same: babbles('ai-waiting', 'ai-waiting', on, 0, now),
      tooSoon: babbles('free', 'ci-failed', on, now - BABBLE_GAP_MS + 1, now),
      later: babbles('free', 'ci-failed', on, now - BABBLE_GAP_MS, now),
      volume: [petOptions({ soundVolume: 5 }).soundVolume, petOptions({ soundVolume: 500 }).soundVolume, off.soundVolume],
    };
  });
  expect(out).toEqual({ off: false, starts: true, quiet: false, same: false, tooSoon: false, later: true, volume: [10, 100, 50] });
});

async function layout(page, options, night = { enabled: false }) {
  await page.addInitScript(() => {
    window.__notes = [];
    class Param { setValueAtTime(v) { this.v = v; } linearRampToValueAtTime(v) { this.peak = Math.max(this.peak || 0, v); } exponentialRampToValueAtTime(v) { this.end = v; } }
    class Node { connect() {} }
    window.AudioContext = class {
      constructor() { this.state = 'running'; this.currentTime = 0; this.destination = new Node(); }
      resume() { this.state = 'running'; return Promise.resolve(); }
      suspend() { this.state = 'suspended'; return Promise.resolve(); }
      createBiquadFilter() { const f = new Node(); f.frequency = {}; return f; }
      createGain() { const g = new Node(); g.gain = new Param(); return g; }
      createOscillator() {
        const o = new Node(); o.frequency = new Param();
        o.connect = (g) => { o.gain = g; };
        o.start = (at) => window.__notes.push({ wave: o.type, to: o.frequency.end, at, peak: o.gain && o.gain.gain.peak });
        o.stop = () => {};
        return o;
      }
    };
  });
  await page.goto('/panel/');
  await page.evaluate(({ options, night }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night, shortcuts: [],
      pages: [{ id: 'p', title: 'P', enabled: true, widgets: [{ id: 'pet', type: 'pet', x: 0, y: 0, w: 6, h: 6, options }] }] }));
  }, { options, night });
  await page.reload();
  await expect(page.locator('.w-pet')).toBeAttached();
  // until the config loads the panel follows the default night hours, so a run at night starts on the night screen
  if (!night.enabled) await expect(page.locator('body')).not.toHaveClass(/night/);
}
const notes = (page) => page.evaluate(() => window.__notes.splice(0));
// a screen reader's activation: a tap that needs no pointer, so it works under the night screen too
const tap = (page) => page.locator('.w-pet .pet-svg').evaluate((svg) => svg.dispatchEvent(new MouseEvent('click', { bubbles: true, detail: 0 })));
// the demo computer's CPU at 100%, in every state the demo hands the panel from now on
const hot = (page) => page.evaluate(async () => {
  const { D } = await import('/panel/main.js');
  let state = D.state;
  window.__hot = true; // a test can cool it down again
  const heat = (v) => { if (v && v.pc && window.__hot) v.pc = { ...v.pc, cpu: 100 }; return v; };
  heat(state);
  Object.defineProperty(D, 'state', { configurable: true, enumerable: true, get: () => state, set: (v) => { state = heat(v); } });
});

test('with the sound off a tap and a hot computer make no sound', async ({ page }) => {
  await layout(page, { ...QUIET, reactPc: true, cpuHigh: 100 });
  await page.waitForTimeout(3200);
  await tap(page);
  await hot(page);
  await expect(page.locator('.w-pet')).toHaveAttribute('data-reason', 'pc-hot', { timeout: 5000 });
  expect(await notes(page)).toEqual([]);
});

test('with the sound on a tap bloops at its volume, and a quick run of taps makes one sound', async ({ page }) => {
  await layout(page, { ...QUIET, sound: true, soundVolume: 100 });
  await tap(page);
  const one = await notes(page);
  expect(one.length).toBeGreaterThan(0);
  expect(one.length).toBeLessThan(3);
  expect(one[0].peak).toBeCloseTo(0.3);
  await page.waitForTimeout(200);
  for (let i = 0; i < 4; i++) await tap(page);
  expect((await notes(page)).length).toBeLessThan(3);
});

test('with the sound on it babbles in its mood when the computer turns hot, but not for what was going on at the start', async ({ page }) => {
  await layout(page, { ...QUIET, reactPc: true, cpuHigh: 100, sound: true });
  // hot from the start: it pulls the face without a word
  await hot(page);
  await expect(page.locator('.w-pet')).toHaveAttribute('data-reason', 'pc-hot', { timeout: 2500 });
  await page.waitForTimeout(500);
  expect(await notes(page)).toEqual([]);

  // later: it cools down, then turns hot again and says so
  await layout(page, { ...QUIET, reactPc: true, cpuHigh: 100, sound: true });
  await page.waitForTimeout(3200);
  await hot(page);
  await expect(page.locator('.w-pet')).toHaveAttribute('data-reason', 'pc-hot', { timeout: 5000 });
  const said = await notes(page);
  const hotVoice = await page.evaluate(async () => (await import('/panel/widgets/pet-voice.js')).babblePlan('hot', 1));
  expect(said.length).toBe(hotVoice.length);
  expect(said.every((x) => x.wave === hotVoice[0].wave)).toBe(true);
});

test('a tap passing does not make what was already going on new again', async ({ page }) => {
  await layout(page, { ...QUIET, reactPc: true, cpuHigh: 100, sound: true });
  await hot(page);
  const w = page.locator('.w-pet');
  await expect(w).toHaveAttribute('data-reason', 'pc-hot', { timeout: 2500 });
  await page.waitForTimeout(3200);
  await tap(page);
  await expect(w).toHaveAttribute('data-reason', 'touch');
  const bloop = await notes(page);
  expect(bloop.length).toBeGreaterThan(0);
  expect(bloop.length).toBeLessThan(3);
  // the tap's face passes and it is hot again, as it was all along: no babble
  await expect(w).toHaveAttribute('data-reason', 'pc-hot', { timeout: 4000 });
  await page.waitForTimeout(300);
  expect(await notes(page)).toEqual([]);
});

test('what stops and starts again under a tap\'s face is new, and it says so once the face has passed', async ({ page }) => {
  await layout(page, { ...QUIET, reactPc: true, cpuHigh: 100, sound: true });
  await hot(page);
  const w = page.locator('.w-pet');
  await expect(w).toHaveAttribute('data-reason', 'pc-hot', { timeout: 2500 });
  await page.waitForTimeout(3200);
  await tap(page);
  await notes(page); // the bloop
  // it cools down and heats up again while the tap's face shows: two state updates delivered at once, well inside it
  await page.evaluate(async () => {
    const { D, emit } = await import('/panel/main.js');
    window.__hot = false;
    D.state = { ...D.state, pc: { ...D.state.pc, cpu: 10 } };
    emit('state');
    window.__hot = true;
    D.state = { ...D.state };
    emit('state');
  });
  await expect(w).toHaveAttribute('data-reason', 'touch');
  await expect(w).toHaveAttribute('data-reason', 'pc-hot', { timeout: 4000 });
  await expect.poll(async () => (await page.evaluate(() => window.__notes.length)), { timeout: 3000 }).toBeGreaterThan(0);
  const said = await notes(page);
  const hotVoice = await page.evaluate(async () => (await import('/panel/widgets/pet-voice.js')).babblePlan('hot', 1));
  expect(said.length).toBe(hotVoice.length); // a babble in the hot voice, not another bloop
});

test('what started while it was on a far page is not said when it comes back', async ({ page }) => {
  await page.addInitScript(() => {
    window.__notes = [];
    class Param { setValueAtTime(v) { this.v = v; } linearRampToValueAtTime() {} exponentialRampToValueAtTime(v) { this.end = v; } }
    class Node { connect() {} }
    window.AudioContext = class {
      constructor() { this.state = 'running'; this.currentTime = 0; this.destination = new Node(); }
      resume() { return Promise.resolve(); } suspend() { return Promise.resolve(); }
      createBiquadFilter() { const f = new Node(); f.frequency = {}; return f; }
      createGain() { const g = new Node(); g.gain = new Param(); return g; }
      createOscillator() { const o = new Node(); o.frequency = new Param(); o.start = () => window.__notes.push(1); o.stop = () => {}; return o; }
    };
  });
  await page.goto('/panel/');
  const empty = (id) => ({ id, title: id, enabled: true, widgets: [] });
  await page.evaluate((pages) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], pages }));
  }, [{ id: 'p', title: 'P', enabled: true, widgets: [{ id: 'pet', type: 'pet', x: 0, y: 0, w: 6, h: 6,
    options: { ...QUIET, reactPc: true, cpuHigh: 100, sound: true } }] }, empty('two'), empty('three')]);
  await page.reload();
  const w = page.locator('.w-pet');
  await expect(w).toBeAttached();
  await expect(page.locator('body')).not.toHaveClass(/night/);
  await page.waitForTimeout(3200);
  // two pages away it gets no updates; the computer turns hot meanwhile
  await page.evaluate(async () => (await import('/panel/main.js')).goPage(2, true));
  await hot(page);
  await page.waitForTimeout(3000);
  await page.evaluate(async () => (await import('/panel/main.js')).goPage(0, true));
  await expect(w).toHaveAttribute('data-reason', 'pc-hot', { timeout: 4000 });
  await page.waitForTimeout(500);
  expect(await notes(page)).toEqual([]);
});

test('the night screen keeps it quiet', async ({ page }) => {
  const NOON = new Date(2026, 0, 1, 12, 0, 0).getTime();
  await page.clock.install({ time: NOON });
  await layout(page, { ...QUIET, sound: true }, { enabled: true, start: '11:00', end: '13:00' });
  await expect(page.locator('body')).toHaveClass(/night/);
  await tap(page);
  expect(await notes(page)).toEqual([]);
});

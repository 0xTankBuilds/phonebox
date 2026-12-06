const { test, expect } = require('@playwright/test');

// The Pet widget's rules (widgets/pet-mood.js): which face wins when several things happen at once, the switches that
// turn a group of reactions off, and the changes (a finished turn, a CI that turns green) it has to notice itself.
async function run(page, fn) {
  await page.goto('/panel/');
  return page.evaluate(async (src) => {
    const m = await import('/panel/widgets/pet-mood.js');
    return new Function('m', `return (${src})(m);`)(m);
  }, fn.toString());
}

test('the priority list: each rule wins over the one below it', async ({ page }) => {
  const out = await run(page, ({ petMood, petOptions }) => {
    const opts = petOptions({});
    const now = 1_000_000;
    const all = { touchAt: now - 100, touchMood: 'love', aiWaiting: true, ciFailed: true, cpu: 99, aiBusy: true,
      quotaMax: 95, musicPlaying: true, aiDoneAt: now - 1000, ciPassedAt: now - 1000, activeAt: now };
    const order = ['touchAt', 'aiWaiting', 'ciFailed', 'cpu', 'aiBusy', 'quotaMax', 'musicPlaying', 'aiDoneAt', 'ciPassedAt'];
    const seen = [];
    const s = { ...all };
    for (const key of order) { seen.push(petMood(s, opts, now).reason); delete s[key]; }
    seen.push(petMood(s, opts, now).reason);
    return { seen, touch: petMood(all, opts, now).mood };
  });
  expect(out.seen).toEqual(['touch', 'ai-waiting', 'ci-failed', 'pc-hot', 'ai-busy', 'quota-high', 'music', 'ai-done', 'ci-passed', 'free']);
  expect(out.touch).toBe('love');
});

test('the faces each reason pulls', async ({ page }) => {
  const out = await run(page, ({ petMood, petOptions }) => {
    const o = petOptions({}), now = 5_000_000;
    const f = (s) => petMood({ activeAt: now, ...s }, o, now).mood;
    return [f({ aiWaiting: true }), f({ ciFailed: true }), f({ gpuTemp: 85 }), f({ ram: 95 }), f({ aiBusy: true }),
      f({ quotaMax: 92 }), f({ musicPlaying: true }), f({ aiDoneAt: now - 10 }), f({}), f({ freeMood: 'love' }), f({ freeMood: 'nonsense' })];
  });
  expect(out).toEqual(['surprised', 'sad', 'hot', 'hot', 'focused', 'sad', 'headphones', 'happy', 'idle', 'love', 'idle']);
});

test('a switched-off group is skipped, and the CPU threshold is the option', async ({ page }) => {
  const out = await run(page, ({ petMood, petOptions }) => {
    const now = 9_000_000, s = { aiWaiting: true, aiBusy: true, ciFailed: true, cpu: 70, musicPlaying: true, activeAt: now };
    const r = (o, extra = {}) => petMood({ ...s, ...extra }, petOptions(o), now).reason;
    return {
      noAi: r({ reactAi: false }),
      noAiCi: r({ reactAi: false, reactCi: false }),
      cpu70: r({ reactAi: false, reactCi: false, cpuHigh: 60 }),
      noneButMedia: r({ reactAi: false, reactCi: false, reactPc: false }),
      none: r({ reactAi: false, reactCi: false, reactPc: false, reactMusic: false }),
      clamped: petOptions({ cpuHigh: 5, sleepAfter: 0 }),
      bad: petOptions({ cpuHigh: 'x', sleepAfter: null }),
    };
  });
  expect(out.noAi).toBe('ci-failed');
  expect(out.noAiCi).toBe('music'); // 70 % is under the default 85 %
  expect(out.cpu70).toBe('pc-hot');
  expect(out.noneButMedia).toBe('music');
  expect(out.none).toBe('free');
  expect(out.clamped).toMatchObject({ cpuHigh: 50, sleepAfterMs: 60_000 });
  expect(out.bad).toMatchObject({ cpuHigh: 85, sleepAfterMs: 60_000 });
});

test('music and quotas have a switch each', async ({ page }) => {
  const out = await run(page, ({ petMood, petOptions }) => {
    const now = 9_500_000, s = { quotaMax: 95, musicPlaying: true, activeAt: now };
    const r = (o) => petMood(s, petOptions(o), now).reason;
    return {
      both: r({}),
      quotaOnly: r({ reactMusic: false }),
      musicOnly: r({ reactQuota: false }),
      neither: r({ reactMusic: false, reactQuota: false }),
    };
  });
  expect(out.both).toBe('quota-high');
  expect(out.quotaOnly).toBe('quota-high');
  expect(out.musicOnly).toBe('music');
  expect(out.neither).toBe('free');
});

test('a tap and a cheer expire, and it falls asleep after the quiet time', async ({ page }) => {
  const out = await run(page, ({ petMood, petOptions, TOUCH_MS, CHEER_MS }) => {
    const o = petOptions({ sleepAfter: 5 }), t0 = 10_000_000;
    return {
      tapLater: petMood({ touchAt: t0, activeAt: t0 }, o, t0 + TOUCH_MS + 1).reason,
      cheerLater: petMood({ aiDoneAt: t0, activeAt: t0 }, o, t0 + CHEER_MS + 1).reason,
      awake: petMood({ activeAt: t0 }, o, t0 + 5 * 60_000 - 1).reason,
      asleep: petMood({ activeAt: t0 }, o, t0 + 5 * 60_000).mood,
      tapWakes: petMood({ activeAt: t0, touchAt: t0 + 5 * 60_000 }, o, t0 + 5 * 60_000 + 10).reason,
      // a signal still wins over sleep
      busyAsleep: petMood({ activeAt: t0, aiBusy: true }, o, t0 + 60 * 60_000).reason,
    };
  });
  expect(out).toEqual({ tapLater: 'free', cheerLater: 'free', awake: 'free', asleep: 'sleepy', tapWakes: 'touch', busyAsleep: 'ai-busy' });
});

test('readSignals notices a finished turn and a CI that turned green, but not on the first reading', async ({ page }) => {
  const out = await run(page, ({ readSignals, worstCi }) => {
    const pr = (ci) => ({ repo: 'a/b', number: 1, ci });
    let r = readSignals({ sessions: [{ id: 'a', status: 'idle' }], prs: [pr('SUCCESS')] }, null, 100);
    const first = { aiDoneAt: r.signals.aiDoneAt, ciPassedAt: r.signals.ciPassedAt };
    r = readSignals({ sessions: [{ id: 'a', status: 'busy' }], prs: [pr('FAILURE'), pr('PENDING')] }, r.memory, 200);
    const busy = { aiBusy: r.signals.aiBusy, ciFailed: r.signals.ciFailed };
    r = readSignals({ sessions: [{ id: 'a', status: 'idle' }], prs: [pr('SUCCESS')] }, r.memory, 300);
    const done = { aiDoneAt: r.signals.aiDoneAt, ciPassedAt: r.signals.ciPassedAt, aiBusy: r.signals.aiBusy };
    // missing data (no work frame yet, GitHub not set up) keeps what was known instead of counting as a change
    r = readSignals({}, r.memory, 400);
    const missing = { aiDoneAt: r.signals.aiDoneAt, ci: r.memory.ci };
    const waiting = readSignals({ sessions: [{ id: 'x', status: 'waiting' }] }).signals.aiWaiting;
    const approval = readSignals({ approvalPending: true }).signals.aiWaiting;
    return { first, busy, done, missing, waiting, approval,
      worst: [worstCi([]), worstCi([pr('SUCCESS'), pr('PENDING')]), worstCi([pr('ERROR')]), worstCi([{}]), worstCi(null)] };
  });
  expect(out.first).toEqual({ aiDoneAt: 0, ciPassedAt: 0 });
  expect(out.busy).toEqual({ aiBusy: true, ciFailed: true });
  expect(out.done).toEqual({ aiDoneAt: 300, ciPassedAt: 300, aiBusy: false });
  expect(out.missing).toEqual({ aiDoneAt: 300, ci: 'SUCCESS' });
  expect(out.waiting).toBe(true);
  expect(out.approval).toBe(true);
  expect(out.worst).toEqual([null, 'PENDING', 'FAILURE', null, null]);
});

test('the quiet time counts from the last tap or the last reaction, whichever came later', async ({ page }) => {
  // the widget sets activeAt while a reaction shows; a reaction that clears after the tap restarts the quiet time
  const out = await run(page, ({ petMood, petOptions }) => {
    const o = petOptions({ sleepAfter: 5 }), tap = 20_000_000, cleared = tap + 6 * 60_000;
    const s = { touchAt: tap, activeAt: cleared };
    return [petMood(s, o, cleared + 60_000).reason, petMood(s, o, cleared + 5 * 60_000 - 1).reason, petMood(s, o, cleared + 5 * 60_000).reason];
  });
  expect(out).toEqual(['free', 'free', 'sleep']);
});

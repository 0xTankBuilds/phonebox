// The Pet widget's mood: which face the slime pulls, from the touch and from what the computer is doing.
// Pure functions with no DOM and no panel state, so the rules can be tested on their own (pet-mood.spec.js).

export const MOODS = ['idle', 'happy', 'surprised', 'sad', 'angry', 'love', 'sleepy', 'focused', 'hot', 'headphones'];

export const TOUCH_MS = 1500;  // how long a tap's reaction wins over everything else
export const CHEER_MS = 8000;  // how long a finished AI turn or a passing CI keeps it happy
export const GPU_HOT_C = 80;
export const RAM_HIGH = 90;
export const QUOTA_HIGH = 90;
// With sounds on, it babbles when one of these starts (not while an AI session works or something plays: those last
// long and come and go), at most once in BABBLE_GAP_MS, and a tap bloops.
export const BABBLE_REASONS = ['ai-waiting', 'ci-failed', 'pc-hot', 'quota-high', 'ai-done', 'ci-passed'];
export const BABBLE_GAP_MS = 20_000;

const BUSY = new Set(['busy', 'shell']);
const CI_RANK = { FAILURE: 3, ERROR: 3, PENDING: 2, EXPECTED: 2, SUCCESS: 1 };

/** The widget's options with their defaults and ranges. */
export function petOptions(o = {}) {
  const num = (v, d, lo, hi) => { const n = Number(v); return Number.isFinite(n) ? Math.min(hi, Math.max(lo, n)) : d; };
  return {
    reactAi: o.reactAi !== false,
    reactPc: o.reactPc !== false,
    reactCi: o.reactCi !== false,
    reactMusic: o.reactMusic !== false,
    reactQuota: o.reactQuota !== false,
    cpuHigh: num(o.cpuHigh, 85, 50, 100),
    sleepAfterMs: num(o.sleepAfter, 5, 1, 120) * 60_000,
    sound: o.sound === true,
    soundVolume: num(o.soundVolume, 50, 10, 100),
  };
}

/**
 * Whether a change of reason (prev to reason) makes it babble: sounds on, a reason in BABBLE_REASONS that just started,
 * and the last babble at least BABBLE_GAP_MS ago.
 */
export function babbles(prev, reason, opts, lastAt, now = Date.now()) {
  return !!opts.sound && reason !== prev && BABBLE_REASONS.includes(reason) && now - (lastAt || 0) >= BABBLE_GAP_MS;
}

/** The worst CI state of one's own pull requests: FAILURE (also ERROR), PENDING, SUCCESS, or null without any. */
export function worstCi(prs) {
  let worst = null, rank = 0;
  for (const p of Array.isArray(prs) ? prs : []) {
    const ci = typeof p?.ci === 'string' ? p.ci.toUpperCase() : '';
    const r = CI_RANK[ci] || 0;
    if (r > rank) { rank = r; worst = r === 3 ? 'FAILURE' : r === 2 ? 'PENDING' : 'SUCCESS'; }
  }
  return worst;
}

/**
 * Turns what the panel knows into signals, and remembers what it needs to notice changes (a turn that ended, a CI
 * that turned green). [raw]: { sessions, approvalPending, cpu, ram, gpuTemp, prs, musicPlaying, quotaMax };
 * any of them may be missing. Returns { signals, memory }; pass memory back in on the next call.
 */
export function readSignals(raw = {}, memory = null, now = Date.now()) {
  const mem = memory || { sessions: null, ci: undefined, aiDoneAt: 0, ciPassedAt: 0 };
  const list = Array.isArray(raw.sessions) ? raw.sessions : null;
  let aiDoneAt = mem.aiDoneAt;
  const sessions = list ? {} : mem.sessions;
  if (list) {
    for (const s of list) {
      if (!s || s.id == null) continue;
      const before = mem.sessions?.[s.id];
      // the first reading only learns the states: a turn that ended before the widget was there is not news
      if (before && BUSY.has(before) && s.status === 'idle') aiDoneAt = now;
      sessions[s.id] = s.status;
    }
  }
  const ci = raw.prs === undefined ? mem.ci : worstCi(raw.prs);
  let ciPassedAt = mem.ciPassedAt;
  if (mem.ci !== undefined && mem.ci !== null && mem.ci !== 'SUCCESS' && ci === 'SUCCESS') ciPassedAt = now;
  const num = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : null);
  return {
    signals: {
      aiWaiting: raw.approvalPending === true || (list || []).some((s) => s?.status === 'waiting'),
      aiBusy: (list || []).some((s) => BUSY.has(s?.status)),
      aiDoneAt,
      ciFailed: ci === 'FAILURE',
      ciPassedAt,
      cpu: num(raw.cpu),
      ram: num(raw.ram),
      gpuTemp: num(raw.gpuTemp),
      quotaMax: num(raw.quotaMax),
      musicPlaying: raw.musicPlaying === true,
    },
    memory: { sessions, ci, aiDoneAt, ciPassedAt },
  };
}

/**
 * The face to pull now, from the highest rule that applies (the order is the design's priority list).
 * [s]: readSignals().signals plus { touchAt, touchMood, activeAt, freeMood }: the last tap and the face it chose, the
 * last time a signal set the face (or the widget appeared), and the face the widget picked for idle moments.
 * Returns { mood, reason }.
 */
export function petMood(s = {}, opts = petOptions(), now = Date.now()) {
  if (s.touchAt && now - s.touchAt < TOUCH_MS) return { mood: MOODS.includes(s.touchMood) ? s.touchMood : 'happy', reason: 'touch' };
  if (opts.reactAi && s.aiWaiting) return { mood: 'surprised', reason: 'ai-waiting' };
  if (opts.reactCi && s.ciFailed) return { mood: 'sad', reason: 'ci-failed' };
  if (opts.reactPc && ((s.gpuTemp ?? 0) >= GPU_HOT_C || (s.cpu ?? 0) >= opts.cpuHigh || (s.ram ?? 0) >= RAM_HIGH)) return { mood: 'hot', reason: 'pc-hot' };
  if (opts.reactAi && s.aiBusy) return { mood: 'focused', reason: 'ai-busy' };
  if (opts.reactQuota && (s.quotaMax ?? 0) >= QUOTA_HIGH) return { mood: 'sad', reason: 'quota-high' };
  // headphones, not dancing: what plays may be a podcast or a video as well as music
  if (opts.reactMusic && s.musicPlaying) return { mood: 'headphones', reason: 'music' };
  if (opts.reactAi && s.aiDoneAt && now - s.aiDoneAt < CHEER_MS) return { mood: 'happy', reason: 'ai-done' };
  if (opts.reactCi && s.ciPassedAt && now - s.ciPassedAt < CHEER_MS) return { mood: 'happy', reason: 'ci-passed' };
  const since = Math.max(s.touchAt || 0, s.activeAt || 0);
  if (since && now - since >= opts.sleepAfterMs) return { mood: 'sleepy', reason: 'sleep' };
  return { mood: MOODS.includes(s.freeMood) ? s.freeMood : 'idle', reason: 'free' };
}

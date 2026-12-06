// The Pet widget's voice (the "sound" option): no words, a short babble of "bloops" whose pitch and pace follow its
// mood, and a bloop when it is touched. Made with Web Audio, so there are no sound files. babblePlan() and touchPlan()
// are pure: they turn a mood into notes, so the tests can check them without listening; playPlan() schedules the
// notes on an AudioContext.

/**
 * How each mood sounds. base is the middle note in Hz, spread how far the syllables wander (semitones), step the time
 * from one syllable to the next (s), len how long each rings (s), count how many syllables a babble has, bend where a
 * syllable starts against where it lands (above 1 it drops into place like a drip, below 1 it rises), wave the
 * oscillator, and tune(p, i) the melody: the semitones added at position p (0–1) of the phrase for syllable i.
 */
const VOICES = Object.freeze({
  idle: { base: 420, spread: 5, step: 0.09, len: 0.08, count: 4, bend: 1.2, wave: 'triangle', tune: (p) => 2 * Math.sin(p * Math.PI) },
  happy: { base: 500, spread: 7, step: 0.08, len: 0.07, count: 6, bend: 1.3, wave: 'triangle', tune: (p) => 3 * Math.sin(p * Math.PI) + 2 * p },
  love: { base: 430, spread: 4, step: 0.12, len: 0.11, count: 4, bend: 1.12, wave: 'sine', tune: (p) => 2 * Math.sin(p * Math.PI) - p },
  // a question: it rises, as a waiting session asks for an answer
  surprised: { base: 540, spread: 6, step: 0.075, len: 0.065, count: 5, bend: 0.8, wave: 'triangle', tune: (p) => 7 * p * p },
  sad: { base: 240, spread: 3, step: 0.15, len: 0.14, count: 4, bend: 1.15, wave: 'sine', tune: (p) => -5 * p },
  angry: { base: 260, spread: 2, step: 0.07, len: 0.06, count: 5, bend: 1.05, wave: 'triangle', tune: (p, i) => (i % 2 ? -1 : 1) },
  hot: { base: 300, spread: 3, step: 0.11, len: 0.1, count: 4, bend: 1.1, wave: 'triangle', tune: (p) => -2 * p },
  focused: { base: 380, spread: 3, step: 0.08, len: 0.07, count: 3, bend: 1.15, wave: 'triangle', tune: () => 0 },
  headphones: { base: 400, spread: 4, step: 0.12, len: 0.1, count: 4, bend: 1.15, wave: 'sine', tune: (p, i) => (i % 2 ? 2 : -1) },
  sleepy: { base: 220, spread: 2, step: 0.17, len: 0.16, count: 3, bend: 1.1, wave: 'sine', tune: (p) => -3 * p },
});
export const VOICE_MOODS = Object.freeze(Object.keys(VOICES));
const semi = (n) => Math.pow(2, n / 12);

/** A small seeded generator, so the same seed always babbles the same way (and the tests can pin it). */
function rng(seed) {
  let x = (Math.abs(Math.floor(seed)) % 2147483646) + 1;
  return () => { x = (x * 16807) % 2147483647; return (x - 1) / 2147483646; };
}

/** The notes of a babble in a mood. Each note is { at, from, to, len, wave }, with times in seconds from the start. */
export function babblePlan(mood, seed = 1) {
  const v = VOICES[mood] || VOICES.idle;
  const r = rng(seed);
  const notes = [];
  let at = 0;
  for (let i = 0; i < v.count; i++) {
    const p = v.count > 1 ? i / (v.count - 1) : 0;
    const to = v.base * semi((r() - 0.5) * v.spread + v.tune(p, i));
    notes.push({ at: +at.toFixed(4), from: to * v.bend, to, len: v.len, wave: v.wave });
    // now and then a syllable lingers, so it sounds like a phrase rather than a metronome
    at += v.step * (r() < 0.2 ? 1.8 : 1);
  }
  return notes;
}

/** The sound of a tap, by the face it pulls. */
export function touchPlan(mood) {
  const n = (at, from, to, len, wave = 'sine') => ({ at, from, to, len, wave });
  switch (mood) {
    case 'love': return [n(0, 560, 470, 0.22)];
    case 'surprised': return [n(0, 420, 820, 0.12, 'triangle')];
    default: return [n(0, 520, 440, 0.08, 'triangle'), n(0.1, 640, 600, 0.09, 'triangle')];
  }
}

/** How long a plan lasts, in seconds. */
export const planLength = (plan) => plan.reduce((end, x) => Math.max(end, x.at + x.len), 0);

/**
 * Schedules a plan on an AudioContext at a volume percentage (10–100), starting lead seconds after the context's
 * clock, and returns how long it lasts. A soft low-pass keeps it round instead of buzzy, and each note fades in and
 * out so nothing clicks.
 */
export function playPlan(ctx, plan, volume, lead = 0.02) {
  const peak = 0.3 * Math.min(100, Math.max(10, +volume || 50)) / 100;
  const t0 = ctx.currentTime + lead;
  const filter = ctx.createBiquadFilter();
  filter.type = 'lowpass';
  filter.frequency.value = 2400;
  filter.connect(ctx.destination);
  for (const x of plan) {
    const at = t0 + x.at, osc = ctx.createOscillator(), gain = ctx.createGain();
    osc.type = x.wave;
    osc.frequency.setValueAtTime(x.from, at);
    osc.frequency.exponentialRampToValueAtTime(x.to, at + x.len * 0.6);
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.linearRampToValueAtTime(peak, at + 0.008);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + x.len);
    osc.connect(gain);
    gain.connect(filter);
    osc.start(at);
    osc.stop(at + x.len + 0.02);
  }
  return planLength(plan) + 0.05;
}

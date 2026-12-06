// The tones the panel can play (#1210), shared by the panel and the settings page, which plays one before saving.
// Made with Web Audio, so the app needs no sound file. Each sound keeps the tone it had before there was a choice.
(() => {
  'use strict';
  // notes in Hz; step is the time from one note to the next and len how long a note rings, both in seconds
  const tones = Object.freeze({
    beeps: { notes: [880, 880], step: 0.25, len: 0.24 },
    rising: { notes: [660, 880, 1100], step: 0.25, len: 0.24 },
    falling: { notes: [1100, 880, 660], step: 0.25, len: 0.24 },
    dingdong: { notes: [988, 784], step: 0.4, len: 0.5 },
    bell: { notes: [1047], step: 0.9, len: 0.9 },
  });
  const names = Object.freeze(Object.keys(tones));
  const defaults = Object.freeze({ finish: 'rising', approval: 'beeps', notify: 'beeps' });
  const known = (name) => typeof name === 'string' && Object.prototype.hasOwnProperty.call(tones, name);
  /** The tone a sound plays: the chosen one, or what that sound has always played when the choice is missing or unknown. */
  const pick = (name, sound) => (known(name) ? name : defaults[sound] || 'beeps');
  /**
   * Plays a tone on an AudioContext at a volume percentage (10–100) and returns how long it lasts, in seconds.
   * lead is how far ahead of the context's clock the first note starts (0.02 s unless the caller needs more).
   */
  function play(ctx, name, volume, lead = 0.02) {
    const tone = tones[known(name) ? name : 'beeps'];
    const peak = 0.4 * Math.min(100, Math.max(10, +volume || 60)) / 100; // below 1, so two notes never clip
    const t0 = ctx.currentTime + lead;
    tone.notes.forEach((freq, i) => {
      const at = t0 + i * tone.step, osc = ctx.createOscillator(), gain = ctx.createGain();
      osc.type = 'sine';
      osc.frequency.setValueAtTime(freq, at);
      gain.gain.setValueAtTime(0.0001, at);
      gain.gain.linearRampToValueAtTime(peak, at + 0.01);
      gain.gain.exponentialRampToValueAtTime(0.0001, at + tone.len - 0.02); // a quick fade-out, no click at the end
      osc.connect(gain);
      gain.connect(ctx.destination);
      osc.start(at);
      osc.stop(at + tone.len);
    });
    return (tone.notes.length - 1) * tone.step + tone.len;
  }
  globalThis.PhoneBoxTones = Object.freeze({ names, defaults, pick, play });
})();

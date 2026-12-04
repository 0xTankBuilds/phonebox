import { $, I18n, LOCALE, PREVIEW, alarmWake, api, bridge, buildLayout, buzz, cfg, cfgVersion, chime, clockPeriod, configMark, configReadSince, eInk, fmtClock, fmtDur, fmtTime, h, en, haptic, icon, idle, labelled, loadConfig, localWriteStored, pad, r1, rich, store, t, tick, toast, tp } from '../main.js';
import { W } from '../registry.js';
import { dialEl, lines } from './helpers.js';
const tr = (...args) => t(...args); // some widgets below name a local `t` (a timer element), which hides the translator

// ---------------------------------------------------------------- clocks & time
W.analog = {
  bare: true, needs: ['tick'],
  create(box, { o }) {
    const showSec = o.seconds !== false;
    let fmt = null;
    if (o.zone) { try { fmt = new Intl.DateTimeFormat('en-GB', { timeZone: o.zone, hour: 'numeric', minute: 'numeric', second: 'numeric', hourCycle: 'h23' }); } catch (_) {} }
    const ticks = Array.from({ length: 60 }, (_, i) => {
      const big = i % 5 === 0, a = (i * Math.PI) / 30, r1 = big ? 40 : 43.5;
      return `<line class="tk${big ? ' b' : ''}" x1="${(50 + r1 * Math.sin(a)).toFixed(2)}" y1="${(50 - r1 * Math.cos(a)).toFixed(2)}" x2="${(50 + 46.5 * Math.sin(a)).toFixed(2)}" y2="${(50 - 46.5 * Math.cos(a)).toFixed(2)}"/>`;
    }).join('');
    const nums = o.numbers ? [12, 3, 6, 9].map((n, i) => `<text x="${50 + 33 * Math.sin((i * Math.PI) / 2)}" y="${50 - 33 * Math.cos((i * Math.PI) / 2) + 3.6}">${n}</text>`).join('') : '';
    box.innerHTML = `<svg viewBox="0 0 100 100" class="analog"><circle class="face" cx="50" cy="50" r="48.5"/>${ticks}${nums}` +
      '<line class="hh" x1="50" y1="53" x2="50" y2="27"/><line class="mh" x1="50" y1="55" x2="50" y2="12"/>' +
      (showSec ? '<line class="sh" x1="50" y1="60" x2="50" y2="8"/>' : '') + '<circle class="hub" cx="50" cy="50" r="2.4"/></svg>';
    if (o.label) box.append(h('div', 'an-l', o.label));
    const [hh, mh, sh] = ['.hh', '.mh', '.sh'].map((s) => box.querySelector(s));
    return {
      update() {
        let H, M, S;
        if (fmt) { const p = Object.fromEntries(fmt.formatToParts(new Date()).map((x) => [x.type, +x.value])); [H, M, S] = [p.hour, p.minute, p.second]; }
        else { const d = new Date(); [H, M, S] = [d.getHours(), d.getMinutes(), d.getSeconds()]; }
        hh.setAttribute('transform', `rotate(${(H % 12) * 30 + M * 0.5} 50 50)`);
        mh.setAttribute('transform', `rotate(${M * 6 + S * 0.1} 50 50)`);
        sh?.setAttribute('transform', `rotate(${S * 6} 50 50)`);
      },
    };
  },
};

// The locale API uses 1–7, the Date API uses 0–6.
export function weekStartDay() {
  const setting = cfg.display?.weekStart;
  if (setting === 'sunday') return 0;
  if (setting === 'auto') {
    try {
      const locale = new Intl.Locale(LOCALE);
      const info = locale.getWeekInfo?.() ?? locale.weekInfo;
      if (info) return info.firstDay % 7;
    } catch (_) {}
  }
  return 1;
}

W.progress = {
  needs: ['tick'],
  create(box) {
    const rows = ['Day', 'Week', 'Month', 'Year'].map((n) => {
      const pct = h('span'), bar = h('i');
      const row = h('div', 'pr-row', h('div', 'm-row', h('span', null, tp(n)), pct), h('div', 'track', bar));
      return { pct, bar, row };
    });
    box.append(h('div', 'w-title', en('Time')), h('div', 'pr-list', rows.map((r) => r.row)));
    let shown;
    return {
      update() {
        const now = new Date();
        const firstDay = weekStartDay();
        const key = Math.floor(now.getTime() / 60_000) + '/' + firstDay;
        if (key === shown) return;
        shown = key;
        const day0 = new Date(now.getFullYear(), now.getMonth(), now.getDate());
        const day1 = new Date(now.getFullYear(), now.getMonth(), now.getDate() + 1);
        const wk0 = new Date(day0); wk0.setDate(day0.getDate() - ((day0.getDay() - firstDay + 7) % 7));
        const wk1 = new Date(wk0); wk1.setDate(wk0.getDate() + 7);
        const m0 = new Date(now.getFullYear(), now.getMonth(), 1), m1 = new Date(now.getFullYear(), now.getMonth() + 1, 1);
        const y0 = new Date(now.getFullYear(), 0, 1), y1 = new Date(now.getFullYear() + 1, 0, 1);
        const vals = [(now - day0) / (day1 - day0), (now - wk0) / (wk1 - wk0), (now - m0) / (m1 - m0), (now - y0) / (y1 - y0)];
        vals.forEach((v, i) => { rows[i].pct.textContent = (v * 100).toFixed(i === 3 ? 1 : 0) + '%'; rows[i].bar.style.width = v * 100 + '%'; });
      },
    };
  },
};

W.stopwatch = {
  needs: ['fast'],
  create(box, { page, w }) {
    const key = `sw:${page.id}/${w.id}`;
    let st = store.get(key, null) || { start: null, acc: 0, laps: [] };
    const save = () => store.set(key, st);
    const t = h('div', 'sw-t'), laps = h('div', 'sw-laps');
    const a = labelled(h('button', 'pb main', icon('play')), tr('w.a.start')), b = labelled(h('button', 'pb', icon('rotate-ccw')), tr('w.a.restart'));
    box.append(h('div', 'timer-layout', h('div', 'w-title', en('Stopwatch')), t, h('div', 'pomo-btns', b, a), laps));
    const elapsed = () => st.acc + (st.start ? Date.now() - st.start : 0);
    const fmtSw = (ms) => { const s = Math.floor(ms / 1000); const hh = Math.floor(s / 3600); return (hh ? hh + ':' + pad(Math.floor((s % 3600) / 60)) : Math.floor(s / 60)) + ':' + pad(s % 60) + '.' + (eInk ? Math.floor((ms % 1000) / 100) : pad(Math.floor((ms % 1000) / 10))); }; // e-ink redraws every few seconds: tenths there
    const renderLaps = () => laps.replaceChildren(...st.laps.slice(-6).reverse().map((l, i, arr) => h('div', 'sw-lap', h('span', null, '#' + (st.laps.length - i)), h('span', null, fmtSw(l)))));
    const paint = () => { a.replaceChildren(icon(st.start ? 'pause' : 'play')); b.replaceChildren(icon(st.start ? 'flag' : 'rotate-ccw')); labelled(a, tr(st.start ? 'w.a.pause' : 'w.a.start')); labelled(b, tr(st.start ? 'w.a.lap' : 'w.a.restart')); box.classList.toggle('run', !!st.start); };
    const draw = () => { t.textContent = fmtSw(elapsed()); };
    a.addEventListener('click', () => { haptic(); if (st.start) { st.acc = elapsed(); st.start = null; } else st.start = Date.now(); save(); paint(); draw(); });
    b.addEventListener('click', () => { haptic(); if (st.start) st.laps.push(elapsed()); else st = { start: null, acc: 0, laps: [] }; save(); paint(); renderLaps(); draw(); });
    paint(); renderLaps();
    // the panel's fast tick comes every 250 ms, which shows the hundredths jumping; while running, each animation frame
    // redraws them too. The frames stop shortly after the ticks do (night screen, idle panel, another page shown) and
    // never run on e-ink, which redraws every few seconds on purpose.
    let until = 0, frame = 0;
    const run = () => {
      frame = 0;
      if (!st.start || eInk || !box.isConnected || performance.now() > until) return;
      draw();
      frame = requestAnimationFrame(run);
    };
    return {
      update() {
        draw();
        until = performance.now() + 400;
        if (st.start && !eInk && !frame) frame = requestAnimationFrame(run);
      },
    };
  },
};

W.timer = {
  needs: ['tick'],
  always: true, // the alarm goes off on whatever page is showing
  create(box, { o, page, w }) {
    const key = `tm:${page.id}/${w.id}`;
    const presets = lines(o.presets, ['1', '3', '5', '10', '15', '25']).map(Number)
      .filter((n) => n > 0 && Number.isFinite(n * 60_000)).slice(0, 8);
    let st = store.get(key, null) || { endsAt: null, left: 0, total: 0 };
    const save = () => store.set(key, st);
    const dial = dialEl(), btns = h('div', 'tm-btns');
    box.append(h('div', 'timer-layout', h('div', 'w-title', o.label || en('Timer')), dial, btns));
    box.style.setProperty('--q', o.color || 'var(--ping)');
    const remaining = () => (st.endsAt ? Math.max(0, st.endsAt - Date.now()) : st.left);
    const renderBtns = () => {
      btns.classList.toggle('presets', !st.total);
      if (!st.total) {
        btns.replaceChildren(...presets.map((m) => { const b = h('button', 'chip-btn', m + 'm'); b.addEventListener('click', () => { haptic(); st = { endsAt: Date.now() + m * 60000, left: m * 60000, total: m * 60000 }; save(); renderBtns(); render(); }); return b; }));
      } else {
        const p = labelled(h('button', 'pb main', icon(st.endsAt ? 'pause' : 'play')), tr(st.endsAt ? 'w.a.pause' : 'w.a.start')), x = labelled(h('button', 'pb', icon('x')), tr('w.a.clear'));
        p.addEventListener('click', () => {
          haptic();
          if (st.endsAt) {
            const left = remaining();
            if (left <= 0) { render(); return; }
            st.left = left;
            st.endsAt = null;
          } else st.endsAt = Date.now() + st.left;
          save();
          renderBtns();
        });
        x.addEventListener('click', () => { haptic(); st = { endsAt: null, left: 0, total: 0 }; save(); renderBtns(); render(); });
        btns.replaceChildren(x, p);
      }
    };
    const render = () => {
      if (st.endsAt && remaining() <= 0) {
        st = { endsAt: null, left: 0, total: 0 }; save(); renderBtns();
        alarmWake();
        buzz('0,300,150,300,150,600');
        if (o.sound === true) chime(o.soundVolume, true);
        toast(tp('Time is up'), 'ok', '⏳ ' + (o.label || tp('Timer')), 6);
      }
      const left = remaining();
      dial.set(st.total ? 100 * (left / st.total) : 0, st.total ? fmtTime(left + 999) : '—');
      box.classList.toggle('run', !!st.endsAt);
    };
    renderBtns();
    return { update: render };
  },
};

// The phone's next alarm clock, read from Android (Bridge.nextAlarm). The alarm stays the Clock app's own, so it
// rings even when the panel is closed or the computer is off; this widget only shows it and opens the Clock app.
W.alarm = {
  needs: ['tick'],
  create(box, { o }) {
    const native = !!(bridge && bridge.nextAlarm && bridge.openAlarms);
    const time = h('div', 'al-time'), day = h('div', 'al-day'), left = h('div', 'al-left');
    const add = labelled(h('button', 'pb al-add', icon('plus')), tp('New alarm'));
    add.hidden = !native;
    // a native button (named by the alarm it shows) so the alarm list opens from the keyboard too; its click reaches
    // the box, where a tap anywhere on the widget opens the list
    const show = h('button', 'al-show', time, day, left);
    show.type = 'button';
    show.disabled = !native;
    box.append(h('div', 'al-head', h('div', 'w-title', o.title || en('Next alarm')), add), show);
    const open = (create) => { if (!native) return; haptic(); try { bridge.openAlarms(create); } catch (_) {} };
    box.addEventListener('click', () => open(false));
    add.addEventListener('click', (e) => { e.stopPropagation(); open(true); });
    let at = null, readAt = 0, shown = '';
    // Android has no change callback the panel can hear, so it is read again every 15 s and whenever the panel comes
    // back (after an alarm was changed in the Clock app)
    const read = () => {
      readAt = Date.now();
      try { const v = JSON.parse(bridge.nextAlarm() || 'null'); at = v && Number.isFinite(v.at) ? v.at : null; } catch (_) { at = null; }
    };
    const onVisible = () => { if (!document.hidden) readAt = 0; };
    document.addEventListener('visibilitychange', onVisible);
    // AM/PM in the panel's language (like the Clock widget), not always the English one
    const fmtAt = (d) => fmtClock(d.getHours(), d.getMinutes(), clockPeriod(d));
    return {
      update() {
        const now = Date.now();
        // nobody sees a paused panel: no reads then, and the first tick back reads at once
        if (native && idle()) readAt = 0;
        // now < readAt: the phone's clock was set back, which must not hold the next read off for that long
        else if (native && (now - readAt > 15000 || now < readAt)) read();
        const k = JSON.stringify([native, at, Math.floor(now / 30000), fmtAt(new Date(0)), LOCALE]);
        if (k === shown) return;
        shown = k;
        box.classList.toggle('none', !native || !at);
        if (!native) { time.textContent = '—'; day.textContent = tp('Only in the phone app'); left.textContent = ''; return; }
        if (!at) { time.textContent = '—'; day.textContent = tp('No alarm set'); left.textContent = tp('Tap to open the Clock app'); return; }
        const d = new Date(at), today = new Date();
        const tomorrow = new Date(today.getFullYear(), today.getMonth(), today.getDate() + 1);
        time.textContent = fmtAt(d);
        day.textContent = d.toDateString() === today.toDateString() ? t('time.today')
          : d.toDateString() === tomorrow.toDateString() ? t('time.tomorrow')
            : d.toLocaleDateString(LOCALE, { weekday: 'long', day: 'numeric', month: 'short' });
        left.textContent = o.countdown === false ? '' : t('time.inDur', { dur: fmtDur(at - now) });
      },
      destroy() { document.removeEventListener('visibilitychange', onVisible); },
    };
  },
};

W.counter = {
  needs: ['tick'],
  create(box, { o, page, w }) {
    const key = `ct:${page.id}/${w.id}`;
    let st = store.get(key, null) || { n: 0, day: new Date().toDateString() };
    const step = Number(o.step) || 1;
    const num = h('div', 'ct-n'), minus = h('button', 'pb', '−'), plus = h('button', 'pb main', '+'), reset = h('button', 'mini-btn', tp('Reset'));
    box.style.setProperty('--q', o.color || 'var(--gpuclock)');
    box.append(h('div', 'timer-layout', h('div', 'w-title', o.label || en('Counter'), reset), num, h('div', 'pomo-btns', minus, plus)));
    // "Start from zero every day" also when the panel stays open over midnight (it is never rebuilt then)
    const fresh = () => { const today = new Date().toDateString(); if (o.daily !== false && st.day !== today) { st = { n: 0, day: today }; num.textContent = st.n; } };
    const set = (n) => { st.n = n; st.day = new Date().toDateString(); store.set(key, st); num.textContent = st.n; };
    plus.addEventListener('click', () => { haptic(); fresh(); set(st.n + step); });
    minus.addEventListener('click', () => { haptic(); fresh(); set(st.n - step); });
    reset.addEventListener('click', () => { haptic(); set(0); });
    fresh();
    num.textContent = st.n;
    return { update: fresh };
  },
};

W['water-intake'] = {
  needs: ['tick'],
  always: true,
  create(box, { o, page, w }) {
    const goal = Math.min(20_000, Math.max(1, Number.parseInt(o.goalMl, 10) || 2000));
    const interval = Math.min(720, Math.max(0, Number.parseInt(o.reminderMinutes, 10) || 0)) * 60_000;
    const key = 'water:' + page.id + '/' + w.id;
    const text = source => I18n?.tc(source) ?? source;
    const number = new Intl.NumberFormat(LOCALE);
    const ml = n => number.format(n) + ' ml';
    let state = PREVIEW ? null : store.get(key, null);
    const save = () => { if (!PREVIEW) store.set(key, state); };
    const total = h('strong', 'water-total');
    const remaining = h('span', 'water-remaining');
    const progress = h('progress', 'water-progress');
    progress.max = goal;
    progress.setAttribute('aria-label', text('Water intake'));
    const render = () => {
      total.textContent = ml(state.total) + ' / ' + ml(goal);
      progress.value = Math.min(goal, state.total);
      remaining.textContent = text('{amount} remaining').replace('{amount}', () => ml(Math.max(0, goal - state.total)));
    };
    const fresh = now => {
      const day = now.toDateString();
      if (state?.day === day && state.interval === interval) return;
      state = { day, total: state?.day === day ? state.total : 0, interval, due: interval ? +now + interval : null };
      save();
      render();
    };
    const add = amount => {
      const now = new Date();
      fresh(now);
      state.total += amount;
      state.due = interval ? +now + interval : null;
      save();
      render();
      if (!PREVIEW) haptic();
    };
    const quick = [250, 500].map(amount => {
      const button = h('button', 'chip-btn', '+' + ml(amount));
      button.type = 'button';
      button.onclick = () => add(amount);
      return button;
    });
    const custom = h('input', 'water-custom');
    custom.type = 'number';
    custom.inputMode = 'numeric';
    custom.min = '1';
    custom.max = '20000';
    custom.step = '1';
    custom.required = true;
    custom.placeholder = 'ml';
    custom.setAttribute('aria-label', text('Custom amount (ml)'));
    const submit = h('button', 'chip-btn', text('Log water'));
    submit.type = 'submit';
    const form = h('form', 'water-form', custom, submit);
    form.onsubmit = event => {
      event.preventDefault();
      if (custom.reportValidity()) {
        add(custom.valueAsNumber);
        custom.value = '';
      }
    };
    box.append(h('div', 'w-title', text('Water intake')), total, progress, remaining,
      h('div', 'water-quick', ...quick), form);
    fresh(new Date());
    render();
    return {
      update() {
        const now = new Date();
        fresh(now);
        if (PREVIEW || !interval || state.total >= goal || +now < state.due) return;
        state.due = +now + interval;
        save();
        buzz('0,180,110,180');
        if (o.sound === true) chime(60);
        toast(text('Time to drink water'), 'ok', '💧 ' + text('Water intake'), 6);
      },
    };
  },
};

W.breathe = {
  needs: ['tick'],
  create(box, { o }) {
    const PATTERNS = { box: [['Inhale', 4], ['Hold', 4], ['Exhale', 4], ['Hold', 4]], relax: [['Inhale', 4], ['Hold', 7], ['Exhale', 8]], calm: [['Inhale', 5], ['Exhale', 5]] };
    const phases = PATTERNS[o.pattern] || PATTERNS.box;
    const cycle = phases.reduce((a, p) => a + p[1], 0);
    const ball = h('div', 'br-ball'), word = h('div', 'br-w', t('w.tapToStart')), count = h('div', 'br-c');
    box.append(h('div', 'br-stage', ball, h('div', 'br-txt', word, count)));
    let start = null, lastPhase = -1;
    box.addEventListener('click', () => { haptic(); start = start ? null : Date.now(); lastPhase = -1; if (!start) { ball.style.transition = 'transform 1s ease'; ball.style.transform = 'scale(.45)'; word.textContent = t('w.tapToStart'); count.textContent = ''; } });
    ball.style.transform = 'scale(.45)';
    return {
      update() {
        if (!start) return;
        let t = ((Date.now() - start) / 1000) % cycle, i = 0;
        while (t >= phases[i][1]) { t -= phases[i][1]; i++; }
        const [name, secs] = phases[i];
        if (i !== lastPhase) {
          lastPhase = i;
          ball.style.transition = `transform ${secs}s ease-in-out`;
          if (name === 'Inhale') ball.style.transform = 'scale(1)';
          if (name === 'Exhale') ball.style.transform = 'scale(.45)';
          word.textContent = tp(name);
        }
        count.textContent = Math.ceil(secs - t);
      },
    };
  },
};

export const QUOTES = [
  ['The best way out is always through.', 'Robert Frost'],
  ['Simplicity is the ultimate sophistication.', 'Leonardo da Vinci'],
  ['Well begun is half done.', 'Aristotle'],
  ['Premature optimization is the root of all evil.', 'Donald Knuth'],
  ['Talk is cheap. Show me the code.', 'Linus Torvalds'],
  ['First, solve the problem. Then, write the code.', 'John Johnson'],
  ['Programs must be written for people to read.', 'Harold Abelson'],
  ['Make it work, make it right, make it fast.', 'Kent Beck'],
  ['Deleted code is debugged code.', 'Jeff Sickel'],
  ['Waste no more time arguing what a good man should be. Be one.', 'Marcus Aurelius'],
  ['What stands in the way becomes the way.', 'Marcus Aurelius'],
  ['We suffer more often in imagination than in reality.', 'Seneca'],
  ['Luck is what happens when preparation meets opportunity.', 'Seneca'],
  ['Do what you can, with what you have, where you are.', 'Theodore Roosevelt'],
  ['Nothing in life is to be feared, it is only to be understood.', 'Marie Curie'],
  ['Imagination is more important than knowledge.', 'Albert Einstein'],
  ['Knowledge is power.', 'Francis Bacon'],
  ['Measure twice, cut once.', 'Proverb'],
  ['Rome wasn’t built in a day.', 'Proverb'],
  ['Drop by drop, a lake is formed.', 'Turkish proverb'],
  ['Patience is bitter, but its fruit is sweet.', 'Proverb'],
  ['A journey of a thousand miles begins with a single step.', 'Laozi'],
];

W.quote = {
  needs: ['tick'],
  create(box, { o }) {
    const custom = lines(o.quotes, []).map((l) => { const i = l.lastIndexOf(' — '); return i > 0 ? [l.slice(0, i), l.slice(i + 3)] : [l, '']; });
    const list = custom.length ? custom : QUOTES;
    const mins = Math.max(1, Number(o.minutes) || 30);
    const q = h('div', 'qt-q'), a = h('div', 'qt-a');
    const mark = h('div', 'qt-mark', '“');
    mark.setAttribute('aria-hidden', 'true');
    box.append(mark, q, a);
    let offset = 0, shown = -1;
    const pick = () => {
      const idx = (Math.floor(Date.now() / (mins * 60000)) + offset) % list.length;
      if (idx === shown) return;
      shown = idx;
      q.textContent = list[idx][0];
      a.textContent = list[idx][1] ? '— ' + list[idx][1] : '';
      box.style.setProperty('--qf', list[idx][0].length < 40 ? 1.25 : list[idx][0].length < 80 ? 1 : 0.8);
    };
    box.addEventListener('click', () => { haptic(); offset++; pick(); });
    return { update: pick };
  },
};

// The list of a Checklist without an items option (widgets.json and the agent's ChecklistEdit use the same one).
const CL_DEFAULT = ['Water the plants', 'Stretch', 'Inbox zero'];
// The items as the agent reads them (ChecklistEdit.Read): a text, a number or true/false counts, any other entry (null,
// a list, an object) is left out, so a row's index is the same on both sides and a rename or remove finds its item.
const clItems = (v) => lines(Array.isArray(v) ? v.filter((x) => ['string', 'number', 'boolean'].includes(typeof x)) : v, CL_DEFAULT);
const CL_MAX_LENGTH = 120, CL_MAX_ITEMS = 50; // as the agent checks them (ChecklistEdit)
const sameList = (a, b) => Array.isArray(a) && Array.isArray(b) && a.length === b.length && a.every((x, i) => x === b[i]);
// a line break or other control character, which the agent refuses in an item
const clBadText = (s) => [...s].some((c) => { const n = c.charCodeAt(0); return n < 32 || (n >= 127 && n < 160) || n === 0x2028 || n === 0x2029; });

/**
 * The ticked rows once the list changed from `before` to `after` (on another phone, in Settings, or a reload). A row
 * whose text is the same at the same place keeps its tick; any other ticked text goes to the row with that text at the
 * same rank among its duplicates, else to the first unticked row with that text, so a tick follows its item when a
 * row above it is removed or renamed, and twins keep their count. A text that is gone takes its tick with it.
 */
export function remapTicks(before, done, after) {
  const keep = new Set(), moved = [];
  for (const i of done) {
    if (!Number.isInteger(i) || i < 0 || i >= before.length) continue;
    if (after[i] === before[i]) keep.add(i);
    else moved.push({ text: before[i], rank: before.slice(0, i).filter((x) => x === before[i]).length });
  }
  for (const { text, rank } of moved) {
    const rows = after.map((x, k) => (x === text ? k : -1)).filter((k) => k >= 0);
    const j = rows[rank] != null && !keep.has(rows[rank]) ? rows[rank] : rows.find((k) => !keep.has(k));
    if (j != null) keep.add(j);
  }
  return [...keep].sort((a, b) => a - b);
}

W.checklist = {
  needs: ['tick'],
  create(box, { o, page, w }) {
    let items = clItems(o.items);
    const key = `cl:${page.id}/${w.id}`;
    const day = () => new Date().toDateString();
    const stored = store.get(key, null);
    let st = stored || { day: day(), done: [] };
    let migrated = false;
    // Done used to be the item texts, so two rows with the same text toggled together. It is now the row
    // indexes, so each row is its own task. A stored list of texts keeps showing what it showed before: every
    // row whose text is in it stays ticked (both "Stretch" rows, when "Stretch" was ticked).
    if (st.done.some((x) => typeof x === 'string')) {
      const texts = new Set(st.done.filter((x) => typeof x === 'string'));
      st.done = items.map((it, i) => (texts.has(it) ? i : -1)).filter((i) => i >= 0);
      st.items = [...items];
      migrated = true;
    }
    // The ticks are row indexes, kept with the texts they were ticked against (st.items): when the list changed since
    // (edited on another phone or in Settings), they follow their texts rather than stay on the same rows. A state
    // saved before the texts were kept keeps its indexes.
    const sync = () => {
      if (!Array.isArray(st.items)) st.items = [...items];
      else if (!sameList(st.items, items)) { st.done = remapTicks(st.items, st.done, items); st.items = [...items]; }
      else return false;
      return true;
    };
    if ((sync() || migrated) && stored && !PREVIEW) store.set(key, st);
    const fresh = () => { if (o.daily !== false && st.day !== day()) st = { day: day(), done: [], items: [...items] }; };
    const head = h('span', 'w-sub');
    const list = h('div', 'cl-list');
    const title = h('div', 'w-title', o.title || t('time.today'), head);
    box.append(title, list);
    const render = () => {
      fresh();
      if (sync() && !PREVIEW && store.get(key, null)) store.set(key, st);
      const n = items.filter((_, i) => st.done.includes(i)).length;
      head.textContent = `${n} / ${items.length}`;
      box.classList.toggle('all', n === items.length && n > 0);
      list.replaceChildren(...items.map((it, i) => {
        const done = st.done.includes(i);
        const row = h('button', 'cl-i' + (done ? ' done' : ''), h('span', 'cl-box', done ? icon('check') : ''), h('span', 'cl-t', it));
        row.addEventListener('click', () => {
          haptic();
          fresh();
          st.done = st.done.includes(i) ? st.done.filter((x) => x !== i) : [...st.done, i];
          st.day = day();
          st.items = [...items];
          store.set(key, st);
          render();
        });
        return row;
      }));
    };
    let lastDay = day();
    render();
    // Editing the items from the phone (#1252): each add, rename or remove is one narrow write to the agent, which
    // changes only this widget's items, so every phone shows the same list. Not in the editor preview, and not for a
    // widget inside another one (a Smart Stack's ids hold a ':'), which has no place of its own in the settings.
    if (!PREVIEW && !String(w.id).includes(':')) {
      const edit = h('button', 'cl-edit-b', '✎');
      edit.type = 'button';
      edit.title = t('w.checklist.edit');
      edit.setAttribute('aria-label', t('w.checklist.edit'));
      edit.addEventListener('click', (e) => {
        e.stopPropagation();
        if (!$('overview').hidden) return;
        haptic();
        openEditor();
      });
      title.append(edit);
    }

    // The tick state and the widget after this phone's own change was stored as `after` (version `v`), sent over the
    // settings version `sentWith`.
    const applySaved = (op, index, before, after, mark, v, sentWith) => {
      // read the stored ticks again: the page may have been rebuilt (and ticked) while the editor was open
      const s = store.get(key, null) || st;
      // ticks already kept against the saved list (the page was rebuilt from it while the answer was on its way, and
      // perhaps ticked) stay as they are
      const current = Array.isArray(s.items) && sameList(s.items, after);
      // the list the editor showed may be newer than the ticks (a conflict reloaded it): first move the ticks onto it
      if (!current && Array.isArray(s.done) && Array.isArray(s.items) && !sameList(s.items, before)) {
        s.done = remapTicks(s.items, s.done, before);
        s.items = [...before];
      }
      if (!current && Array.isArray(s.done) && sameList(s.items, before)) {
        // this phone's own change, by its index: a removed row's tick goes, the ticks below it move up, and a renamed
        // row keeps its tick. A snapshot of another list is left to the text remap in sync().
        if (op === 'remove') s.done = s.done.filter((i) => i !== index).map((i) => (i > index ? i - 1 : i));
        s.items = [...after];
      }
      st = s;
      if (store.get(key, null) || st.done.length) store.set(key, st);
      items = after;
      o.items = after;
      // The change went over newer settings than the panel holds (a conflict reloaded the list): read them all, rather
      // than stamp the panel's older ones with this version, which would keep the other changes away
      if (String(sentWith) !== String(cfgVersion)) loadConfig();
      // a config read that started while the save was on its way may or may not hold it: read once more, after it
      else if (configReadSince(mark)) loadConfig();
      // no read since: the panel's config gets the items, then the version, so an older read can't bring the old list back
      else {
        const saved = (cfg.pages || []).find((p) => p.id === page.id)?.widgets?.find((x) => x.id === w.id);
        if (saved) { saved.options = { ...(saved.options || {}), items: after }; store.set('cfg', cfg); }
        localWriteStored(v);
      }
      if (box.isConnected) render();
      else buildLayout(); // a refresh rebuilt the page under the editor: draw the new widget from the updated config
    };

    const openEditor = () => {
      // the editor keeps its own list and version: the one each answer brings, or the agent's after a conflict
      let shown = [...items], version = cfgVersion, busy = false;
      const wrap = h('div', 'note-edit cl-edit'); // .note-edit: Escape and Back close it (main.js)
      const vv = window.visualViewport;
      const fit = () => {
        if (!wrap.isConnected) { vv.removeEventListener('resize', fit); return; }
        wrap.style.top = vv.offsetTop + 'px';
        wrap.style.height = vv.height + 'px';
        wrap.style.bottom = 'auto';
      };
      vv?.addEventListener('resize', fit);
      const close = () => { vv?.removeEventListener('resize', fit); wrap.remove(); };
      wrap.close = close;
      wrap.onclick = (e) => { if (e.target === wrap) close(); };
      const btn = (cls, text) => { const b = h('button', cls, text); b.type = 'button'; return b; };
      const field = (value) => {
        const input = document.createElement('input');
        input.type = 'text';
        input.className = 'cl-ed-in';
        input.maxLength = CL_MAX_LENGTH;
        input.value = value;
        return input;
      };
      const card = h('div', 'cl-card');
      const done = btn('btn primary sm', t('w.checklist.done'));
      done.onclick = close;
      const rows = h('div', 'cl-ed-list');
      const input = field('');
      input.placeholder = t('w.checklist.new');
      input.enterKeyHint = 'enter';
      const add = btn('btn sm', t('w.checklist.add'));
      card.append(h('div', 'cl-ed-head', h('div', 'cl-ed-title', o.title || t('time.today')), done), rows, h('div', 'cl-ed-add', input, add));

      const setBusy = (on) => {
        busy = on;
        // only the buttons: a field that is disabled loses its focus, and the phone's keyboard closes with it
        card.querySelectorAll('button').forEach((c) => { if (c !== done) c.disabled = on; });
        if (!on) add.disabled = shown.length >= CL_MAX_ITEMS;
      };
      const draw = () => {
        rows.replaceChildren(...shown.map((text, i) => {
          const name = btn('cl-ed-t', text);
          name.title = t('w.checklist.rename');
          const remove = btn('cl-ed-x', '✕');
          remove.title = t('w.checklist.remove');
          remove.setAttribute('aria-label', t('w.checklist.remove'));
          remove.onclick = () => send('remove', i, null, text);
          const row = h('div', 'cl-ed-row', name, remove);
          name.onclick = () => rename(row, i, text);
          return row;
        }));
        setBusy(busy);
      };
      // tap an item: it turns into a field with Save and Cancel
      const rename = (row, i, text) => {
        if (busy) return;
        const entry = field(text);
        const save = btn('btn primary sm', t('w.checklist.save'));
        const cancel = btn('btn sm', t('w.checklist.cancel'));
        const commit = () => {
          const value = entry.value.trim();
          if (!value || value === text) { draw(); return; }
          send('rename', i, value, text);
        };
        entry.onkeydown = (e) => { if (e.key === 'Enter' && !e.isComposing) { e.preventDefault(); commit(); } };
        save.onclick = commit;
        cancel.onclick = draw;
        row.classList.add('editing');
        row.replaceChildren(entry, save, cancel);
        // on a short screen the row being renamed moves to the top of the list (style.css), above the keyboard
        if (getComputedStyle(row).order !== '0') rows.scrollTop = 0;
        entry.focus();
        entry.select();
      };
      // the agent's list, without applying the rest of its config: a rebuild now would replace the widget under the editor
      const reload = async () => {
        const current = await api('/config').catch(() => null);
        if (!current?.config || current.version == null || !wrap.isConnected) return;
        const saved = (current.config.pages || []).find((p) => p.id === page.id)?.widgets?.find((x) => x.id === w.id);
        if (!saved) { close(); return; } // the widget is gone
        shown = clItems(saved.options?.items);
        version = current.version;
      };
      const send = async (op, index, text, expect) => {
        if (busy) return;
        if (text != null && clBadText(text)) { toast(t('w.checklist.failed')); return; }
        const before = shown, sentWith = version;
        let keep = false; // a rename that failed stays open with its text
        setBusy(true);
        try {
          let path = '/widget/' + encodeURIComponent(page.id) + '/' + encodeURIComponent(w.id) + '/checklist?op=' + op
            + '&version=' + encodeURIComponent(version ?? '');
          if (index != null) path += '&index=' + index;
          if (text != null) path += '&text=' + encodeURIComponent(text);
          if (expect != null) path += '&expect=' + encodeURIComponent(expect);
          const mark = configMark();
          const result = await api(path, 'POST', 8000);
          const after = Array.isArray(result?.items) ? result.items.map(String) : before;
          shown = after;
          if (result?.version != null) version = result.version;
          if (op === 'add' && input.value.trim() === text) input.value = '';
          applySaved(op, index, before, after, mark, result?.version, sentWith);
        } catch (error) {
          if (error?.status === 409 || error?.status == null) {
            // the list changed elsewhere, or no answer came (the agent may have stored it): show the agent's list. Its
            // version makes a repeat safe, since a change already stored no longer matches its index and text.
            await reload();
            toast(t(error?.status === 409 ? 'w.checklist.changed' : 'w.checklist.failed'));
          } else {
            keep = op === 'rename';
            toast(t('w.checklist.failed'));
          }
        } finally {
          busy = false;
          if (wrap.isConnected) {
            if (keep) setBusy(false);
            else draw();
            if (op === 'add') input.focus();
          }
        }
      };
      add.onclick = () => { const v = input.value.trim(); if (v) send('add', null, v, null); };
      input.onkeydown = (e) => { if (e.key === 'Enter' && !e.isComposing) { e.preventDefault(); add.onclick(); } };

      draw();
      wrap.append(card);
      document.body.append(wrap);
    };

    return { update() { if (day() !== lastDay) { lastDay = day(); render(); } } };
  },
};

// The time in words, to the nearest five minutes ("quarter past ten").
const NUM_WORDS = ['twelve', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven'];
export function timeInWords(d) {
  const total = d.getHours() * 60 + d.getMinutes();
  const r = Math.round(total / 5) * 5;
  const exact = r === total, over = total > r;
  const m = r % 60, hr = Math.floor(r / 60) % 24;
  const hourName = (x) => NUM_WORDS[x % 12];
  const minutes = { 5: 'five', 10: 'ten', 15: 'quarter', 20: 'twenty', 25: 'twenty-five', 30: 'half' };
  let main;
  if (m === 0) main = hr === 0 ? ['midnight'] : hr === 12 ? ['noon'] : [hourName(hr), "o'clock"];
  else if (m <= 30) main = [minutes[m], 'past', hourName(hr)];
  else main = [minutes[60 - m], 'to', hourName(hr + 1)];
  return { lead: exact ? "it's" : over ? "it's just after" : "it's almost", main };
}

W.wordclock = {
  bare: true, needs: ['tick'],
  create(box) {
    const lead = h('div', 'wc-lead'), main = h('div', 'wc-main'), date = h('div', 'wc-date');
    box.append(lead, main, date);
    let shown = '', shownDay = '';
    return {
      update() {
        const now = new Date();
        const day = now.toDateString();
        if (day !== shownDay) {
          shownDay = day;
          date.textContent = now.toLocaleDateString(LOCALE, { weekday: 'long', day: 'numeric', month: 'long' });
        }
        const t = timeInWords(now);
        const k = t.lead + t.main.join(' ');
        if (k === shown) return;
        shown = k;
        lead.textContent = t.lead;
        main.replaceChildren(...t.main.map((w, i) => h('span', i === t.main.length - 1 || t.main.length === 1 ? 'hr' : null, w + ' ')));
      },
    };
  },
};

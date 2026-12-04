import { LOCALE, agentClock, ago, api, fmtDur, fmtHM, h, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- Klipper printers (Snapmaker U1…): progress and time left
// The agent polls each printer's Moonraker API (Settings › General › Klipper printers) only while this widget shows it,
// and the widget reads /api/klipper: the printers' names, the connections' states and the print state, never an address
// or a key. The time left counts down here between answers, and the finish time follows from it.

// "offline" is an OctoPrint server without a connection to its printer (widgets/octoprint.js draws the same card)
const STATUS = { printing: 'printing', paused: 'paused', complete: 'finished', cancelled: 'cancelled', error: 'failed', standby: 'idle', startup: 'starting', shutdown: 'failed', offline: 'disconnected' };
const ERR = (kind) => 'w.klipper.err.' + (['dns', 'refused', 'timeout'].includes(kind) ? 'network' : ['auth', 'notLocal', 'notMoonraker'].includes(kind) ? kind : 'other');
/** The state's label; the printer kinds share the Klipper widget's words, and a kind may add its own (labels). */
const label = (kind, labels) => t(labels?.[kind] || 'w.klipper.' + kind);
// the job's temperatures, rounded in the render key as they are drawn
const TEMPS = new Set(['temp', 'target', 'bed', 'bedTarget', 'chamber']);
const temp = (v, target) => (v == null ? null : Math.round(v) + (target ? '/' + Math.round(target) : '') + '°');

/** The finish time: the clock time, with the weekday when it is not today. */
function finishAt(ms) {
  const d = new Date(Date.now() + ms);
  const day = d.toDateString() === new Date().toDateString() ? '' : d.toLocaleDateString(LOCALE, { weekday: 'short' }) + ' ';
  return day + fmtHM(d);
}

/** One tool head: the filament's colour, the material and the temperature; the one in use stands out. */
function tool(x, i) {
  const n = Number.isInteger(x.index) ? x.index : i; // a head the printer gave no temperature for is left out: keep the others' numbers
  const swatch = h('i', 'kp-swatch');
  if (x.color) swatch.style.background = x.color;
  else swatch.classList.add('empty');
  const chip = h('span', 'kp-tool', swatch, h('span', 'kp-tool-n', 'T' + n), h('b', null, temp(x.temp, x.target) || '—'));
  if (x.material) chip.title = x.material;
  if (x.active) chip.classList.add('active');
  return chip;
}

/**
 * The compact view for a small widget (a 3 × 2 tile, see style.css): the percentage large, the time left, the bar, and one
 * line with the finish time and the tool head in use. Always built; the stylesheet shows it instead of the rows above it
 * only when the widget is small.
 */
function mini(job, kind, active, left, bar, o, labels) {
  const big = h('b', 'kp-mini-pct', active && job.percent != null ? job.percent + '%' : label(kind, labels));
  const top = h('div', 'kp-mini-top', big, left != null ? h('b', 'kp-mini-left', fmtDur(left)) : null);
  const sub = [];
  if (kind === 'printing' && left != null) sub.push(h('span', null, t('w.klipper.done', { time: finishAt(left) })));
  else if (kind === 'paused') sub.push(h('span', null, t('w.klipper.paused')));
  else if (o.file !== false && job.file) { const f = h('span', 'kp-mini-file', job.file); f.dir = 'auto'; sub.push(f); }
  const used = (job.tools || []).find((x) => x.active) || (job.tools || [])[0];
  if (o.temps !== false && used && used.temp != null) {
    const swatch = h('i', 'kp-swatch');
    if (used.color) swatch.style.background = used.color;
    else swatch.classList.add('empty');
    sub.push(h('span', 'kp-mini-tool', swatch, h('b', null, temp(used.temp, used.target))));
  }
  return h('div', 'kp-mini', top, bar, sub.length ? h('div', 'kp-mini-sub', ...sub) : null);
}

/**
 * Rows that do not fit are left out whole, not cut in half: first the temperatures, then the layer and file line, then
 * the tool heads. The compact view (style.css) needs none of this: its rows are hidden already.
 */
const DROP = ['kp-temps', 'kp-info', 'kp-tools'];
function fit(list) {
  for (const c of list.children) {
    c.style.minHeight = '';
    for (const cls of DROP) c.querySelector(':scope > .' + cls)?.classList.remove('kp-cut');
    for (const cls of DROP) {
      if (c.scrollHeight <= c.clientHeight + 1) break;
      c.querySelector(':scope > .' + cls)?.classList.add('kp-cut');
    }
    // with only the name, state, bar and time left it still doesn't fit (several printers in a small widget): the card
    // keeps their height and the list scrolls, so every printer stays readable
    if (c.scrollHeight > c.clientHeight + 1) c.style.minHeight = c.scrollHeight + 'px';
  }
}

function card(p, o, kindOf = {}) {
  const job = p.job || {};
  const kind = p.state !== 'connected' ? null : STATUS[job.status] || 'idle';
  const active = kind === 'printing' || kind === 'paused';
  const head = h('div', 'kp-head', h('span', 'mq-dot'), h('b', 'kp-name', p.name),
    h('span', 'kp-status', kind ? label(kind, kindOf.labels) + (active && job.percent != null ? ' · ' + job.percent + '%' : '')
      : p.state === 'error' ? t('w.offline') : p.state === 'connecting' ? t('panel.connecting') : t('w.klipper.off')));
  head.classList.add(p.state === 'connected' ? 'connected' : p.state);
  const rows = [head];
  if (p.state === 'error') rows.push(h('div', 'st-error', t((kindOf.err || ERR)(p.errorKind))));
  if (kind) {
    const width = (kind === 'finished' ? 100 : active ? job.percent || 0 : 0) + '%';
    const bar = () => {
      const fill = h('i');
      fill.style.width = width;
      const b = h('div', 'kp-bar', fill);
      b.classList.add(kind);
      return b;
    };
    const barred = kind !== 'disconnected'; // nothing to show progress of while OctoPrint has no printer
    if (barred) rows.push(bar());
    // counted from when the agent read it, on the agent's clock. A paused print does not count down
    const since = kind === 'printing' ? Math.max(0, agentClock() - (job.remainingAt || agentClock())) : 0;
    const left = active && job.remainingSec != null ? Math.max(0, job.remainingSec * 1000 - since) : null;
    if (left != null) {
      rows.push(h('div', 'kp-time', h('b', null, t('w.klipper.left', { dur: fmtDur(left) })),
        kind === 'paused' ? null : h('span', null, t('w.klipper.done', { time: finishAt(left) }))));
    } else if (job.message && (kind === 'failed' || kind === 'starting')) rows.push(h('div', 'st-error', job.message));
    const compact = mini(job, kind, active, left, barred ? bar() : null, o, kindOf.labels);
    const info = [];
    if (active && job.layers) info.push(t('w.klipper.layer', { n: job.layer || 0, total: job.layers }));
    if (o.file !== false && job.file && (active || kind === 'finished' || kind === 'cancelled' || kind === 'failed')) info.push(job.file);
    if (info.length) { const line = h('div', 'kp-info', info.join(' · ')); line.dir = 'auto'; rows.push(line); }
    if (o.temps !== false) {
      const tools = job.tools || [];
      // several tool heads (Snapmaker U1): a chip each, with the filament's colour; one head is just "Nozzle"
      if (tools.length > 1) rows.push(h('div', 'kp-tools', ...tools.map(tool)));
      const temps = [
        tools.length === 1 ? [t('w.klipper.nozzle'), temp(tools[0].temp, tools[0].target)] : null,
        [t('w.klipper.bed'), temp(job.bed, job.bedTarget)], [t('w.klipper.chamber'), temp(job.chamber)],
      ].filter((x) => x && x[1]).map(([label, v]) => h('span', null, label + ' ', h('b', null, v)));
      if (temps.length) rows.push(h('div', 'kp-temps', ...temps));
    }
    rows.push(compact); // last, so the card's centring (style.css) holds in both views
  }
  return h('div', 'kp-card', ...rows);
}

/**
 * A printer widget reading `path` (/klipper, /octoprint): the agent's printers in the Klipper widget's shape. `kindOf`
 * names the kind's own strings: `turnOn`, `err` (an error kind → its string key) and `labels` (a state → its string key).
 */
export const printerWidget = (path, kindOf = {}) => ({
  needs: ['tick'],
  create(box, { o }) {
    let data = null, failed = false, okAt = 0, lastKey = '', list = null;
    const load = () => api(path, 'GET', 5000).then((r) => { data = r; failed = false; }, () => { failed = true; });
    const render = () => {
      // the countdown is in minutes: draw again when the minute or the data changes, not on every tick. The times of the
      // answer (at), of each printer's last report (updated) and of the time left (remainingAt) change on every poll; with
      // the minute in the key, leaving them out keeps an unchanged printer from being rebuilt every 5 s
      const key = JSON.stringify([data, failed, Math.floor(Date.now() / 60000)],
        (k, v) => (k === 'at' || k === 'updated' || k === 'remainingAt' ? undefined
          : TEMPS.has(k) && typeof v === 'number' ? Math.round(v) : v)); // temperatures as drawn, in whole degrees
      if (key === lastKey) return;
      lastKey = key;
      if (!data) { box.replaceChildren(h('div', 'empty', t(failed ? 'w.unavailable' : 'w.loading'))); return; }
      if (!data.enabled) { box.replaceChildren(h('div', 'empty', t(kindOf.turnOn || 'w.klipper.turnOn'))); return; }
      const want = String(o.printer || '').trim().toLowerCase();
      const printers = (data.printers || []).filter((p) => !want || p.name.toLowerCase() === want);
      if (!printers.length) { box.replaceChildren(h('div', 'empty', t(want ? 'w.klipper.notFound' : 'w.klipper.none'))); return; }
      list = h('div', 'kp-list', ...printers.map((p) => card(p, o, kindOf)));
      // a request that failed keeps the last answer on screen, and says how old it is
      box.replaceChildren(...[failed && okAt ? h('div', 'st-error', t('w.klipper.stale', { age: ago(okAt) })) : null, list].filter(Boolean));
      fit(list);
    };
    const watch = typeof ResizeObserver === 'function' ? new ResizeObserver(() => { if (list?.isConnected) fit(list); }) : null;
    watch?.observe(box);
    const tick = every(5000, async () => { await load(); if (data && !failed) okAt = Date.now(); render(); });
    return { update: () => { tick(); render(); }, destroy() { watch?.disconnect(); } };
  },
});

W.klipper = printerWidget('/klipper');

import { LOCALE, agentClock, ago, api, fmtDur, fmtHM, h, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- Bambu Lab printers: the print's progress and time left
// The agent holds the connection to each printer (Settings › General › Bambu Lab printers) and keeps its last report; the
// widget reads /api/bambu: the printers' names, the connections' states and the reports, never an address or a code. The
// time left counts down here between reports, from when the printer last sent it, and the finish time follows from it.

const STATUS = { RUNNING: 'printing', PREPARE: 'preparing', SLICING: 'preparing', INIT: 'preparing', PAUSE: 'paused', FINISH: 'finished', FAILED: 'failed' };
const ERR = (kind) => 'w.bambu.err.' + (['dns', 'refused', 'timeout'].includes(kind) ? 'network' : ['tls', 'pinChanged', 'auth', 'config', 'notLocal'].includes(kind) ? kind : 'other');
const temp = (v, target) => (v == null ? null : Math.round(v) + (target ? '/' + Math.round(target) : '') + '°');

/** The finish time: the clock time, with the weekday when it is not today. */
function finishAt(ms) {
  const d = new Date(Date.now() + ms);
  const day = d.toDateString() === new Date().toDateString() ? '' : d.toLocaleDateString(LOCALE, { weekday: 'short' }) + ' ';
  return day + fmtHM(d);
}

function card(p, o) {
  const job = p.job || {};
  const kind = p.state !== 'connected' ? null : STATUS[job.status] || 'idle';
  const active = kind === 'printing' || kind === 'paused' || kind === 'preparing';
  const head = h('div', 'bb-head', h('span', 'mq-dot'), h('b', 'bb-name', p.name),
    h('span', 'bb-status', kind ? t('w.bambu.' + kind) + (active && job.percent != null ? ' · ' + job.percent + '%' : '')
      : p.state === 'error' ? t('w.offline') : p.state === 'connecting' ? t('panel.connecting') : t('w.bambu.off')));
  head.classList.add(p.state === 'connected' ? 'connected' : p.state);
  const rows = [head];
  if (p.state === 'error') rows.push(h('div', 'st-error', t(ERR(p.errorKind))));
  if (kind) {
    const fill = h('i');
    fill.style.width = (kind === 'finished' ? 100 : active ? job.percent || 0 : 0) + '%';
    const bar = h('div', 'bb-bar', fill);
    bar.classList.add(kind);
    rows.push(bar);
    if (active && job.remainingMin != null) {
      // counted from when the printer sent it, on the agent's clock: a report a minute old shows a minute less. A paused
      // print does not count down: its time left is what the printer said
      const since = kind === 'printing' ? Math.max(0, agentClock() - (job.remainingAt || agentClock())) : 0;
      const left = Math.max(0, job.remainingMin * 60000 - since);
      rows.push(h('div', 'bb-time', h('b', null, t('w.bambu.left', { dur: fmtDur(left) })),
        kind === 'paused' ? null : h('span', null, t('w.bambu.done', { time: finishAt(left) }))));
    } else if (kind === 'failed' && job.errorCode) rows.push(h('div', 'st-error', t('w.bambu.error', { code: job.errorCode.toString(16).toUpperCase() })));
    const info = [];
    if (active && job.layers) info.push(t('w.bambu.layer', { n: job.layer || 0, total: job.layers }));
    if (o.file !== false && job.file && (active || kind === 'finished' || kind === 'failed')) info.push(job.file);
    if (info.length) { const line = h('div', 'bb-info', info.join(' · ')); line.dir = 'auto'; rows.push(line); }
    if (o.temps !== false) {
      const temps = [[t('w.bambu.nozzle'), temp(job.nozzle, job.nozzleTarget)], [t('w.bambu.bed'), temp(job.bed, job.bedTarget)], [t('w.bambu.chamber'), temp(job.chamber)]]
        .filter(([, v]) => v).map(([label, v]) => h('span', null, label + ' ', h('b', null, v)));
      if (temps.length) rows.push(h('div', 'bb-temps', ...temps));
    }
  }
  return h('div', 'bb-card', ...rows);
}

W.bambu = {
  needs: ['tick'],
  create(box, { o }) {
    let data = null, failed = false, lastKey = '';
    const load = () => api('/bambu', 'GET', 5000).then((r) => { data = r; failed = false; }, () => { failed = true; });
    const render = () => {
      // the countdown is in minutes: draw again when the minute changes, not on every tick
      const key = JSON.stringify([data, failed, Math.floor(Date.now() / 60000)]);
      if (key === lastKey) return;
      lastKey = key;
      if (!data) { box.replaceChildren(h('div', 'empty', t(failed ? 'w.unavailable' : 'w.loading'))); return; }
      if (!data.enabled) { box.replaceChildren(h('div', 'empty', t('w.bambu.turnOn'))); return; }
      const want = String(o.printer || '').trim().toLowerCase();
      const printers = (data.printers || []).filter((p) => !want || p.name.toLowerCase() === want);
      if (!printers.length) { box.replaceChildren(h('div', 'empty', t(want ? 'w.bambu.notFound' : 'w.bambu.none'))); return; }
      const list = h('div', 'bb-list', ...printers.map((p) => card(p, o)));
      // a request that failed keeps the last answer on screen, and says how old it is
      box.replaceChildren(...[failed && data.at ? h('div', 'st-error', t('w.bambu.stale', { age: ago(data.at) })) : null, list].filter(Boolean));
    };
    const tick = every(10000, async () => { await load(); if (data && !failed) data.at = Date.now(); render(); });
    return { update: () => { tick(); render(); } };
  },
};

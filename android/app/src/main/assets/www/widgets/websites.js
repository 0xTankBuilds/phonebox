import { LOCALE, PREVIEW, api, fmtHM, h, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- Website status: whether chosen websites are up
// The agent checks each site set in Settings › General › Website status with a plain GET (every minute by default, only
// while a widget or a rule uses it), so the widget reads /api/websites: each site's id, name, state, status code, response
// time and the kind of a failure. The address never reaches the phone. With "autoHide" on, the widget gives its place to
// the widgets next to it while every site it shows is up, and comes back as soon as one is not.

const ERRORS = { status: 'w.websites.err.status', word: 'w.websites.err.word', tls: 'w.websites.err.tls', dns: 'w.websites.err.dns',
  refused: 'w.websites.err.refused', timeout: 'w.websites.err.timeout' };

/** The names or ids a widget lists (its "sites" option), lower case; empty = every site. */
export function listedSites(text) {
  return String(text ?? '').split(',').map((s) => s.trim().toLowerCase()).filter(Boolean);
}

/**
 * The sites a widget shows, in the settings' order. An entry is an id first ("home-server" is the site with that id even
 * when another one is named "Home Server"), a name only when no site has it as its id, as the agent picks them.
 */
export function shownSites(sites, listed) {
  const all = Array.isArray(sites) ? sites : [];
  if (!listed.length) return all;
  const lower = (v) => String(v ?? '').toLowerCase();
  const picked = new Set();
  for (const l of listed) {
    const byId = all.filter((s) => lower(s.id) === l);
    for (const s of byId.length ? byId : all.filter((s) => lower(s.name) === l)) picked.add(s);
  }
  return all.filter((s) => picked.has(s));
}

/** True when there is something to show and every site shown is up: the widget may hide. */
export function allUp(shown) {
  return shown.length > 0 && shown.every((s) => s.state === 'up');
}

function detail(s, o) {
  if (s.state === 'down') {
    const why = t(ERRORS[s.errorKind] || 'w.websites.err.other');
    return s.code != null ? `${s.code} · ${why}` : why;
  }
  if (s.state === 'up') return o.times !== false && s.ms != null ? `${s.ms.toLocaleString(LOCALE)} ms` : (s.code != null ? String(s.code) : '');
  return t(s.state === 'off' ? 'w.websites.notUsed' : 'w.loading');
}

function row(s, o) {
  return h('div', 'ws-row ws-' + (['up', 'down'].includes(s.state) ? s.state : 'unknown'),
    h('span', 'ws-dot'), h('span', 'ws-name', s.name), h('span', 'ws-detail', detail(s, o)));
}

W.websites = {
  needs: ['tick'],
  create(box, { o, reflow }) {
    const listed = listedSites(o.sites);
    let data = null, failed = false, lastKey = '', destroyed = false;
    // hidden from the start, so a panel whose sites are all up does not flash the widget on every page turn
    const canHide = o.autoHide === true && !!reflow && !PREVIEW;
    const hide = (v) => { if (!destroyed && box.hidden !== v) { box.hidden = v; reflow?.(); } };
    if (canHide) { box.hidden = true; queueMicrotask(() => { if (!destroyed) reflow(); }); }
    const title = h('div', 'w-title', t('w.websites.title'), h('span', 'w-sub', ''));
    const body = h('div', 'ws-body');
    box.append(title, body);
    const load = () => api('/websites', 'GET', 8000).then((r) => { data = r; failed = false; }, () => { failed = true; return false; });
    const render = () => {
      const shown = data ? shownSites(data.sites, listed) : [];
      // the agent unreachable or the section off is never "all up": the widget shows why. Before the first answer it stays
      // as it is (hidden from the start)
      if (canHide && (data || failed)) hide(!failed && !!data?.enabled && allUp(shown));
      const key = JSON.stringify([data, failed, o.times]);
      if (key === lastKey) return;
      lastKey = key;
      const empty = (text) => {
        title.querySelector('.w-sub').textContent = '';
        box.classList.remove('ws-alert');
        body.replaceChildren(h('div', 'empty', text));
      };
      // a failed refresh never leaves the last rows up as if they were current
      if (failed || !data) { empty(t(failed ? 'w.unavailable' : 'w.loading')); return; }
      if (!data.enabled) { empty(t('w.websites.turnOn')); return; }
      if (!shown.length) { empty(t('w.websites.none')); return; }
      const down = shown.filter((s) => s.state === 'down').length;
      title.querySelector('.w-sub').textContent = down ? t('w.websites.down', { n: down })
        : (() => { const at = Math.max(0, ...shown.map((s) => s.checked || 0)); return at ? fmtHM(new Date(at)) : ''; })();
      box.classList.toggle('ws-alert', down > 0);
      body.replaceChildren(h('div', 'ws-list', ...shown.map((s) => row(s, o))));
    };
    const tick = every(15_000, async () => { const ok = await load(); render(); return ok; }, 10_000);
    return { update: () => { tick(); render(); }, destroy() { destroyed = true; } };
  },
};

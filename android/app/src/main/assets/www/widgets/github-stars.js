import { LOCALE, api, fmtHM, h, t } from '../main.js';
import { W } from '../registry.js';
import { every, lines } from './helpers.js';

// ---------------------------------------------------------------- GitHub stars: the star counts of chosen repositories
// The agent reads each repository this widget lists from api.github.com (at most 8 in all, each every 20 minutes, only
// while a widget lists it) and keeps one count per day, so the widget reads /api/github-stars: the counts and their
// changes since yesterday and over the last week. A change shows only once there is a count to compare with.

/** owner/name from what the options list, as the agent reads it (also a github.com address or with .git); null when not one. */
export function repoName(text) {
  let s = String(text ?? '').trim();
  for (const prefix of ['https://github.com/', 'http://github.com/', 'github.com/']) {
    if (s.toLowerCase().startsWith(prefix)) { s = s.slice(prefix.length); break; }
  }
  s = s.replace(/\/+$/, '');
  if (s.toLowerCase().endsWith('.git')) s = s.slice(0, -4);
  if (!/^[A-Za-z0-9](?:[A-Za-z0-9]|-(?=[A-Za-z0-9])){0,38}\/[A-Za-z0-9._-]{1,100}$/.test(s)) return null;
  const name = s.slice(s.indexOf('/') + 1);
  return name === '.' || name === '..' ? null : s;
}

const ERRORS = { notFound: 'w.ghstars.notFound', rateLimited: 'w.ghstars.rateLimited', network: 'w.ghstars.network', tooMany: 'w.ghstars.tooMany' };
const count = (n) => n.toLocaleString(LOCALE);
const signed = (n) => (n > 0 ? '+' : n < 0 ? '−' : '±') + count(Math.abs(n));

function change(n, text) {
  const el = h('span', 'gs-chg ' + (n > 0 ? 'up' : n < 0 ? 'down' : 'flat'), text);
  return el;
}

function row(name, r, o) {
  const slash = name.indexOf('/');
  const label = h('span', 'gs-name', h('span', 'gs-owner', name.slice(0, slash + 1)), h('b', null, name.slice(slash + 1)));
  label.dir = 'ltr';
  const head = h('div', 'gs-head', label);
  if (r?.stars != null) head.append(h('span', 'gs-count', h('span', 'gs-star', '★'), count(r.stars)));
  const parts = [head];
  if (!name.includes('/')) return h('div', 'gs-row', head);
  if (r?.error && (r.stars == null || r.error !== 'network')) {
    parts.push(h('div', 'gs-err', t(ERRORS[r.error] || 'w.ghstars.other')));
  } else if (r?.stars == null) {
    parts.push(h('div', 'gs-err', t('w.loading')));
  } else if (o.changes !== false && (r.today != null || r.week != null)) {
    const chips = [];
    if (r.today != null) chips.push(change(r.today, t('w.ghstars.today', { n: signed(r.today) })));
    if (r.week != null) chips.push(change(r.week, t('w.ghstars.days', { n: signed(r.week), d: r.weekDays })));
    parts.push(h('div', 'gs-changes', ...chips));
  }
  return h('div', 'gs-row', ...parts);
}

/** Rows that do not fit are left out whole, from the end, so no repository is cut in half. */
function fit(list) {
  const rows = [...list.children];
  for (const r of rows) r.hidden = false;
  for (let i = rows.length - 1; i > 0 && list.scrollHeight > list.clientHeight + 1; i--) rows[i].hidden = true;
}

W['github-stars'] = {
  needs: ['tick'],
  create(box, { o }) {
    // an array of names, as the editor saves it: the agent reads nothing else, so neither does the widget
    const listed = Array.isArray(o.repos) ? lines(o.repos, []) : [];
    const seen = new Set();
    // each repository once, in any letter case; what is not owner/name shows as such, and is never asked
    const wanted = listed.map((x) => ({ text: x, name: repoName(x) }))
      .filter((x) => !x.name || !seen.has(x.name.toLowerCase()) && seen.add(x.name.toLowerCase()));
    let data = null, failed = false, lastKey = '', list = null;
    const title = h('div', 'w-title', t('w.ghstars.title'), h('span', 'w-sub', ''));
    box.append(title);
    const body = h('div', 'gs-body');
    box.append(body);
    const load = () => api('/github-stars', 'GET', 8000).then((r) => { data = r; failed = false; }, () => { failed = true; return false; });
    const render = () => {
      const key = JSON.stringify([data?.repos, failed, o.changes]);
      if (key === lastKey) return;
      lastKey = key;
      if (!wanted.length) { body.replaceChildren(h('div', 'empty', t('w.ghstars.none'))); return; }
      if (!data) { body.replaceChildren(h('div', 'empty', t(failed ? 'w.unavailable' : 'w.loading'))); return; }
      const byName = new Map((data.repos || []).map((r) => [String(r.repo).toLowerCase(), r]));
      list = h('div', 'gs-list', ...wanted.map((x) => x.name
        ? row(x.name, byName.get(x.name.toLowerCase()), o)
        : h('div', 'gs-row', h('div', 'gs-head', h('span', 'gs-name', x.text)), h('div', 'gs-err', t('w.ghstars.invalid')))));
      body.replaceChildren(list);
      const updated = Math.max(0, ...(data.repos || []).map((r) => r.updated || 0));
      title.querySelector('.w-sub').textContent = updated ? fmtHM(new Date(updated)) : '';
      fit(list);
    };
    const watch = typeof ResizeObserver === 'function' ? new ResizeObserver(() => { if (list?.isConnected) fit(list); }) : null;
    watch?.observe(box);
    const tick = every(60_000, async () => { const ok = await load(); render(); return ok; }, 15_000);
    return { update: () => { tick(); render(); }, destroy() { watch?.disconnect(); } };
  },
};

import { h, bridge, haptic, toast, t, tp, tpv, en, LOCALE, PANEL_HEADERS } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- this device's apps
// The native bridge supplies launchable apps and WebViewAssetLoader serves their cached icons
// (see PhoneApps.kt), so this widget does not depend on the agent or a network connection.
// The list stays on the phone: it is never sent to the agent, logged or stored by the page.
const ICON_BASE = '/phoneicons/';

/** Search text without case or accents: "É" finds "e", "ı" and "İ" find "i". */
export const foldName = (s) => String(s ?? '').toLowerCase().normalize('NFD').replace(/\p{M}/gu, '').replace(/ı/g, 'i');

W.phoneapps = {
  needs: ['tick'],
  create(box, { o }) {
    box.classList.add('w-apps');
    const confirm = o.confirm === true; // A launcher opens on one tap unless confirmation is enabled.
    const sortLocale = LOCALE || undefined;
    // "Apps to show": names or parts of names, comma-separated. An app is shown when its name contains one of them,
    // in the order they are given, so a small launcher of chosen apps keeps the order the user wrote.
    const only = String(o.only || '').split(',').map((s) => foldName(s.trim())).filter(Boolean);
    const rank = (a) => only.findIndex((part) => foldName(a.name).includes(part));
    // null: not read yet (or the phone is still reading the list); [] : no launcher apps
    let apps = null, raw = '', q = '', busy = null, armed = null, armTimer = 0, destroyed = false, shown = '';
    // id -> { key, el, img, name, fold }: tiles are built once per app and reused, so a search, a tap or a refresh with
    // the same apps changes classes and order only and does not fetch the icons again
    const tiles = new Map();

    const count = h('span', 'ap-count');
    const head = h('div', 'w-title', o.title || en('Apps'), count);
    const search = h('input', 'ap-search');
    search.type = 'search';
    search.placeholder = tp('Search apps');
    search.setAttribute('aria-label', tp('Search apps'));
    search.autocomplete = 'off';
    search.spellcheck = false;
    search.addEventListener('input', () => {
      q = foldName(search.value.trim());
      box.classList.toggle('has-query', !!q); // a short tile keeps the search box while it filters (style.css)
      render();
    });
    const grid = h('div', 'ap-grid');
    const empty = h('div', 'empty');
    empty.hidden = true;
    box.append(head, ...(o.search === false ? [] : [search]), grid, empty);

    // An icon is fetched when its tile first scrolls into view: a phone with hundreds of apps loads a screenful at first.
    const seen = typeof IntersectionObserver === 'function'
      ? new IntersectionObserver((entries) => entries.forEach((e) => { if (e.isIntersecting) { seen.unobserve(e.target); loadIcon(e.target); } }),
        { root: grid, rootMargin: '200px' })
      : null;

    // Fetched with the panel header: a widget's iframe must not probe installed apps through image load/error.
    const loadIcon = (el) => {
      const tile = el && el.pbTile;
      if (!tile || tile.icon || destroyed) return;
      tile.icon = true;
      const letter = () => { if (tile.img.parentNode) tile.img.replaceWith(h('span', 'ap-ico ap-letter', (tile.name || '?').slice(0, 1).toUpperCase())); };
      if (!tile.version) { letter(); return; } // the phone could not draw this app's icon
      fetch(`${ICON_BASE}${tile.id}.png?v=${encodeURIComponent(tile.version)}`, { headers: PANEL_HEADERS })
        .then((r) => { if (!r.ok || r.status === 204) throw new Error('App icon unavailable'); return r.blob(); }) // 204: not drawn yet
        .then((blob) => {
          if (destroyed || !tile.img.isConnected) return;
          const url = URL.createObjectURL(blob);
          const done = () => URL.revokeObjectURL(url); // the decoded picture stays on the tile
          tile.img.addEventListener('load', done, { once: true });
          tile.img.addEventListener('error', () => { done(); letter(); }, { once: true });
          tile.img.src = url;
        })
        .catch(letter);
    };

    const disarm = () => { clearTimeout(armTimer); armed = null; mark(); };

    const open = (a) => {
      haptic();
      busy = a.id;
      mark();
      let ok = false;
      try { ok = bridge.launchApp(a.id) === true; } catch (_) { ok = false; }
      if (!ok) toast(tpv('Could not open {name}', { name: a.name }), 'err');
      busy = null;
      mark();
    };

    const tile = (a) => {
      const img = h('img', 'ap-ico');
      img.alt = '';
      img.decoding = 'async';
      const name = h('span', 'ap-name', a.name);
      const el = h('button', 'ap-tile', img, name);
      el.title = a.name;
      const entry = { id: a.id, name: a.name, version: a.iconVersion == null ? '' : String(a.iconVersion), img, el, label: name,
        fold: foldName(a.name), key: JSON.stringify([a.name, a.iconVersion ?? '']), icon: false };
      el.pbTile = entry;
      el.addEventListener('click', () => {
        if (!confirm || armed === a.id) { clearTimeout(armTimer); armed = null; open(a); return; }
        haptic();
        armed = a.id;
        clearTimeout(armTimer);
        armTimer = setTimeout(disarm, 4000);
        mark();
      });
      return entry;
    };

    // Armed and busy are shown on the tiles in place, so the focused tile keeps its focus for the second tap or Enter.
    const mark = () => {
      for (const e of tiles.values()) {
        const isArmed = armed === e.id;
        e.el.classList.toggle('armed', isArmed);
        e.el.classList.toggle('busy', busy === e.id);
        e.label.textContent = isArmed ? tp('Tap again to open') : e.name;
      }
    };

    const available = () => !!(bridge && bridge.phoneApps && bridge.launchApp);

    // false when the list could not be read, so every() tries again soon
    const load = () => {
      if (!available()) return true;
      try {
        const text = bridge.phoneApps();
        if (text === raw) return apps !== null;
        raw = text;
        const list = JSON.parse(text || 'null');
        if (!Array.isArray(list)) return false; // still reading; a "phoneapps" event follows
        apps = list.filter((a) => a && typeof a.id === 'string' && a.id)
          .map((a) => ({ id: a.id, name: String(a.name || a.id), iconVersion: a.iconVersion }))
          .filter((a) => !only.length || rank(a) >= 0)
          .sort((x, y) => (only.length ? rank(x) - rank(y) : 0) || x.name.localeCompare(y.name, sortLocale, { sensitivity: 'base', numeric: true }));
        build();
        return true;
      } catch (_) {
        return false;
      }
    };

    // Reuse the tiles whose name and icon did not change; drop the others with their icons.
    const build = () => {
      const next = new Map(), added = [];
      for (const a of apps) {
        const old = tiles.get(a.id);
        const key = JSON.stringify([a.name, a.iconVersion ?? '']);
        if (old && old.key === key) { next.set(a.id, old); continue; }
        if (old && seen) seen.unobserve(old.el);
        const entry = tile(a);
        next.set(a.id, entry);
        added.push(entry.el);
      }
      for (const [id, old] of tiles) if (!next.has(id) && seen) seen.unobserve(old.el);
      tiles.clear();
      next.forEach((v, k) => tiles.set(k, v));
      if (armed && !tiles.has(armed)) { clearTimeout(armTimer); armed = null; }
      grid.replaceChildren(...[...tiles.values()].map((e) => e.el));
      // after the tiles are in the grid: without an observer an icon (or its letter) goes in at once and needs its tile
      for (const el of added) if (seen) seen.observe(el); else loadIcon(el);
      shown = '';
      mark();
    };

    const message = (text) => {
      grid.hidden = true;
      empty.hidden = false;
      empty.textContent = text;
    };

    const render = () => {
      if (!available()) {
        count.textContent = '';
        // No bridge at all: a browser. A bridge without the two calls: an app from before this widget.
        return message(bridge ? t('phoneapps.updateApp') : t('phoneapps.needsApp'));
      }
      if (!apps) { count.textContent = ''; return message(tp('Loading…')); }
      if (!apps.length) { count.textContent = ''; return message(tp('No apps found')); }
      const state = JSON.stringify([raw.length, q]);
      if (state === shown) return;
      shown = state;
      let n = 0;
      for (const e of tiles.values()) {
        const match = !q || e.fold.includes(q);
        e.el.hidden = !match;
        if (match) n++;
      }
      count.textContent = ` ${q ? n + '/' : ''}${apps.length}`;
      if (!n) return message(tpv('No apps match "{q}"', { q: search.value.trim() }));
      grid.hidden = false;
      empty.hidden = true;
    };

    const changed = () => { if (!destroyed && load()) render(); };
    window.addEventListener('phoneapps', changed);
    // Ask again now and then: the phone reads the list again when it is old, and when apps are installed or removed.
    const tick = every(10 * 60_000, () => { const ok = load(); render(); return ok; }, 3000);
    tick();
    render();
    return {
      update: () => { if (!destroyed) { tick(); render(); } },
      destroy: () => {
        destroyed = true;
        clearTimeout(armTimer);
        window.removeEventListener('phoneapps', changed);
        if (seen) seen.disconnect();
      },
    };
  },
};

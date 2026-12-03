import { api, h, haptic, shortDur, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- Slack: unread mentions and direct messages
// The agent polls Slack with the user's own token and keeps the last list; the widget reads it from /api/slack. The text
// comes only while a widget has "Show message text" on, and each widget shows it only with its own option on (the answer is
// shared). It is shown with textContent (h), so markup in it stays literal.
// The ↻ button asks the agent to poll now, then reads the list again until its "checked" changes, 30 s at most.

const ago = (ms) => (Date.now() - ms < 60_000 ? t('time.justNow') : t('time.ago', { dur: shortDur(Date.now() - ms) }));

W.slack = {
  needs: ['tick'],
  create(box, { o }) {
    let data = null, failed = false, lastKey = '', reading = null;
    let busy = false, run = 0, dimmed = false, dimTimer = 0; // the ↻ button
    // one read at a time, so answers cannot arrive out of order
    const load = () => {
      reading = reading || api('/slack', 'GET', 5000).then((r) => { data = r; failed = false; return true; }, () => { failed = true; return false; })
        .finally(() => { reading = null; });
      return reading;
    };
    const done = (tap) => { if (tap === run && busy) { busy = false; render(); } };
    const refresh = async () => {
      if (busy) return;
      haptic();
      const tap = ++run;
      busy = true;
      render();
      setTimeout(() => done(tap), 30000); // ends the re-reads, and a late answer cannot keep it spinning
      try {
        const r = await api('/slack/refresh', 'POST', 5000);
        if (tap !== run) return; // removed (destroy) while it waited: nothing more changes
        clearTimeout(dimTimer);
        dimmed = r?.retryIn > 0;
        if (dimmed) dimTimer = setTimeout(() => { dimmed = false; render(); }, Math.min(r.retryIn, 60) * 1000);
        render();
        if (r?.accepted) {
          while (tap === run && busy) {
            await new Promise((ok) => setTimeout(ok, 2000));
            if (tap === run && busy && await load() && data?.snapshot?.checked !== r.checked) break;
          }
        }
      } catch (_) {}
      done(tap);
    };
    const button = h('button', 'sl-refresh', h('span', null, '↻'));
    button.type = 'button';
    button.addEventListener('click', refresh);
    const render = () => {
      // the times are in minutes: draw again when the minute changes, not on every tick
      const key = JSON.stringify([data, failed, Math.floor(Date.now() / 60000), busy, dimmed]);
      if (key === lastKey) return;
      lastKey = key;
      button.setAttribute('aria-label', t('w.slack.refresh'));
      button.disabled = busy;
      button.classList.toggle('busy', busy);
      button.classList.toggle('dim', dimmed);
      const title = h('div', 'w-title', t('w.slack.title'));
      if (!data) { box.replaceChildren(h('div', 'empty', t(failed ? 'w.unavailable' : 'w.loading'))); return; }
      if (!data.enabled) { box.replaceChildren(title, h('div', 'empty', t('w.slack.turnOn'))); return; }
      const s = data.snapshot || {};
      // no list yet: connecting, or the error that keeps it from loading (no token, a token Slack refused)
      if (!s.updated) { box.replaceChildren(s.checked ? h('div', 'st-head', title, button) : title, h('div', 'empty', s.error || t('panel.connecting'))); return; }
      // the agent's own cap: a list over an hour old (kept here while the agent cannot be reached) shows no text
      const fresh = Date.now() - s.updated <= 3_600_000;
      const rows = (s.items || []).map((m) => {
        const line = h('span', 'sl-line', h('b', null, m.sender), m.conversation !== m.sender ? h('span', 'sl-where', m.conversation) : null);
        // no text line without this widget's own option (or once a kept list is an hour old): the sender, the conversation
        // and the time
        const text = o.text === true && m.text && fresh ? h('small', 'sl-text', m.text) : null;
        line.dir = 'auto'; // people write in their own language, whatever the panel's
        if (text) text.dir = 'auto';
        return h('div', 'sl-row', h('span', 'sl-kind', m.kind === 'dm' ? '✉' : '@'), h('span', 'sl-info', line, text),
          h('small', 'sl-time', ago(m.at)));
      });
      // replaceChildren writes a null as the text "null", so the lines that are not there are left out
      box.replaceChildren(...[
        h('div', 'st-head', title, button, h('span', 'st-count', t('w.slack.unread', { count: (s.count || 0) + (s.capped ? '+' : '') }))),
        failed || s.error ? h('div', 'st-error', t('w.slack.stale', { age: ago(s.updated) })) : null,
        s.error ? h('div', 'st-error', s.error) : null,
        rows.length ? h('div', 'st-list', ...rows) : h('div', 'empty', t('w.slack.none')),
      ].filter(Boolean));
    };
    const tick = every(15000, async () => { await load(); render(); });
    return {
      update: () => { tick(); render(); },
      destroy: () => { run++; clearTimeout(dimTimer); },
    };
  },
};

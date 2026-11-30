import { api, h, shortDur, t } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

// ---------------------------------------------------------------- Slack: unread mentions and direct messages
// The agent polls Slack with the user's own token and keeps the last list; the widget reads it from /api/slack. The text
// comes only while a widget has "Show message text" on, and each widget shows it only with its own option on (the answer is
// shared). It is shown with textContent (h), so markup in it stays literal.

const ago = (ms) => (Date.now() - ms < 60_000 ? t('time.justNow') : t('time.ago', { dur: shortDur(Date.now() - ms) }));

W.slack = {
  needs: ['tick'],
  create(box, { o }) {
    let data = null, failed = false, lastKey = '';
    const load = () => api('/slack', 'GET', 5000).then((r) => { data = r; failed = false; }, () => { failed = true; });
    const render = () => {
      // the times are in minutes: draw again when the minute changes, not on every tick
      const key = JSON.stringify([data, failed, Math.floor(Date.now() / 60000)]);
      if (key === lastKey) return;
      lastKey = key;
      const title = h('div', 'w-title', t('w.slack.title'));
      if (!data) { box.replaceChildren(h('div', 'empty', t(failed ? 'w.unavailable' : 'w.loading'))); return; }
      if (!data.enabled) { box.replaceChildren(title, h('div', 'empty', t('w.slack.turnOn'))); return; }
      const s = data.snapshot || {};
      // no list yet: connecting, or the error that keeps it from loading (no token, a token Slack refused)
      if (!s.updated) { box.replaceChildren(title, h('div', 'empty', s.error || t('panel.connecting'))); return; }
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
        h('div', 'st-head', title, h('span', 'st-count', t('w.slack.unread', { count: (s.count || 0) + (s.capped ? '+' : '') }))),
        failed || s.error ? h('div', 'st-error', t('w.slack.stale', { age: ago(s.updated) })) : null,
        s.error ? h('div', 'st-error', s.error) : null,
        rows.length ? h('div', 'st-list', ...rows) : h('div', 'empty', t('w.slack.none')),
      ].filter(Boolean));
    };
    const tick = every(15000, async () => { await load(); render(); });
    return { update: () => { tick(); render(); } };
  },
};

import { API, PANEL_HEADERS, bridge, curPage, h, haptic, icon, pages, t, toast } from '../main.js';
import { W } from '../registry.js';

// ---------------------------------------------------------------- dictation
// Tap the microphone, speak, and the text is typed into the app in front on the PC. The phone's own speech recognizer
// (Android, through the app's bridge) turns speech into text; the agent types it, and only when this widget's own
// "Type the text on the computer" option is on. The microphone is open only while the button shows it, at most a
// minute, and never while the widget is out of sight. Nothing is stored.

// Each recognition session has an id from the bridge; its events go to the widget that started it, so one widget's
// session never ends or answers another's.
const sessions = new Map();
window.onAndroidSpeech = (kind, text, id) => { const handler = sessions.get(id); if (handler) handler(kind, text); };

const MAX_CHARS = 1000; // Dictation.MaxChars on the agent

const ERRORS = {
  '1': 'w.dictate.network', '2': 'w.dictate.network', '4': 'w.dictate.network', '13': 'w.dictate.network',
  '6': 'w.dictate.noMatch', '7': 'w.dictate.noMatch',
  '9': 'w.dictate.permission', permission: 'w.dictate.permission', 'permission-blocked': 'w.dictate.permissionBlocked',
  unavailable: 'w.dictate.unavailable', 'offline-unsupported': 'w.dictate.offlineUnsupported', 'offline-unavailable': 'w.dictate.network',
};

// The key row (the "Show a text field and keys" option): the names Dictation.Keys and Dictation.Mods take, nothing else.
// A modifier holds for the next key only. Two rows of six: the modifiers, Esc, Tab and Backspace, then the arrows and a
// wide Enter.
const KEYS = [['esc', 'Esc'], ['tab', 'Tab'], ['backspace', '⌫', 'w.dictate.backspace'],
  ['left', '←', 'w.dictate.left'], ['up', '↑', 'w.dictate.up'], ['down', '↓', 'w.dictate.down'], ['right', '→', 'w.dictate.right'],
  ['enter', '⏎', 'w.dictate.enter']];
const MODS = [['ctrl', 'Ctrl'], ['alt', 'Alt'], ['shift', 'Shift']];

W.dictate = {
  needs: ['tick'],
  create(box, { o, page, w }) {
    box.classList.add('dc');
    const wq = 'widget=' + encodeURIComponent(`${page.id}/${w.id}`);
    const mic = h('button', 'dc-mic', icon('mic'));
    mic.setAttribute('aria-label', t('w.dictate.tap'));
    const said = h('div', 'dc-text');
    const note = h('div', 'dc-note', t('w.dictate.tap'));

    let alive = true, session = 0;
    const can = !!(bridge && bridge.listen && bridge.canListen);
    const keyboard = o.keys === true;
    // requests go out one after another, so a Backspace tapped right after Send reaches the agent after the text
    let queue = Promise.resolve();
    const post = (query) => (queue = queue.then(() => request(query)));

    if (keyboard) {
      box.classList.add('keys');
      // a form, so the phone keyboard's own Enter (enterkeyhint "send") sends the field as the Send button does
      const form = h('form', 'dt-form');
      const field = h('input', 'dt-field');
      field.type = 'text';
      field.maxLength = MAX_CHARS;
      field.autocomplete = 'off';
      field.enterKeyHint = 'send';
      field.placeholder = t('w.dictate.field');
      field.setAttribute('aria-label', t('w.dictate.field'));
      const sendBtn = h('button', 'dt-send', t('w.dictate.send'));
      sendBtn.type = 'submit';
      // tapping Send leaves the focus (and the phone's keyboard) in the field, for the next line
      sendBtn.addEventListener('mousedown', (e) => e.preventDefault());
      let sending = false; // a second tap while the text is on its way would type it twice
      form.onsubmit = async (e) => {
        e.preventDefault();
        const text = field.value;
        if (sending || !text.trim()) return;
        haptic();
        sending = true;
        // a line changed while this one was on its way stays in the field
        try { if (await send(text)) { if (field.value === text) field.value = ''; said.textContent = ''; } } finally { sending = false; }
      };
      form.append(field, sendBtn);
      mic.type = 'button'; // in the form it would otherwise submit: a tap to dictate must not send the draft
      if (can) form.append(mic);
      note.textContent = ''; // the field and the microphone explain themselves; the note is for what happened

      const held = new Set();
      const mods = MODS.map(([name, label]) => {
        const b = h('button', 'dt-key mod', label);
        b.type = 'button';
        b.setAttribute('aria-pressed', 'false');
        b.onclick = () => {
          haptic();
          if (held.has(name)) held.delete(name); else held.add(name);
          b.classList.toggle('on', held.has(name));
          b.setAttribute('aria-pressed', String(held.has(name)));
        };
        return [name, b];
      });
      const release = () => { held.clear(); for (const [, b] of mods) { b.classList.remove('on'); b.setAttribute('aria-pressed', 'false'); } };
      const keys = KEYS.map(([name, label, aria]) => {
        const b = h('button', name === 'enter' ? 'dt-key wide' : 'dt-key', label);
        b.type = 'button';
        if (aria) b.setAttribute('aria-label', t(aria));
        b.onclick = () => {
          haptic();
          if (o.control !== true) { say('w.dictate.controlOff'); return; }
          // in the row's order, so "ctrl,shift" is the same combo whichever was tapped first
          const with_ = MODS.map(([m]) => m).filter((m) => held.has(m)).join(',');
          release();
          post(`key=${name}${with_ ? '&mods=' + with_ : ''}`).then((ok) => { if (ok && alive) say(''); });
        };
        return b;
      });
      const row = h('div', 'dt-keys', mods.map(([, b]) => b), keys);
      row.setAttribute('role', 'group');
      row.setAttribute('aria-label', t('w.dictate.keys'));
      box.append(form, said, note, row);
    } else box.append(mic, said, note);
    const visible = () => !document.body.classList.contains('night') && pages[curPage] === page && !box.closest('.stack-item:not(.active)');
    let watch = 0;
    const done = () => { sessions.delete(session); session = 0; mic.classList.remove('on'); clearInterval(watch); watch = 0; };
    // update() reaches only widgets near the shown page and stops at night, so a session watches by itself
    const guard = () => { if (session && !visible()) { bridge.cancelListening(session); done(); say('w.dictate.tap'); } };
    const say = (key) => { note.textContent = key ? t(key) : ''; };

    /** The text typed on the computer, true when it was. */
    async function send(text) {
      if (o.control !== true) { say('w.dictate.controlOff'); return false; }
      // in the query: the app's transport sends no request bodies. Nothing is cut short: a text the agent wouldn't take
      // whole (Dictation.MaxChars, its 16 KB request line) isn't sent at all
      const query = encodeURIComponent(text);
      if (text.length > MAX_CHARS || query.length > 12_000) { say('w.dictate.tooLong'); return false; }
      const ok = await post(`text=${query}`);
      if (ok && alive) say('w.dictate.sent');
      return ok;
    }

    async function request(query) {
      // the agent may take up to 25 s for the longest text (typing plus the queue); the app's transport waits 30 s
      const ctl = new AbortController();
      const timer = setTimeout(() => ctl.abort(), 30_000);
      try {
        const r = await fetch(`${API}/dictate?${wq}&${query}`, { method: 'POST', cache: 'no-store', signal: ctl.signal,
          headers: PANEL_HEADERS });
        if (!r.ok) {
          let error = 'HTTP ' + r.status;
          try { error = (await r.json()).error || error; } catch (_) {}
          throw new Error(error);
        }
        return true;
      } catch (e) {
        if (alive) { say(''); toast(e?.message || t('w.offline'), 'err'); }
        return false;
      } finally { clearTimeout(timer); }
    }

    function onSpeech(kind, text) {
      if (!alive) return;
      if (kind === 'ready') { said.textContent = ''; say('w.dictate.listening'); }
      else if (kind === 'partial') said.textContent = text;
      else if (kind === 'final') {
        done();
        said.textContent = text;
        if (text.trim()) send(text); else say('w.dictate.noMatch');
      } else if (kind === 'error') {
        done();
        say(text === 'cancelled' ? 'w.dictate.tap' : ERRORS[text] || 'w.dictate.noMatch');
      }
    }

    mic.onclick = () => {
      haptic();
      if (!can) { say('w.dictate.update'); return; }
      if (session) { bridge.stopListening(session); return; }
      if (!bridge.canListen()) { say('w.dictate.unavailable'); return; }
      // a session another widget runs is cancelled by the bridge, and that widget hears so through its own id
      session = bridge.listen(String(o.language || '').trim(), o.offline === true) || 0;
      if (!session) return;
      sessions.set(session, onSpeech);
      watch = setInterval(guard, 500);
      mic.classList.add('on');
      said.textContent = '';
      say('w.dictate.listening');
    };

    // with the text field the widget works without the speech recognizer: it just has no microphone then
    if (!can && !keyboard) say('w.dictate.update');
    else if (o.control !== true) say('w.dictate.controlOff');

    return {
      update() {
        // the microphone closes when the widget leaves the screen (another page or card, the night screen)
        guard();
      },
      destroy() {
        alive = false;
        if (session) bridge.cancelListening(session);
        done();
      },
    };
  },
};

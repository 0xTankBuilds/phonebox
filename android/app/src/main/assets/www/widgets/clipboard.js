// Clipboard history: the last texts copied on the computer (ClipboardHistory.cs). The agent records only while the
// widget's "Remember" option is on; a tap asks it to copy one back by id, naming this widget so that only its own
// options decide (paste or not). Outside the app it shows the agent's answer
// (the web demo has a mock) or an empty state.
import { api, h, haptic, toast, tp, shortDur } from '../main.js';
import { W } from '../registry.js';
import { every } from './helpers.js';

const call = async (path, method = 'GET') => {
  try { return await api(path, method, 4000); } catch (e) { return { error: e.status ? tp('The computer refused it') : tp('The computer did not answer') }; }
};

W.clipboard = {
  needs: ['tick'],
  create(box, { page, w, o }) {
    const wq = 'widget=' + encodeURIComponent(`${page.id}/${w.id}`);
    const clear = h('button', 'btn cb-clear', tp('Clear'));
    const list = h('div', 'cb-list');
    box.append(h('div', 'w-head', h('span', 's-label', o.title || tp('Clipboard')), clear), list);
    let sig = '';
    let ages = []; // [node, copied at]: refreshed on every poll, also when the list itself did not change
    const showAges = () => { for (const [node, at] of ages) node.textContent = shortDur(Date.now() - at); };
    const empty = (text) => list.replaceChildren(h('div', 'empty', text));
    let asked = 0; // a reply to an older request never replaces a newer one (a poll from before Clear would bring its items back)
    const load = async () => {
      const mine = ++asked;
      const d = await call('/clipboard');
      if (mine !== asked) return;
      const key = JSON.stringify(d);
      if (key === sig) return showAges();
      sig = key;
      ages = [];
      if (d.error) return empty(d.error);
      if (d.windows === false) return empty(tp('Clipboard history works on Windows'));
      if (!d.recording) return empty(tp('Turn on "Remember what is copied" in the widget\'s settings'));
      if (!d.items?.length) return empty(tp('Copy some text on the computer'));
      list.replaceChildren(...d.items.map((it) => {
        const age = h('small', null, shortDur(Date.now() - it.at));
        ages.push([age, it.at]);
        const row = h('button', 'cb-row', h('span', 'cb-text', it.text.replace(/\s+/g, ' ')), age);
        row.type = 'button';
        row.addEventListener('click', async () => {
          haptic();
          const r = await call(`/clipboard/${it.id}?${wq}`, 'POST');
          toast(r.error || (o.paste ? tp('Pasted') : tp('Copied on the computer')), r.error ? 'err' : undefined);
        });
        return row;
      }));
    };
    clear.addEventListener('click', async () => { haptic(); await call('/clipboard/clear', 'POST'); sig = ''; load(); });
    const tick = every(2000, load);
    return { update: tick };
  },
};

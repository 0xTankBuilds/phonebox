const SnoozeMs = 15 * 60_000;
const AutoDismissMs = 3000;
const StorageKey = 'batteryReminder';

export function batteryReminder({ store, t, canPresent = () => true }) {
  const status = document.getElementById('batteryReminderStatus');
  let state = store.get(StorageKey, {}) || {};
  let card = null;
  let dismissTimer = null;
  const save = (patch) => {
    state = { ...state, ...patch };
    store.set(StorageKey, state);
  };
  const cancelDismiss = () => {
    if (dismissTimer !== null) clearTimeout(dismissTimer);
    dismissTimer = null;
  };
  const hide = () => {
    cancelDismiss();
    if (card) {
      card.remove();
      status.textContent = '';
    }
    card = null;
  };

  return (charge, route, battery) => {
    if (charge?.reminders !== true || charge.enabled === true) {
      if (Object.keys(state).length) {
        state = {};
        store.set(StorageKey, state);
      }
      hide();
      return;
    }
    if (!battery || typeof battery.plugged !== 'boolean' ||
        !Number.isFinite(battery.level) || battery.level < 0 || battery.level > 100) {
      hide();
      return;
    }

    if (battery.plugged) {
      if (route === 'usb' && (!state.usb || state.unplugged))
        save({ usb: true, unplugged: false, muted: false });
      // Recharging outside USB after an unplug ends the session, even offline.
      if (route !== 'usb' && state.usb && state.unplugged)
        save({ usb: false, unplugged: false });
    } else if (state.usb && !state.unplugged) {
      save({ unplugged: true });
    }
    // A route change can hide the card, but only the observed cable state drives the threshold event.
    const action = state.usb ? (battery.plugged ? 'unplug' : 'plug') : null;
    const reached = action === 'unplug' ? battery.level >= charge.max : battery.level <= charge.min;
    const now = Date.now();
    const limitsChanged = state.min !== charge.min || state.max !== charge.max;
    const snoozeEnded = state.snoozeUntil > 0 && now >= state.snoozeUntil;
    // Keep the prompt stable if the reading fluctuates while the cable is in the same state.
    const sameEvent = action !== null && state.kind === action && !limitsChanged && !snoozeEnded;
    const kind = reached || sameEvent ? action : null;
    if (kind !== (state.kind ?? null) || limitsChanged) {
      save({ kind, min: charge.min, max: charge.max, snoozeUntil: 0, dismissed: false });
      hide();
    } else if (snoozeEnded) {
      save({ snoozeUntil: 0 });
    }
    if (!kind || state.muted || state.dismissed || now < (state.snoozeUntil || 0) ||
        (battery.plugged && route !== 'usb') || !canPresent()) {
      hide();
      return;
    }

    const message = t('battery.reminder.' + kind) + ' · ' + battery.level + '%';
    if (!card) {
      card = document.createElement('section');
      card.className = 'battery-reminder';
      card.setAttribute('aria-label', t('s.battery.title'));
      card.append(document.createElement('strong'));
      const actions = document.createElement('div');
      const button = (key, action) => {
        const el = document.createElement('button');
        el.type = 'button';
        el.dataset.label = key;
        el.onclick = action;
        actions.append(el);
      };
      button('battery.reminder.snooze', () => { save({ snoozeUntil: Date.now() + SnoozeMs }); hide(); });
      button('battery.reminder.mute', () => { save({ muted: true }); hide(); });
      card.append(actions);
      document.body.append(card);
      status.textContent = message;
    }
    if (charge.reminderAutoDismiss !== true) {
      cancelDismiss();
    } else if (dismissTimer === null) {
      const shown = card;
      dismissTimer = setTimeout(() => {
        if (card !== shown) return;
        if (!canPresent()) { hide(); return; }
        save({ dismissed: true });
        hide();
      }, AutoDismissMs);
    }
    const title = card.querySelector('strong');
    if (title.textContent !== message) title.textContent = message;
    for (const button of card.querySelectorAll('button')) {
      const label = t(button.dataset.label);
      if (button.textContent !== label) button.textContent = label;
    }
  };
}

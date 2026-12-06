import { W } from '../registry.js';
import { printerWidget } from './klipper.js';

// ---------------------------------------------------------------- OctoPrint printers (OctoPi…): progress and time left
// The agent polls each OctoPrint server's REST API (Settings › General › OctoPrint printers) only while this widget shows
// it, and turns its answers into the Klipper widget's shape, so the card is the Klipper printer's. The widget reads
// /api/octoprint: the printers' names, the connections' states and the print state, never an address or a key.

const ERR = (kind) => (['auth', 'notOctoPrint'].includes(kind) ? 'w.octoprint.err.' + kind
  : 'w.klipper.err.' + (['dns', 'refused', 'timeout'].includes(kind) ? 'network' : kind === 'notLocal' ? kind : 'other'));

W.octoprint = printerWidget('/octoprint', { turnOn: 'w.octoprint.turnOn', err: ERR, labels: { disconnected: 'w.octoprint.disconnected' } });

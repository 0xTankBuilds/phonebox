const { test, expect } = require('@playwright/test');
const fs = require('fs');
const path = require('path');
const vm = require('vm');

const shim = fs.readFileSync(
  path.resolve(__dirname, '../../ios/PhoneBox/PhoneBox/Resources/PanelShim.js'),
  'utf8'
);

function panelBridge() {
  const requests = [];
  const replies = [];
  const window = {
    __phoneboxIOS: true,
    __phoneboxBridgeKey: 'test-key',
    __phoneboxKey: 'test-key',
    __phoneboxBridgeState: { pcs: [], version: 'test', is24Hour: true },
    location: { href: 'phonebox://localhost/www/index.html', protocol: 'phonebox:', host: 'localhost' },
    fetch: async () => ({ ok: true }),
    webkit: {
      messageHandlers: {
        phoneboxProxy: {
          postMessage(message) {
            requests.push(message);
            return new Promise((resolve) => replies.push(() => resolve({
              status: 200, statusText: 'OK', headers: {}, body: '',
            })));
          },
        },
        phoneboxNative: { postMessage: async () => ({ ok: true }) },
      },
    },
  };
  window.window = window;
  const context = {
    window, URL, Request, Headers, Response, DOMException, TextEncoder, btoa, atob,
    Uint8Array, ArrayBuffer, Promise, Number, JSON, String, Object, TypeError,
  };
  vm.runInNewContext(shim, context);
  return { window, requests, replies };
}

async function drainReplies(replies) {
  for (;;) {
    await new Promise((resolve) => setImmediate(resolve));
    if (replies.length) {
      replies.shift()();
      continue;
    }
    await new Promise((resolve) => setImmediate(resolve));
    if (!replies.length) return;
  }
}

function payloads(requests) {
  return requests.map((request) => JSON.parse(Buffer.from(request.body, 'base64').toString()));
}

test('iOS trackpad bridge splits accumulated movement at the agent limits', async () => {
  const { window, requests, replies } = panelBridge();
  window.Android.trackpad('test-key', 'move', 400, -300, 0);
  window.Android.trackpad('test-key', 'move', 400, -300, 0);
  window.Android.trackpad('test-key', 'move', 400, -300, 0);

  await drainReplies(replies);

  const messages = payloads(requests);
  expect(messages.every(({ dx, dy }) => Math.abs(dx) <= 500 && Math.abs(dy) <= 500)).toBe(true);
  expect(messages.reduce((sum, { dx }) => sum + dx, 0)).toBe(1200);
  expect(messages.reduce((sum, { dy }) => sum + dy, 0)).toBe(-900);
});

test('iOS trackpad bridge splits accumulated scrolling at the agent limits', async () => {
  const { window, requests, replies } = panelBridge();
  window.Android.trackpad('test-key', 'scroll', 0, 0, 0);
  window.Android.trackpad('test-key', 'scroll', 700, -700, 700);
  window.Android.trackpad('test-key', 'scroll', 700, -700, 700);

  await drainReplies(replies);

  const messages = payloads(requests);
  expect(messages.every(({ dx, dy, delta }) =>
    Math.abs(dx) <= 1000 && Math.abs(dy) <= 1000 && Math.abs(delta) <= 1000)).toBe(true);
  expect(messages.reduce((sum, { dx }) => sum + dx, 0)).toBe(1400);
  expect(messages.reduce((sum, { dy }) => sum + dy, 0)).toBe(-1400);
  expect(messages.reduce((sum, { delta }) => sum + delta, 0)).toBe(1400);
});

test('iOS trackpad bridge bounds horizontal scroll messages', async () => {
  const { window, requests, replies } = panelBridge();
  window.Android.trackpad('test-key', 'hscroll', 0, 0, 0);
  window.Android.trackpad('test-key', 'hscroll', 700, 0, 700);
  window.Android.trackpad('test-key', 'hscroll', 700, 0, 700);

  await drainReplies(replies);

  const messages = payloads(requests);
  expect(messages.every(({ dx, delta }) => Math.abs(dx) <= 1000 && Math.abs(delta) <= 1000)).toBe(true);
  expect(messages.reduce((sum, { dx }) => sum + dx, 0)).toBe(1400);
  expect(messages.reduce((sum, { delta }) => sum + delta, 0)).toBe(1400);
});

test('iOS trackpad bridge bounds work for pathological samples', async () => {
  const { window, requests, replies } = panelBridge();
  window.Android.trackpad('test-key', 'move', 1e100, -1e100, 0);

  await drainReplies(replies);

  const messages = payloads(requests);
  expect(messages).toHaveLength(20);
  expect(messages.every(({ dx, dy }) => Math.abs(dx) <= 500 && Math.abs(dy) <= 500)).toBe(true);
  expect(messages.reduce((sum, { dx }) => sum + dx, 0)).toBe(10000);
  expect(messages.reduce((sum, { dy }) => sum + dy, 0)).toBe(-10000);
});

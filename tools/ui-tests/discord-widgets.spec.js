const { test, expect } = require('@playwright/test');

// Discord quick view (discord-chat) and Discord ping ticker (discord-pings).
const bar = (id, x, y, w, h, options = {}) => ({ id, type: 'discord-bar', x, y, w, h, options: { control: true, ...options } });
const chat = (id, x, y, w, h, options = {}) => ({ id, type: 'discord-chat', x, y, w, h, options });
const pings = (id, x, y, w, h, options = {}) => ({ id, type: 'discord-pings', x, y, w, h, options });
const note = (id, x, y, w, h) => ({ id, type: 'note', x, y, w, h, options: { text: id } });

async function show(page, widgets, { discord = { chat: true }, display = {}, more = [] } = {}) {
  await page.goto('/panel/');
  await page.evaluate(({ pages, discord, display }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, rules: [], shortcuts: [], discord, display, pages }));
  }, { pages: [{ id: 'home', title: 'Home', enabled: true, widgets }, ...more], discord, display });
  await page.reload();
}

const area = (page, id) => page.locator(`.w-note:has-text("${id}")`).evaluate((el) => el.closest('.w').style.gridArea);

// Install a persistent fetch mock before demo.js loads so timestamps stay fixed across page.reload().
async function mockDiscordAcrossReloads(page, { discord, chat: chatPayload }) {
  await page.addInitScript(({ discord, chatPayload }) => {
    let inner = window.fetch;
    Object.defineProperty(window, 'fetch', {
      configurable: true,
      get: () => {
        const fallback = inner;
        return (input, init) => {
          const url = typeof input === 'string' ? input : input.url;
          if (discord && url.endsWith('/api/discord')) {
            return Promise.resolve(new Response(JSON.stringify(discord), { status: 200, headers: { 'Content-Type': 'application/json' } }));
          }
          if (chatPayload && url.includes('/api/discord/chat') && !url.includes('/choose') && !url.includes('/open')) {
            return Promise.resolve(new Response(JSON.stringify(chatPayload), { status: 200, headers: { 'Content-Type': 'application/json' } }));
          }
          return fallback(input, init);
        };
      },
      set: (v) => { inner = v; },
    });
  }, { discord, chatPayload });
}

test('Discord quick view follows the chosen channel without a picker, peeks without clearing chatUnread, and gates Open in Discord', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await show(page, [chat('c', 0, 0, 6, 4, { control: true }), note('side', 6, 0, 6, 4)]);
  const box = page.locator('.w-discord-chat');
  await expect(box.locator('.dcq-msg').first()).toContainText('hi from the call');
  await expect(box.locator('.dcq-open')).toBeVisible();
  // Read-only glance view: no channel picker button inside quick view
  await expect(box.locator('.dcq-pick')).toHaveCount(0);

  // Peeking did not clear chatUnread on the agent/demo
  const unreadBefore = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    return (await (await fetch(m.API + '/discord')).json()).chatUnread;
  });
  expect(unreadBefore).toBe(true);

  // Choosing a channel via the Discord widget updates quick view on its next poll
  await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    await fetch(m.API + '/discord/chat/choose?channel=t1', { method: 'POST' });
  });
  await expect(box.locator('.dcq-msg').first()).toContainText('in 5 min', { timeout: 8000 });
  await expect(box.locator('.dcq-msg').nth(1)).toContainText('are you joining?');

  // Open in Discord works, while voice actions stay refused
  const res = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const post = async (p) => (await fetch(m.API + p, { method: 'POST' })).status;
    return { open: await post('/discord/chat/open'), mute: await post('/discord/mute') };
  });
  expect(res).toEqual({ open: 200, mute: 400 });

  // Mark read dims messages instead of hiding them, and writes per-widget state to localStorage
  await box.locator('.dcq-clear').click();
  await expect(box.locator('.dcq-msg.read')).toHaveCount(2);
  await expect(box.locator('.dcq-clear')).toHaveCount(0);
  const stored = await page.evaluate(() => JSON.parse(localStorage.getItem('dc-chat-clear:home:c') || 'null'));
  expect(stored && stored.t1).toBeGreaterThan(0);
  expect(errors).toEqual([]);
});

test('Discord quick view persists dimmed read state across reload', async ({ page }) => {
  const fixedTs = Date.now() - 120_000;
  await mockDiscordAcrossReloads(page, {
    discord: {
      enabled: true, share: false, shareState: false, chat: true, chatUnread: true,
      control: false, joinControl: false, widgetControl: false, chatControl: false,
      snapshot: { connected: true, error: null, user: 'demo', muted: false, deafened: false, channelId: 'c1', channelName: 'Game night', channelKind: 'voice', members: [], channels: [], notifications: [] },
    },
    chat: {
      enabled: true, ready: true, picker: false, voice: false, callName: 'Game night',
      channel: { id: 't1', name: 'general', guild: 'Friends', voice: false },
      messages: [
        { id: 'm1', author: 'Ada', authorId: '2', avatar: null, color: null, bot: false, text: 'are you joining?', ts: fixedTs - 60_000, attachments: 0, embed: null, self: false, mention: false },
        { id: 'm2', author: 'Linus', authorId: '3', avatar: null, color: null, bot: false, text: 'in 5 min', ts: fixedTs, attachments: 0, embed: null, self: false, mention: false },
      ],
      servers: [], channels: null,
    },
  });
  await show(page, [chat('qv1', 0, 0, 6, 4)]);
  const box = page.locator('.w-discord-chat');
  await expect(box.locator('.dcq-msg')).toHaveCount(2);
  await box.locator('.dcq-clear').click();
  await expect(box.locator('.dcq-msg.read')).toHaveCount(2);

  await page.reload();
  await expect(box.locator('.dcq-msg.read')).toHaveCount(2, { timeout: 6000 });
  await expect(box.locator('.dcq-clear')).toHaveCount(0);
});

test('Discord quick view hides Open in Discord when Control is off and shows empty state when chat is off', async ({ page }) => {
  await show(page, [chat('c', 0, 0, 6, 4, { control: false })], { discord: { chat: true } });
  const box = page.locator('.w-discord-chat');
  await expect(box.locator('.dcq-msg').first()).toBeVisible();
  await expect(box.locator('.dcq-open')).toHaveCount(0);

  await show(page, [chat('c', 0, 0, 6, 4)], { discord: { chat: false } });
  await expect(box.locator('.empty')).toContainText('Settings');
});

test('Discord quick view uses self flag for nicknamed own messages, whole-word mentions, and localized relative time', async ({ page }) => {
  await show(page, [chat('c', 0, 0, 6, 4, { control: false })], { display: { language: 'de' } });
  const box = page.locator('.w-discord-chat');
  await expect(box.locator('.dcq-msg').first()).toBeVisible();

  await page.evaluate(() => {
    const base = Date.now() - 180_000;
    let stage = 0;
    const orig = window.fetch;
    window.fetch = async (input, init) => {
      const url = typeof input === 'string' ? input : input.url;
      if (url.endsWith('/api/discord')) {
        return new Response(JSON.stringify({
          enabled: true, share: false, shareState: false, chat: true, chatUnread: true,
          control: false, joinControl: false, widgetControl: false, chatControl: false,
          snapshot: { connected: true, error: null, user: 'al', muted: false, deafened: false, channelId: 'c99', channelName: 'Call', channelKind: 'voice', members: [], channels: [], notifications: [] },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/discord/chat')) {
        const msgs = stage === 0
          ? [{ id: 'm1', author: 'Ada', authorId: '2', avatar: null, color: null, bot: false, text: 'hello @alan', ts: base, attachments: 0, embed: null, self: false, mention: false }]
          : stage === 1
            ? [
                { id: 'm1', author: 'Ada', authorId: '2', avatar: null, color: null, bot: false, text: 'hello @alan', ts: base, attachments: 0, embed: null, self: false, mention: false },
                // Own message with server nickname different from global name "al"
                { id: 'm2', author: 'ServerNick', authorId: '1', avatar: null, color: null, bot: false, text: 'my reply', ts: base + 5000, attachments: 0, embed: null, self: true, mention: false },
              ]
            : [
                { id: 'm1', author: 'Ada', authorId: '2', avatar: null, color: null, bot: false, text: 'hello @alan', ts: base, attachments: 0, embed: null, self: false, mention: false },
                { id: 'm2', author: 'ServerNick', authorId: '1', avatar: null, color: null, bot: false, text: 'my reply', ts: base + 5000, attachments: 0, embed: null, self: true, mention: false },
                { id: 'm3', author: 'Linus', authorId: '3', avatar: null, color: null, bot: false, text: 'hey @al!', ts: base + 10_000, attachments: 0, embed: null, self: false, mention: false },
              ];
        return new Response(JSON.stringify({
          enabled: true, ready: true, picker: false, voice: true, callName: 'Call',
          channel: { id: 'c99', name: 'Call', guild: 'Friends', voice: true },
          messages: msgs, servers: [], channels: null,
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return orig(input, init);
    };
    window.__setStage = (n) => { stage = n; };
  });

  // @al does NOT match @alan, initial history is not unread, and relative time uses German locale ("vor ... Min")
  await expect(box.locator('.dcq-msg').first()).toContainText('hello @alan', { timeout: 8000 });
  await expect(box.locator('.dcq-msg.mention')).toHaveCount(0);
  await expect(box.locator('.dcq-pill')).toHaveCount(0);
  await expect(box.locator('.dcq-time').first()).toContainText('vor');

  // Own message with server nickname does not trigger unread badge
  await page.evaluate(() => window.__setStage(1));
  await expect(box.locator('.dcq-msg').first()).toContainText('my reply', { timeout: 8000 });
  await expect(box.locator('.dcq-pill')).toHaveCount(0);

  // Whole-word @al mention highlights and triggers unread
  await page.evaluate(() => window.__setStage(2));
  await expect(box.locator('.dcq-msg').first()).toContainText('hey @al!', { timeout: 8000 });
  await expect(box.locator('.dcq-msg.mention')).toHaveCount(1);
  await expect(box).toHaveClass(/\bdcq-mention\b/);
  await expect(box.locator('.dcq-pill')).toContainText('1');
});

test('Discord ping ticker hides message text by default, shows text when opted in, and waits for grace before auto-hiding', async ({ page }) => {
  const errors = []; page.on('pageerror', (e) => errors.push(String(e)));
  await show(page, [pings('p', 0, 0, 12, 1, { autoHide: false }), note('below', 0, 1, 12, 5)]);
  const box = page.locator('.w-discord-pings');
  await expect(box.locator('.dcp-who')).toHaveText('Ada');
  // Message text is off by default: only author and channel show
  await expect(box.locator('.dcp-msg')).toHaveCount(0);
  await expect(box.locator('.dcp-idx')).toHaveText('1/2');

  // Cycle to the mention notification (channel visible, text still hidden)
  await box.locator('.dcp-btn:not(.dcp-clear)').click();
  await expect(box.locator('.dcp-who')).toHaveText('Linus');
  await expect(box.locator('.dcp-where')).toHaveText('#general');
  await expect(box.locator('.dcp-msg')).toHaveCount(0);
  await expect(box).toHaveClass(/\bdcp-mention\b/);

  // Clear switches to quiet state
  await box.locator('.dcp-clear').click();
  await expect(box.locator('.dcp-quiet')).toBeVisible();
  expect(await area(page, 'below')).toBe('2 / 1 / span 5 / span 12');

  // With text: true, message text is shown
  await show(page, [pings('p', 0, 0, 12, 1, { autoHide: false, text: true }), note('below', 0, 1, 12, 5)]);
  await expect(box.locator('.dcp-msg')).toContainText('are you joining?');

  // With autoHide on, clearing waits for the 3 s grace period before hiding and reflowing
  await show(page, [pings('p', 0, 0, 12, 1, { autoHide: true }), note('below', 0, 1, 12, 5)]);
  await expect(box.locator('.dcp-who')).toHaveText('Ada');
  await box.locator('.dcp-clear').click();
  await page.waitForTimeout(1000);
  await expect(box).toBeVisible();
  await expect(box.locator('.dcp-quiet')).toBeVisible();
  await expect(box).toBeHidden({ timeout: 5000 });
  expect(await area(page, 'below')).toBe('1 / 1 / span 6 / span 12');
  expect(errors).toEqual([]);
});

test('Discord ping ticker persists clear state across reload for both visible and autoHide bars', async ({ page }) => {
  const fixedTs = Date.now() - 90_000;
  await mockDiscordAcrossReloads(page, {
    discord: {
      enabled: true, share: false, shareState: false, chat: false, chatUnread: false,
      control: false, joinControl: false, widgetControl: false, chatControl: false,
      snapshot: {
        connected: true, error: null, user: 'demo', muted: false, deafened: false,
        channelId: null, channelName: null, channelKind: null, members: [], channels: [],
        notifications: [{ ts: fixedTs, title: 'Ada', body: '' }],
      },
    },
  });

  await show(page, [pings('p1', 0, 0, 12, 1, { autoHide: false }), note('below', 0, 1, 12, 5)]);
  const box = page.locator('.w-discord-pings');
  await expect(box.locator('.dcp-who')).toHaveText('Ada');
  await box.locator('.dcp-clear').click();
  await expect(box.locator('.dcp-quiet')).toBeVisible();
  await page.reload();
  await expect(box.locator('.dcp-quiet')).toBeVisible({ timeout: 5000 });

  // Auto-hidden bar stays hidden after reload without reappearing
  await show(page, [pings('p2', 0, 0, 12, 1, { autoHide: true }), note('below', 0, 1, 12, 5)]);
  await expect(box.locator('.dcp-who')).toHaveText('Ada');
  await box.locator('.dcp-clear').click();
  await expect(box).toBeHidden({ timeout: 6000 });
  await page.reload();
  await page.waitForTimeout(600);
  await expect(box).toBeHidden();
  expect(await area(page, 'below')).toBe('1 / 1 / span 6 / span 12');
});

test('clear state is isolated per page when two pages reuse the same widget ID', async ({ page }) => {
  const fixedTs = Date.now() - 90_000;
  await mockDiscordAcrossReloads(page, {
    discord: {
      enabled: true, share: false, shareState: false, chat: false, chatUnread: false,
      control: false, joinControl: false, widgetControl: false, chatControl: false,
      snapshot: {
        connected: true, error: null, user: 'demo', muted: false, deafened: false,
        channelId: null, channelName: null, channelKind: null, members: [], channels: [],
        notifications: [{ ts: fixedTs, title: 'Ada', body: '' }],
      },
    },
  });
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [], discord: { chat: false },
      pages: [
        { id: 'page-a', title: 'Page A', enabled: true, widgets: [{ id: 'discord-pings', type: 'discord-pings', x: 0, y: 0, w: 12, h: 1, options: { autoHide: false } }] },
        { id: 'page-b', title: 'Page B', enabled: true, widgets: [{ id: 'discord-pings', type: 'discord-pings', x: 0, y: 0, w: 12, h: 1, options: { autoHide: false } }] },
      ],
    }));
  });
  await page.reload();

  const first = page.locator('.page').nth(0).locator('.w-discord-pings');
  const second = page.locator('.page').nth(1).locator('.w-discord-pings');
  await expect(first.locator('.dcp-who')).toHaveText('Ada');
  await first.locator('.dcp-clear').click();
  await expect(first.locator('.dcp-quiet')).toBeVisible();

  await page.reload();
  await expect(first.locator('.dcp-quiet')).toBeVisible({ timeout: 5000 });
  await page.evaluate(async () => (await import('/panel/main.js')).goPage(1, true));
  await expect(second.locator('.dcp-who')).toHaveText('Ada', { timeout: 5000 });
});

test('Discord ping ticker drops stale pings, uses localized DM badge, ignores non-word @, and keeps text visible with long names', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await show(page, [pings('p', 0, 0, 12, 1, { autoHide: false, text: true })], { display: { language: 'de' } });
  const box = page.locator('.w-discord-pings');
  await expect(box.locator('.dcp-who')).toBeVisible();

  await page.evaluate(() => {
    const now = Date.now();
    const base = now - 120_000;
    let stage = 0;
    const orig = window.fetch;
    window.fetch = async (input, init) => {
      const url = typeof input === 'string' ? input : input.url;
      if (url.endsWith('/api/discord')) {
        const notifications = stage === 0
          ? [
              // Email address and @alan should NOT mark this DM as a mention for user "al"
              { ts: base, title: 'Ada', body: 'email foo@al.com or ask @alan' },
              // Stale ping (> 4 hours old) should be dropped
              { ts: now - 5 * 3600_000, title: 'OldUser', body: 'ancient ping' },
            ]
          : stage === 1
            ? [{ ts: base + 5000, title: 'VeryLongDiscordDisplayNameExample (#very-long-release-channel-name, VeryLongServerName)', body: '@al ping body stays visible' }]
            : [{ ts: base + 10_000, title: 'Grace', body: 'newer ping after clear' }];
        return new Response(JSON.stringify({
          enabled: true, share: false, shareState: false, chat: false, chatUnread: false,
          control: false, joinControl: false, widgetControl: false, chatControl: false,
          snapshot: { connected: true, error: null, user: 'al', muted: false, deafened: false, channelId: null, channelName: null, channelKind: null, members: [], channels: [], notifications },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return orig(input, init);
    };
    window.__setPingStage = (n) => { stage = n; };
  });

  // Only 1 active item (5h-old ping dropped), German DM badge ("DN 1"), and NOT flagged as mention
  await expect(box.locator('.dcp-msg')).toContainText('foo@al.com', { timeout: 5000 });
  await expect(box).toHaveClass(/\bdcp-dm\b/);
  await expect(box.locator('.dcp-badge')).toContainText('DN 1');
  await expect(box.locator('.dcp-idx')).toHaveCount(0);

  // Long author/channel names still leave room for message text when text is enabled
  await page.evaluate(() => window.__setPingStage(1));
  await expect(box.locator('.dcp-msg')).toContainText('ping body stays visible', { timeout: 5000 });
  await expect(box).toHaveClass(/\bdcp-mention\b/);
  const msgBox = await box.locator('.dcp-msg').boundingBox();
  expect(msgBox.width).toBeGreaterThan(40);

  // Clear uses agent receipt timestamps, so a newer ping still behind phone clock still appears
  await box.locator('.dcp-clear').click();
  await expect(box.locator('.dcp-quiet')).toBeVisible();
  await page.evaluate(() => window.__setPingStage(2));
  await expect(box.locator('.dcp-msg')).toContainText('newer ping after clear', { timeout: 5000 });
});

test('Discord current-channel bar hides its chat button when only Discord quick view is configured', async ({ page }) => {
  await show(page, [bar('b', 0, 0, 12, 1), chat('c', 0, 1, 6, 4)], { discord: { chat: true } });
  const barBox = page.locator('.w-discord-bar');
  await expect(barBox.locator('.dcb-name')).toHaveText('Game night');
  await expect(page.locator('.w-discord-chat .dcq-msg').first()).toContainText('hi from the call');
  await expect(barBox.locator('.dcb-btn.chat')).toHaveCount(0);
  const flags = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const r = await (await fetch(m.API + '/discord')).json();
    return { chat: r.chat, chatTab: r.chatTab };
  });
  expect(flags).toEqual({ chat: true, chatTab: false });

  // Once a Discord widget is present on an enabled page, the bar shows its chat button.
  await show(page, [bar('b', 0, 0, 12, 1), chat('c', 0, 1, 6, 4)], {
    discord: { chat: true },
    more: [{ id: 'dc', title: 'Discord', enabled: true, widgets: [{ id: 'd', type: 'discord', x: 0, y: 0, w: 12, h: 6, options: {} }] }],
  });
  await expect(barBox.locator('.dcb-btn.chat')).toBeVisible();
});

test('Discord ping ticker hides non-empty notification bodies when text is off', async ({ page }) => {
  const fixedTs = Date.now() - 60_000;
  await mockDiscordAcrossReloads(page, {
    discord: {
      enabled: true, share: false, shareState: false, chat: false, chatTab: false, chatUnread: false,
      control: false, joinControl: false, widgetControl: false, chatControl: false,
      snapshot: {
        connected: true, error: null, user: 'demo', muted: false, deafened: false,
        channelId: null, channelName: null, channelKind: null, members: [], channels: [],
        notifications: [
          { ts: fixedTs, title: 'Ada', body: 'secret DM body' },
          { ts: fixedTs - 30_000, title: 'Linus (#general, Friends)', body: '@demo secret mention body' },
        ],
      },
    },
  });

  await show(page, [pings('p', 0, 0, 12, 1, { autoHide: false })]);
  const box = page.locator('.w-discord-pings');
  await expect(box.locator('.dcp-who')).toHaveText('Ada');
  await expect(box.locator('.dcp-msg')).toHaveCount(0);
  await expect(box).not.toContainText('secret DM body');

  await box.locator('.dcp-btn:not(.dcp-clear)').click();
  await expect(box.locator('.dcp-who')).toHaveText('Linus');
  await expect(box.locator('.dcp-where')).toHaveText('#general');
  await expect(box.locator('.dcp-msg')).toHaveCount(0);
  await expect(box).not.toContainText('secret mention body');
});

test('both widgets stay within their bounds at compact sizes', async ({ page }) => {
  await page.setViewportSize({ width: 780, height: 360 });
  await show(page, [chat('c', 0, 0, 3, 2), pings('p', 0, 2, 4, 1)]);
  for (const sel of ['.w-discord-chat', '.w-discord-pings']) {
    const w = page.locator(sel);
    await expect(w).toBeVisible();
    const box = await w.boundingBox();
    const overflow = await w.evaluate((el) => el.scrollWidth > el.clientWidth + 1);
    expect(overflow, `${sel} horizontal overflow`).toBe(false);
    expect(box.width).toBeGreaterThan(100);
  }
});

const { test, expect } = require('@playwright/test');

async function show(page, type, options = {}, { w = 12, h = 6, x = 0, y = 0, widgets = [] } = {}) {
  await page.goto('/panel/style.css');
  await page.evaluate(({ type, options, w, h, x, y, widgets }) => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'control', type, x, y, w, h, options }, ...widgets] }] }));
  }, { type, options, w, h, x, y, widgets });
  await page.goto('/panel/');
  await expect(page.locator('body')).not.toHaveClass(/night/);
}

async function verticalSliderCenters(page, slider) {
  const image = (await slider.screenshot()).toString('base64');
  return page.evaluate(async base64 => {
    const img = new Image();
    img.src = 'data:image/png;base64,' + base64;
    await img.decode();
    const canvas = document.createElement('canvas');
    canvas.width = img.naturalWidth;
    canvas.height = img.naturalHeight;
    const context = canvas.getContext('2d');
    context.drawImage(img, 0, 0);
    const pixels = context.getImageData(0, 0, canvas.width, canvas.height).data;
    const trackCenters = [], thumbCenters = [];
    for (let y = 0; y < canvas.height; y++) {
      const xs = [];
      for (let x = 0; x < canvas.width; x++) {
        const i = (y * canvas.width + x) * 4;
        if (pixels[i] > 210 && pixels[i + 1] > 210 && pixels[i + 2] > 210) xs.push(x);
      }
      if (!xs.length) continue;
      const width = xs[xs.length - 1] - xs[0] + 1;
      const center = (xs[0] + xs[xs.length - 1]) / 2;
      if (width >= 4 && width <= 10) trackCenters.push(center);
      if (width >= 12 && width <= 20) thumbCenters.push(center);
    }
    const average = values => values.reduce((sum, value) => sum + value, 0) / values.length;
    return { track: average(trackCenters), thumb: average(thumbCenters) };
  }, image);
}

test('application mixer changes only the chosen session and reports its actual state', async ({ page }) => {
  await show(page, 'audio-mixer');
  const spotify = page.getByRole('slider', { name: 'Spotify volume', exact: true });
  const browser = page.getByRole('slider', { name: 'Browser volume', exact: true });
  await expect(spotify).toHaveValue('65');
  await spotify.focus(); await spotify.press('ArrowLeft');
  await expect(spotify).toHaveValue('64'); await expect(browser).toHaveValue('30');
  await expect.poll(() => page.evaluate(async () => (await (await fetch('/agent/api/controls/state')).json()).audio.sessions.find(s => s.id === 'spotify').volume)).toBe(64);
  const mute = page.getByRole('button', { name: 'Mute Spotify', exact: true });
  await expect(mute.locator('svg')).toHaveCount(1);
  await mute.click();
  await expect(page.getByRole('button', { name: 'Unmute Spotify', exact: true })).toHaveAttribute('aria-pressed', 'true');
});

for (const layout of ['classic', 'big']) {
  test(`microphone ${layout} layout mutes and changes gain from the keyboard`, async ({ page }) => {
    const options = layout === 'big' ? { layout } : {};
    await show(page, 'microphone', options, { w: 2, h: 3 });
    const widget = page.locator('.control-deck');
    const slider = page.getByRole('slider', { name: 'Desk microphone volume', exact: true });
    const mute = page.getByRole('button', { name: 'Unmute Desk microphone', exact: true });
    await expect(slider).toHaveValue('75');
    await expect(mute).toHaveAttribute('aria-pressed', 'true');

    if (layout === 'big') {
      await expect(widget).toHaveClass(/deck-mic-big/);
      await expect(widget.locator('.deck-channel')).toHaveCount(0);
      await expect(slider).toHaveClass(/deck-mic-big-slider/);
      expect(await slider.evaluate(el => getComputedStyle(el).writingMode)).toBe('vertical-lr');
      expect(await widget.locator('.deck-mic-big-fader').evaluate(el => el.children[1].tagName)).toBe('OUTPUT');
      expect(await widget.getByRole('button').evaluate(el => el.getBoundingClientRect().height)).toBeGreaterThan(100);
      const muteSurface = await mute.evaluate(el => {
        const button = el.getBoundingClientRect(), icon = el.querySelector('svg').getBoundingClientRect();
        const style = getComputedStyle(el);
        return {
          background: style.backgroundColor,
          borderWidth: style.borderWidth,
          iconWidth: icon.width,
          iconHeight: icon.height,
          iconFits: icon.width <= button.width && icon.height <= button.height
            && icon.left >= button.left && icon.right <= button.right
            && icon.top >= button.top && icon.bottom <= button.bottom,
        };
      });
      expect(muteSurface.background).toBe('rgba(0, 0, 0, 0)');
      expect(muteSurface.borderWidth).toBe('1px');
      expect(muteSurface.iconFits).toBe(true);
      expect(muteSurface.iconWidth).toBe(20);
      expect(muteSurface.iconHeight).toBe(20);
      await page.screenshot({ path: '../../.temp_files/microphone-big.png' });
      await page.evaluate(() => { document.documentElement.dir = 'rtl'; });
      expect(await slider.evaluate(el => getComputedStyle(el).direction)).toBe('rtl');
      const bounds = await widget.evaluate(el => {
        const outer = el.getBoundingClientRect();
        return [...el.querySelectorAll('.deck-mic-big-slider, .deck-mic-big-mute')].map(control => {
          const rect = control.getBoundingClientRect();
          return rect.left >= outer.left && rect.right <= outer.right;
        });
      });
      expect(bounds).toEqual([true, true]);
      await page.evaluate(() => { document.documentElement.dir = 'ltr'; });
    } else {
      await expect(widget).not.toHaveClass(/deck-mic-big/);
      await expect(widget.locator('.deck-channel')).toHaveCount(1);
      await page.screenshot({ path: '../../.temp_files/microphone-classic.png' });
    }

    await mute.click();
    await expect(page.getByRole('button', { name: 'Mute Desk microphone', exact: true })).toHaveAttribute('aria-pressed', 'false');
    await slider.focus();
    await slider.press('ArrowUp');
    await expect(slider).toHaveValue('76');
    await expect.poll(() => page.evaluate(async () =>
      (await (await fetch('/agent/api/controls/state')).json()).audio.devices.find(d => d.id === 'mic').volume)).toBe(76);
    await slider.evaluate(el => {
      el.value = '55';
      el.dispatchEvent(new Event('input', { bubbles: true }));
    });
    expect(await page.evaluate(async () =>
      (await (await fetch('/agent/api/controls/state')).json()).audio.devices.find(d => d.id === 'mic').volume)).toBe(76);
    await slider.dispatchEvent('change');
    await expect.poll(() => page.evaluate(async () =>
      (await (await fetch('/agent/api/controls/state')).json()).audio.devices.find(d => d.id === 'mic').volume)).toBe(55);
    expect(await widget.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true);
  });
}

test('big microphone uses resolved grid dimensions when its saved size is clipped', async ({ page }) => {
  await show(page, 'microphone', { layout: 'big' }, { w: 8, h: 2, x: 10 });
  const widget = page.locator('.control-deck');
  await expect(widget).toHaveClass(/deck-mic-big-no-value/);
  await expect(widget).not.toHaveClass(/deck-mic-big-value-left/);
});

test('big microphone renders inside a Smart Stack', async ({ page }) => {
  await show(page, 'stack', { widgets: [{ type: 'microphone', options: { layout: 'big' } }] });
  const widget = page.locator('.stack-item.active .control-deck');
  await expect(widget).toHaveClass(/deck-mic-big/);
  await expect(widget.locator('.deck-mic-big-slider')).toBeVisible();
  await expect(page.locator('.stack-item.active .empty')).toHaveCount(0);
});

test('big microphone falls back to classic when vertical range orientation is unavailable', async ({ page }) => {
  await page.addInitScript(() => {
    const supports = CSS.supports.bind(CSS);
    Object.defineProperty(CSS, 'supports', {
      configurable: true,
      value: (property, value) => (property === 'appearance' || property === '-webkit-appearance')
        && value === 'slider-vertical' ? false : supports(property, value),
    });
  });
  await show(page, 'microphone', { layout: 'big' }, { w: 2, h: 3 });
  const widget = page.locator('.control-deck');
  await expect(widget).not.toHaveClass(/deck-mic-big/);
  await expect(widget.locator('.deck-channel')).toHaveCount(1);
});

for (const { label, viewport, w, h, valuePosition } of [
  { label: 'minimum 2x2', viewport: { width: 780, height: 360 }, w: 2, h: 2, valuePosition: 'hidden' },
  { label: 'short 5x2', viewport: { width: 780, height: 360 }, w: 5, h: 2, valuePosition: 'left' },
  { label: 'target 2x3', viewport: { width: 780, height: 360 }, w: 2, h: 3, valuePosition: 'below' },
  { label: 'medium 7x3', viewport: { width: 780, height: 360 }, w: 7, h: 3, valuePosition: 'left' },
  { label: 'large 8x4', viewport: { width: 780, height: 460 }, w: 8, h: 4, valuePosition: 'left' },
  { label: 'maximum 12x6', viewport: { width: 780, height: 460 }, w: 12, h: 6, valuePosition: 'left' },
]) {
  test(`big microphone layout fits a ${label} widget`, async ({ page }) => {
    await page.setViewportSize(viewport);
    await show(page, 'microphone', { layout: 'big' }, { w, h });
    const widget = page.locator('.control-deck');
    const slider = page.getByRole('slider', { name: 'Desk microphone volume', exact: true });
    const mute = page.getByRole('button', { name: 'Unmute Desk microphone', exact: true });
    await expect(slider).toBeVisible();
    await expect(mute).toBeVisible();
    const centers = await verticalSliderCenters(page, slider);
    expect(Math.abs(centers.track - centers.thumb)).toBeLessThanOrEqual(1);
    const bounds = await widget.evaluate(el => {
      const outer = el.getBoundingClientRect();
      return [...el.querySelectorAll('.deck-mic-big-slider, .deck-mic-big-mute, .deck-mic-big-mute svg')]
        .map(control => {
          const rect = control.getBoundingClientRect();
          return rect.width > 0 && rect.height > 0 && rect.left >= outer.left
            && rect.right <= outer.right && rect.top >= outer.top && rect.bottom <= outer.bottom;
        });
    });
    expect(bounds).toEqual([true, true, true]);
    const faderStyle = await widget.locator('.deck-mic-big-fader').evaluate(el => {
      const slider = el.querySelector('.deck-mic-big-slider');
      const sliderRect = slider.getBoundingClientRect();
      const faderRect = el.getBoundingClientRect();
      return {
        direction: getComputedStyle(el).flexDirection,
        value: getComputedStyle(el.querySelector('.deck-value')),
        icon: getComputedStyle(el.closest('.deck-mic-big-content').querySelector('.deck-mic-big-mute svg')),
        sliderWidth: sliderRect.width,
        sliderCentered: Math.abs((sliderRect.left + sliderRect.right) / 2 - (faderRect.left + faderRect.right) / 2) <= 1,
      };
    });
    expect(faderStyle.direction).toBe(valuePosition === 'left' ? 'row' : 'column');
    expect(faderStyle.value.display === 'none').toBe(valuePosition === 'hidden');
    expect(faderStyle.value.order).toBe(valuePosition === 'left' ? '-1' : '0');
    const valueFontSize = parseFloat(faderStyle.value.fontSize);
    expect(valueFontSize).toBeGreaterThanOrEqual(12);
    expect(valueFontSize).toBeLessThanOrEqual(20);
    expect(valueFontSize > 16).toBe(w >= 7);
    expect(parseFloat(faderStyle.icon.width)).toBe(20);
    expect(parseFloat(faderStyle.icon.height)).toBe(20);
    expect(faderStyle.sliderWidth).toBe(32);
    if (valuePosition !== 'left') expect(faderStyle.sliderCentered).toBe(true);
    const buttonStyle = await mute.evaluate(el => getComputedStyle(el));
    expect(buttonStyle.borderTopWidth).toBe('1px');
    expect(buttonStyle.backgroundColor).toBe('rgba(0, 0, 0, 0)');
  });
}

test('output selection follows the authoritative default device', async ({ page }) => {
  await show(page, 'audio-outputs');
  const headphones = page.getByRole('button', { name: 'Headphones', exact: true });
  await headphones.click();
  await expect(headphones).toHaveAttribute('aria-pressed', 'true');
  await expect(page.getByRole('button', { name: 'Desk speakers', exact: true })).toHaveAttribute('aria-pressed', 'false');
});

test('audio device selectors support compact layouts and exact-name labels', async ({ page }) => {
  await show(page, 'audio-outputs', { layout: 'horizontal', labels: 'Desk speakers = 🔊\nHeadphones = 🎧' });
  const chooser = page.locator('.deck-chooser-horizontal');
  await expect(chooser).toBeVisible();
  await expect(chooser.getByRole('button', { name: 'Desk speakers', exact: true })).toHaveText('🔊');
  await expect(chooser.getByRole('button', { name: 'Headphones', exact: true })).toHaveText('🎧');
});

// Devices to show (#1234): the demo lists Desk speakers and Headphones as outputs and Desk microphone as an input
test('output selection shows only the picked devices', async ({ page }) => {
  await show(page, 'audio-outputs', { devices: ['headphones'] });
  await expect(page.getByRole('button', { name: 'Headphones', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Desk speakers', exact: true })).toHaveCount(0);
  // the hidden Desk speakers stay the default: the shown device is not marked as the current one
  await expect(page.getByRole('button', { name: 'Headphones', exact: true })).toHaveAttribute('aria-pressed', 'false');
});

test('an empty device list shows every device of its direction', async ({ page }) => {
  await show(page, 'audio-outputs', { devices: [] });
  await expect(page.getByRole('button', { name: 'Headphones', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Desk speakers', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Desk microphone', exact: true })).toHaveCount(0);
});

test('a picked device that is not connected is skipped', async ({ page }) => {
  await show(page, 'audio-outputs', { devices: ['gone-headset', 'speaker'] });
  await expect(page.getByRole('button', { name: 'Desk speakers', exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Headphones', exact: true })).toHaveCount(0);
  await expect(page.locator('.deck-chooser button')).toHaveCount(1);
});

test('when no picked device is connected the chooser says so', async ({ page }) => {
  await show(page, 'audio-outputs', { devices: ['gone-headset'] });
  await expect(page.getByText('None of the picked devices is connected', { exact: true })).toBeVisible();
  await expect(page.locator('.deck-chooser button')).toHaveCount(0);
});

test('microphone selection filters inputs by the picked ids too', async ({ page }) => {
  await show(page, 'audio-inputs', { devices: ['mic'] });
  await expect(page.getByRole('button', { name: 'Desk microphone', exact: true })).toBeVisible();
  // an output id in an input chooser matches nothing it lists
  await show(page, 'audio-inputs', { devices: ['headphones'] });
  await expect(page.getByText('None of the picked devices is connected', { exact: true })).toBeVisible();
});

test('push-to-talk releases the microphone after pointer release', async ({ page }) => {
  await show(page, 'push-to-talk');
  const hold = page.getByRole('button', { name: 'Hold to talk' });
  await expect(hold).toBeEnabled();
  await page.evaluate(() => { const original = window.fetch; window.controlRequests = [];
    window.fetch = (url, init) => { if (String(url).includes('/controls/command/ptt')) window.controlRequests.push(new URL(url, location.href).searchParams.get('op')); return original(url, init); }; });
  await hold.dispatchEvent('pointerdown', { pointerId: 1 });
  await expect.poll(() => page.evaluate(() => window.controlRequests.includes('begin'))).toBe(true);
  await hold.dispatchEvent('pointerup', { pointerId: 1 });
  await expect.poll(() => page.evaluate(() => window.controlRequests.includes('end'))).toBe(true);
});

test('power controls show only the buttons left on', async ({ page }) => {
  await show(page, 'power-controls', { showRestart: false, showShutdown: false });
  await expect(page.getByRole('button', { name: /Hold:/ })).toHaveText(['Hold: sleep']);
});

test('power controls hide hibernate by default and show it when enabled', async ({ page }) => {
  await show(page, 'power-controls');
  await expect(page.getByRole('button', { name: /Hold:/ })).toHaveText(['Hold: sleep', 'Hold: restart', 'Hold: shutdown']);
  await show(page, 'power-controls', { showHibernate: true });
  await expect(page.getByRole('button', { name: /Hold:/ })).toHaveText(['Hold: sleep', 'Hold: restart', 'Hold: shutdown', 'Hold: hibernate']);
  await show(page, 'power-controls', { showSleep: false, showRestart: false, showShutdown: false, showHibernate: true });
  await expect(page.getByRole('button', { name: /Hold:/ })).toHaveText(['Hold: hibernate']);
});

test('unconfigured power and audio listening remain disabled', async ({ page }) => {
  await show(page, 'power-controls');
  await expect(page.getByRole('button', { name: /Hold:/ })).toHaveCount(3);
  for (const button of await page.getByRole('button', { name: /Hold:/ }).all()) await expect(button).toBeDisabled();
  await show(page, 'pc-listen');
  await expect(page.getByRole('button', { name: 'Listen', exact: true })).toBeDisabled();
});

test('inline media sources share the existing selection and keep playback state', async ({ page }) => {
  await show(page, 'media-remote', { showSources: true },
    { w: 8, widgets: [{ id: 'sources', type: 'media-sources', x: 8, y: 0, w: 4, h: 6 }] });
  const remote = page.locator('.w-media-remote');
  const row = remote.getByRole('group', { name: 'Media sources' });
  const spotify = row.getByRole('button', { name: 'Spotify', exact: true });
  const browser = row.getByRole('button', { name: 'Browser', exact: true });
  const standalone = page.locator('.w-media-sources');
  await expect(spotify).toHaveText('S');
  await expect(browser).toHaveText('B');
  await expect(spotify).toHaveAttribute('aria-pressed', 'true');
  await page.evaluate(() => {
    const fetchDemo = window.fetch;
    window.pickerRequests = [];
    window.fetch = (url, init) => {
      const path = new URL(url, location.href).pathname;
      if (path.includes('/controls/command/') || path.endsWith('/api/art')) window.pickerRequests.push(path);
      return fetchDemo(url, init);
    };
  });
  await browser.click();
  await expect(browser).toHaveAttribute('aria-pressed', 'true');
  await expect(spotify).toHaveAttribute('aria-pressed', 'false');
  await expect(remote.locator('.deck-track')).toHaveText('Engineering session');
  await expect(remote.getByRole('button', { name: 'Play or pause', exact: true })).toBeEnabled();
  await expect(standalone.getByRole('button', { name: 'Browser', exact: true })).toHaveAttribute('aria-pressed', 'true');
  expect(await page.evaluate(() => JSON.parse(localStorage.getItem('control-player')))).toBe('browser');
  expect(await page.evaluate(() => window.pickerRequests)).toEqual([]);
  await standalone.getByRole('button', { name: 'Spotify', exact: true }).click();
  await expect(spotify).toHaveAttribute('aria-pressed', 'true');
});

test('the picker is opt-in and hidden for a pinned player', async ({ page }) => {
  await show(page, 'media-remote');
  const remote = page.locator('.w-media-remote');
  await expect(remote.locator('.deck-track')).toHaveText('Midnight Circuit');
  await expect(remote.locator('> .w-title')).toHaveText('Media remote');
  await expect(remote.locator('.deck-inline-sources')).toHaveCount(0);
  await show(page, 'media-remote', { showSources: true, player: 'browser' });
  await expect(remote.locator('.deck-track')).toHaveText('Engineering session');
  await expect(remote.locator('> .w-title')).toHaveText('Media remote');
  await expect(remote.locator('.deck-inline-sources')).toHaveCount(0);
});

test('the inline picker hides when its last alternative goes away', async ({ page }) => {
  await show(page, 'media-remote', { showSources: true });
  const remote = page.locator('.w-media-remote');
  const row = remote.getByRole('group', { name: 'Media sources' });
  await row.getByRole('button', { name: 'Browser', exact: true }).click();
  await expect(remote.locator('.deck-track')).toHaveText('Engineering session');
  await page.evaluate(() => {
    const fetchDemo = window.fetch;
    window.fetch = async (url, init) => {
      const response = await fetchDemo(url, init);
      if (!new URL(url, location.href).pathname.endsWith('/controls/state')) return response;
      const data = await response.json();
      return new Response(JSON.stringify({ ...data, media: data.media.slice(0, 1) }), { headers: response.headers });
    };
  });
  await expect(row).toHaveCount(0);
  await expect(remote.locator('> .w-title')).toHaveText('Media remote');
  await expect(remote.locator('.deck-track')).toHaveText('Midnight Circuit');
});

for (const { label, viewport, w, h } of [
  { label: 'large', viewport: { width: 780, height: 460 }, w: 8, h: 4 },
  { label: 'medium', viewport: { width: 780, height: 360 }, w: 7, h: 3 },
  { label: 'short', viewport: { width: 780, height: 360 }, w: 5, h: 2 },
  { label: '2x2', viewport: { width: 780, height: 360 }, w: 2, h: 2 },
]) {
  test('inline media sources fit a ' + label + ' widget', async ({ page }, testInfo) => {
    await page.setViewportSize(viewport);
    const remote = page.locator('.w-media-remote');
    if (label === 'large' || label === '2x2') {
      await show(page, 'media-remote', {}, { w, h });
      await expect(remote.locator('.deck-track')).toHaveText('Midnight Circuit');
      await remote.screenshot({ path: testInfo.outputPath('before-' + label + '.png'), animations: 'disabled' });
    }
    await show(page, 'media-remote', { showSources: true }, { w, h });
    const row = remote.getByRole('group', { name: 'Media sources' });
    const bounds = await remote.boundingBox();
    for (const name of ['Spotify', 'Browser']) {
      const badge = row.getByRole('button', { name, exact: true });
      await expect(badge).toBeInViewport({ ratio: 1 });
      const hit = await badge.boundingBox();
      expect(hit.x).toBeGreaterThanOrEqual(bounds.x);
      expect(hit.x + hit.width).toBeLessThanOrEqual(bounds.x + bounds.width + 1);
    }
    if (label === '2x2') {
      const title = remote.locator('.deck-track');
      expect(await title.evaluate(el => el.clientHeight + 1)).toBeGreaterThanOrEqual(15);
      for (const control of await remote.locator('.deck-toolbar button').all()) {
        await expect(control).toBeInViewport({ ratio: 1 });
      }
    }
    if (label === 'large' || label === '2x2') {
      await remote.screenshot({ path: testInfo.outputPath('after-' + label + '.png'), animations: 'disabled' });
    }
    await row.getByRole('button', { name: 'Browser', exact: true }).click();
    await expect(remote.locator('.deck-track')).toHaveText('Engineering session');
  });
}

test('unsupported player modes are disabled instead of appearing to work', async ({ page }) => {
  await show(page, 'media-modes', { player: 'browser' });
  await expect(page.getByRole('button', { name: 'Shuffle', exact: true })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Repeat', exact: true })).toBeDisabled();
});

test('OBS mixer mute is reflected by the integration state', async ({page})=>{
  await show(page,'obs-mixer',{control:true});
  await expect(page.getByRole('slider',{name:'Desktop Audio volume',exact:true})).toHaveValue('70');
  await page.getByRole('button',{name:'Mute Desktop Audio',exact:true}).click();
  await expect.poll(()=>page.evaluate(async()=>(await(await fetch('/agent/api/controls/obs')).json()).inputs[0].muted)).toBe(true);
  await expect(page.getByRole('button',{name:'Mute Desktop Audio',exact:true})).toHaveText('Unmute');
});

test('OBS mixer stays horizontal by default and can stand its faders upright side by side (#1174)', async ({ page }) => {
  await show(page, 'obs-mixer', { control: true });
  const desktop = page.getByRole('slider', { name: 'Desktop Audio volume', exact: true });
  await expect(desktop).toHaveValue('70');
  await expect(page.locator('.w .deck-list')).not.toHaveClass(/deck-vertical/);
  expect(await desktop.evaluate(e => getComputedStyle(e).writingMode)).toBe('horizontal-tb');

  await show(page, 'obs-mixer', { control: true, layout: 'vertical' });
  const upright = page.getByRole('slider', { name: 'Desktop Audio volume', exact: true });
  const mic = page.getByRole('slider', { name: 'Mic/Aux volume', exact: true });
  await expect(upright).toHaveValue('70');
  await expect(page.locator('.w .deck-list')).toHaveClass(/deck-vertical/);
  expect(await upright.evaluate(e => getComputedStyle(e).writingMode)).toBe('vertical-lr');
  // side by side: the two channels share a row instead of stacking
  const [a, b] = await page.locator('.w .deck-channel').evaluateAll(els => els.map(e => e.getBoundingClientRect()).map(r => ({ x: r.x, y: r.y })));
  expect(Math.abs(a.y - b.y)).toBeLessThan(2);
  expect(b.x).toBeGreaterThan(a.x);
  await mic.focus(); await mic.press('ArrowUp');
  await expect.poll(() => page.evaluate(async () => (await (await fetch('/agent/api/controls/obs')).json()).inputs[1].volume)).toBe(81);
});

test('Spotify queue starts the selected item through an ID-only request',async({page})=>{
  await show(page,'media-queue');
  await page.getByRole('button',{name:'Paper Lanterns · Neon Harbor',exact:true}).click();
  await expect.poll(()=>page.evaluate(async()=>(await(await fetch('/agent/api/controls/spotify/state')).json()).current.name)).toBe('Paper Lanterns');
});

// #1283: a track plays inside its playlist
test('Spotify library opens a playlist, plays a track inside it, and lists liked songs',async({page})=>{
  await show(page,'spotify-library',{},{w:6,h:6});
  // the demo mocks fetch in the page, record there
  await page.evaluate(()=>{window.plays=[];const orig=window.fetch.bind(window);window.fetch=(url,init)=>{if(String(url).includes('/controls/spotify/action/'))window.plays.push(new URL(url,location.href).href);return orig(url,init);};});
  await expect(page.getByRole('button',{name:'Playlists',exact:true})).toHaveClass(/selected/);
  await page.getByRole('button',{name:'Desk focus · You',exact:true}).click();
  await expect(page.getByRole('button',{name:'Play playlist',exact:true})).toBeVisible();
  await page.getByRole('button',{name:'Paper Lanterns · Neon Harbor',exact:true}).click();
  await expect.poll(()=>page.evaluate(async()=>(await(await fetch('/agent/api/controls/spotify/state')).json()).current.name)).toBe('Paper Lanterns');
  const sent=new URL(await page.evaluate(()=>window.plays.at(-1)));
  expect(sent.pathname).toMatch(/\/play-track$/);
  expect(sent.searchParams.get('playlist')).toBe('spotify:playlist:'+'0'.repeat(22));
  expect(sent.searchParams.get('id')).toMatch(/^spotify:track:\d{22}$/);
  await page.getByRole('button',{name:'Back',exact:true}).click();
  await expect(page.getByRole('button',{name:'Late night · You',exact:true})).toBeVisible();
  await page.getByRole('button',{name:'Liked songs',exact:true}).click();
  await expect(page.getByRole('button',{name:'Liked songs',exact:true})).toHaveClass(/selected/);
  await expect(page.getByRole('button',{name:'Paper Lanterns · Neon Harbor',exact:true})).toBeVisible();
  await expect(page.getByRole('button',{name:'Play playlist',exact:true})).toHaveCount(0);
});

test('Spotify library asks to reconnect when the account has not allowed playlists, in the panel language',async({page})=>{
  const reconnect=async()=>{
    await page.evaluate(()=>{const orig=window.fetch.bind(window);window.fetch=(url,init)=>String(url).includes('/controls/spotify/library')
      ?Promise.resolve(Response.json({connected:true,reconnect:true,error:'Reconnect Spotify to allow playlists'})):orig(url,init);});
    await page.locator('.spl-tabs .deck-button').nth(1).click(); // re-read
  };
  await show(page,'spotify-library');
  await reconnect();
  await expect(page.locator('.w .deck-empty')).toHaveText('Reconnect Spotify in desktop settings to allow playlists');
  await page.evaluate(()=>{const c=JSON.parse(localStorage.getItem('pb-demo-config'));c.display={language:'tr'};localStorage.setItem('pb-demo-config',JSON.stringify(c));});
  await page.goto('/panel/');
  await reconnect();
  await expect(page.locator('.w .deck-empty')).toHaveText(/Spotify'ı masaüstü ayarlarından yeniden bağlayın/);
  await expect(page.locator('.spl-tabs .deck-button').first()).toHaveText('Çalma listeleri');
});

test('Spotify library retries an error the agent answered and rereads a list left open',async({page})=>{
  await page.clock.install();
  await show(page,'spotify-library',{},{w:6,h:6});
  await expect(page.getByRole('button',{name:'Desk focus · You',exact:true})).toBeVisible();
  await page.evaluate(()=>{window.down=true;const orig=window.fetch.bind(window);window.fetch=(url,init)=>String(url).includes('/controls/spotify/library')&&window.down
    ?Promise.resolve(Response.json({connected:false,error:'Spotify is unavailable'})):orig(url,init);});
  // reread after 10 min
  await page.clock.fastForward(11*60000);
  await expect(page.locator('.w .deck-empty')).toHaveText('Spotify is unavailable');
  await page.evaluate(()=>{window.down=false;});
  await page.clock.fastForward(31000);
  await expect(page.getByRole('button',{name:'Desk focus · You',exact:true})).toBeVisible();
});

test('Spotify library: Load more does not put off the reread of the pages already shown',async({page})=>{
  await page.clock.install();
  await show(page,'spotify-library',{},{w:6,h:6});
  await page.evaluate(()=>{window.reads=[];const orig=window.fetch.bind(window);window.fetch=(url,init)=>{
    if(!String(url).includes('/controls/spotify/library'))return orig(url,init);
    const n=Number(new URL(url,location.href).searchParams.get('page'));window.reads.push(n);
    return Promise.resolve(Response.json({connected:true,more:n===0,items:[{id:'spotify:track:'+String(n).padStart(22,'0'),name:'Song '+n,artist:'A'}]}));};});
  await page.getByRole('button',{name:'Liked songs',exact:true}).click();
  await expect(page.getByRole('button',{name:'Song 0 · A',exact:true})).toBeVisible();
  await page.clock.fastForward(9*60000);
  await page.getByRole('button',{name:'Load more',exact:true}).click();
  await expect(page.getByRole('button',{name:'Song 1 · A',exact:true})).toBeVisible();
  // page 0 is from minute 0, so the reread is still due at 10, not 19
  const before=await page.evaluate(()=>window.reads.length);
  await page.clock.fastForward(2*60000);
  await expect.poll(()=>page.evaluate(()=>window.reads.length)).toBe(before+2);
  await expect(page.getByRole('button',{name:'Song 1 · A',exact:true})).toBeVisible();
});

test('Spotify library: a failed Load more tapped again does not put off the reread either',async({page})=>{
  await page.clock.install();
  await show(page,'spotify-library',{},{w:6,h:6});
  await page.evaluate(()=>{window.reads=[];window.failNext=false;const orig=window.fetch.bind(window);window.fetch=(url,init)=>{
    if(!String(url).includes('/controls/spotify/library'))return orig(url,init);
    const n=Number(new URL(url,location.href).searchParams.get('page'));window.reads.push(n);
    if(n===1&&window.failNext){window.failNext=false;return Promise.reject(new Error('offline'));}
    return Promise.resolve(Response.json({connected:true,more:n===0,items:[{id:'spotify:track:'+String(n).padStart(22,'0'),name:'Song '+n,artist:'A'}]}));};});
  await page.getByRole('button',{name:'Liked songs',exact:true}).click();
  await expect(page.getByRole('button',{name:'Song 0 · A',exact:true})).toBeVisible();
  await page.clock.fastForward(9*60000);
  await page.evaluate(()=>{window.failNext=true;});
  await page.getByRole('button',{name:'Load more',exact:true}).click();
  await expect.poll(()=>page.evaluate(()=>window.failNext)).toBe(false);
  // tapped again before the 10 s retry
  await page.getByRole('button',{name:'Load more',exact:true}).click();
  await expect(page.getByRole('button',{name:'Song 1 · A',exact:true})).toBeVisible();
  const before=await page.evaluate(()=>window.reads.length);
  await page.clock.fastForward(2*60000);
  await expect.poll(()=>page.evaluate(()=>window.reads.length)).toBe(before+2);
});

test('Plex queue shows the track and what is next without covers, and starts an item by id',async({page})=>{
  await show(page,'plex-queue');
  await expect(page.locator('.sq-now .sq-label')).toHaveText('Now playing');
  await expect(page.locator('.sq-head')).toHaveText('Up next');
  await expect(page.locator('.w img')).toHaveCount(0);
  await page.getByRole('button',{name:'Paper Lanterns · Neon Harbor',exact:true}).click();
  await expect.poll(()=>page.evaluate(async()=>(await(await fetch('/agent/api/controls/plex/state')).json()).current.name)).toBe('Paper Lanterns');
  expect(await page.evaluate(async()=>(await(await fetch('/agent/api/controls/plex/state')).json()).queue.every(t=>/^\d{1,12}$/.test(t.id)))).toBe(true);
});

test('Plex queue shows the reason when the player plays from another server',async({page})=>{
  await show(page,'plex-queue');
  await expect(page.locator('.sq-head')).toHaveText('Up next');
  await page.evaluate(()=>{const orig=window.fetch.bind(window);window.fetch=(url,init)=>String(url).includes('/controls/plex/state')
    ?Promise.resolve(Response.json({connected:true,playing:true,current:null,queue:[],error:'The player is playing from another Plex server'})):orig(url,init);});
  await expect(page.locator('.deck-empty')).toHaveText('The player is playing from another Plex server',{timeout:15000});
  await expect(page.locator('.sq-head')).toHaveCount(0);
});

test('Plex playlists lists the configured Plex playlists',async({page})=>{
  await page.goto('/panel/style.css');
  await page.evaluate(()=>{
    localStorage.clear();
    localStorage.setItem('pb-demo-config',JSON.stringify({night:{enabled:false},shortcuts:[],
      controls:{actions:[{id:'plex-chill',label:'Chill',kind:'plex-playlist',target:'12',enabled:true},{id:'plex-focus',label:'Focus',kind:'plex-playlist',target:'13',enabled:true},
        {id:'spotify-one',label:'Spotify one',kind:'playlist',target:'spotify:playlist:37i9dQZF1DX4WYpdgoIcn6',enabled:true}],profiles:[]},
      pages:[{id:'controls',title:'Controls',widgets:[{id:'control',type:'plex-playlists',x:0,y:0,w:12,h:6,options:{}}]}]}));
  });
  await page.goto('/panel/');
  await expect(page.getByRole('button',{name:/Spotify one/})).toHaveCount(0);
  await expect(page.getByRole('button',{name:/Chill/})).toBeVisible();
  await expect(page.getByRole('button',{name:/Focus/})).toBeVisible();
  await page.getByRole('button',{name:/Chill/}).click();
});

// #65's idea: the queue shows what plays now and what comes next, with covers from Spotify's image server only.
test('Spotify queue shows now playing and up next with covers, and covers can be turned off',async({page})=>{
  const png=Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==','base64');
  const asked=[];
  await page.route('https://i.scdn.co/**',route=>{asked.push(route.request().url());route.fulfill({contentType:'image/png',body:png});});
  // covers off first, on a fresh page: no request to Spotify's image server at all
  await show(page,'media-queue',{covers:false});
  await expect(page.locator('.sq-item').first()).toBeVisible();
  await expect(page.locator('.w img')).toHaveCount(0);
  expect(asked).toEqual([]);

  await show(page,'media-queue');
  await expect(page.locator('.sq-now .sq-label')).toHaveText('Now playing');
  await expect(page.locator('.sq-head')).toHaveText('Up next');
  await expect(page.locator('.sq-now img')).toHaveCount(1);
  expect(await page.locator('.sq-item img').count()).toBeGreaterThan(0);
});

test('OBS controls are refused until a widget allows control, as on the agent', async ({page})=>{
  await show(page,'obs-mixer');
  await page.getByRole('button',{name:'Mute Desktop Audio',exact:true}).click();
  await expect(page.locator('.toast').filter({hasText:'Enable OBS control'})).toBeVisible();
  expect(await page.evaluate(async()=>(await(await fetch('/agent/api/controls/obs')).json()).inputs[0].muted)).toBe(false);
});

test('a fader shows its level as the filled part of the track and follows the computer after a tap', async ({page})=>{
  await show(page,'audio-mixer');
  const spotify=page.getByRole('slider',{name:'Spotify volume',exact:true});
  await expect(spotify).toHaveValue('65');
  expect(await spotify.evaluate(el=>el.style.getPropertyValue('--p'))).toBe('65%');
  // a touch that does not move the fader sends no change; the next state must still move it
  await spotify.dispatchEvent('pointerdown');await spotify.dispatchEvent('pointerup');
  await page.evaluate(()=>fetch('/agent/api/controls/command/session?id=spotify&value=20',{method:'POST'}));
  await expect(spotify).toHaveValue('20');
  expect(await page.locator('.control-deck').evaluate(el=>parseFloat(getComputedStyle(el).paddingLeft))).toBeGreaterThan(0);
});

test('meeting timer keeps elapsed time after reloading',async({page})=>{
  await show(page,'meeting-timer');
  await page.getByRole('button',{name:'Start',exact:true}).click();
  await expect(page.locator('.deck-track')).not.toHaveText('0:00');
  await page.getByRole('button',{name:'Pause',exact:true}).click();
  const elapsed=await page.locator('.deck-track').textContent();
  await page.reload();
  await expect(page.locator('.deck-track')).toHaveText(elapsed);
  await page.getByRole('button',{name:'Reset',exact:true}).click();
  await expect(page.locator('.deck-track')).toHaveText('0:00');
});

test('desktop control bindings and captured profiles survive Save without leaking to public config',async({page})=>{
  await page.setViewportSize({width:1280,height:860});await page.goto('/settings/#general');
  const root=page.locator('#controlSettings');
  await root.getByRole('button',{name:'Add control',exact:true}).click();
  await root.getByRole('textbox',{name:'Control label',exact:true}).fill('Private sound');
  await root.getByRole('combobox',{name:'Control kind',exact:true}).selectOption('sound');
  await root.getByRole('textbox',{name:'Target',exact:true}).fill('C:\\private-test\\sound.wav');
  await root.getByRole('button',{name:'Capture current audio profile',exact:true}).click();
  await expect(root.getByRole('textbox',{name:'Profile label',exact:true})).toHaveValue('Captured preview profile');
  await page.locator('#save').click();await expect(page.locator('#save')).toBeDisabled();
  await page.reload();
  await root.locator('summary').filter({hasText:'Private sound'}).click();
  await expect(root.getByRole('textbox',{name:'Target',exact:true})).toHaveValue('C:\\private-test\\sound.wav');
  const publicConfig=await page.evaluate(async()=>JSON.stringify(await(await fetch('/agent/api/config')).json()));
  expect(publicConfig).not.toContain('private-test');expect(publicConfig).not.toContain('Private sound');expect(JSON.parse(publicConfig).config.controls).toBeUndefined();
});

for(const viewport of [{width:780,height:360},{width:360,height:780}]){
  test('audio controls stay within the widget at '+viewport.width+'px',async({page})=>{
    await page.setViewportSize(viewport);await show(page,'audio-mixer');
    await expect(page.getByRole('slider',{name:'Spotify volume',exact:true})).toBeVisible();
    const box=page.locator('.control-deck');
    expect(await box.evaluate(el=>el.scrollWidth<=el.clientWidth+1)).toBe(true);
    await page.screenshot({path:'../../.temp_files/control-audio-'+viewport.width+'.png'});
  });
}

test('radio cards ignore overlapping taps while a station toggle command is in flight', async ({ page }) => {
  await page.goto('/panel/');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false },
      shortcuts: [],
      controls: {
        actions: [
          { id: 'r1', label: 'Jazz FM', kind: 'radio', target: 'https://example.com/jazz.mp3' },
          { id: 'r2', label: 'Rock FM', kind: 'radio', target: 'https://example.com/rock.mp3' },
        ],
      },
      pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'radio-w', type: 'radio', x: 0, y: 0, w: 12, h: 6, options: { view: 'grid' } }] }],
    }));
  });
  await page.reload();
  const jazz = page.getByRole('button', { name: /Jazz FM/ });
  const rock = page.getByRole('button', { name: /Rock FM/ });
  await expect(jazz).toBeVisible();
  await expect(rock).toBeVisible();

  await page.evaluate(() => {
    const orig = window.fetch.bind(window);
    window.__radioCmds = [];
    window.__gateNextCmd = true;
    let release;
    window.__releaseCmd = () => release && release();
    const gate = new Promise(r => { release = r; });
    window.fetch = async (url, init) => {
      if (String(url).includes('/controls/command/action')) {
        window.__radioCmds.push(new URL(url, location.href).searchParams.get('id'));
        if (window.__gateNextCmd) {
          window.__gateNextCmd = false;
          await gate;
        }
      }
      return orig(url, init);
    };
  });

  await jazz.click();
  await expect.poll(() => page.evaluate(() => window.__radioCmds)).toEqual(['r1']);
  await expect(jazz).toHaveAttribute('aria-pressed', 'true');

  // Tapping another station while Jazz FM's command is still in flight must not send a second POST
  await rock.click();
  await page.waitForTimeout(80);
  expect(await page.evaluate(() => window.__radioCmds)).toEqual(['r1']);

  await page.evaluate(() => window.__releaseCmd());
  await expect(jazz).toHaveAttribute('aria-pressed', 'true');

  // Once the first command settles, tapping Rock FM switches playback normally
  await rock.click();
  await expect.poll(() => page.evaluate(() => window.__radioCmds)).toEqual(['r1', 'r2']);
  await expect(rock).toHaveAttribute('aria-pressed', 'true');
  await expect(jazz).toHaveAttribute('aria-pressed', 'false');
});

test('deckCommand discards an in-flight deckState request so stale data is not reused', async ({ page }) => {
  await show(page, 'audio-mixer');
  await expect(page.getByRole('slider', { name: 'Spotify volume', exact: true })).toBeVisible();
  const result = await page.evaluate(async () => {
    const mod = await import('/panel/widgets/controls.js');
    const originalFetch = window.fetch;
    let releaseFirstState;
    const firstStateGate = new Promise(resolve => { releaseFirstState = resolve; });
    let stateCalls = 0;

    window.fetch = async (url, init) => {
      if (String(url).includes('/controls/state')) {
        stateCalls++;
        if (stateCalls === 1) {
          await firstStateGate;
          return new Response(JSON.stringify({ audio: { sessions: [{ id: 'spotify', volume: 11 }] } }), {
            status: 200,
            headers: { 'Content-Type': 'application/json' },
          });
        }
        return new Response(JSON.stringify({ audio: { sessions: [{ id: 'spotify', volume: 42 }] } }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      if (String(url).includes('/controls/command/')) {
        return new Response(JSON.stringify({ ok: true }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      }
      return originalFetch(url, init);
    };

    try {
      mod.invalidateDeckState();
      const firstInFlight = mod.deckState();
      await mod.deckCommand('session', { id: 'spotify', volume: 42 });
      const freshAfterCommand = await mod.deckState();
      releaseFirstState();
      await firstInFlight;
      const afterStaleResolves = await mod.deckState();
      return {
        stateCalls,
        freshVolume: freshAfterCommand.audio.sessions[0].volume,
        cachedVolume: afterStaleResolves.audio.sessions[0].volume,
      };
    } finally {
      window.fetch = originalFetch;
    }
  });

  expect(result.stateCalls).toBe(2);
  expect(result.freshVolume).toBe(42);
  expect(result.cachedVolume).toBe(42);
});

test('meeting-status renders live on-air state and out-of-order work/push polls or cancelled volume drags do not regress', async ({ page }) => {
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({
      night: { enabled: false }, rules: [], shortcuts: [],
      display: { language: 'en', idleReturnSec: 0 },
      pages: [{
        id: 'one', title: 'One', enabled: true, widgets: [
          { id: 'ms1', type: 'meeting-status', x: 0, y: 0, w: 6, h: 3, options: { title: 'IN CALL' } },
          { id: 'vol1', type: 'volume', x: 6, y: 0, w: 6, h: 3, options: {} },
        ],
      }],
    }));
  });
  await page.goto('/panel/');
  await page.addStyleTag({ content: '* { transition: none !important; animation: none !important; }' });
  await expect(page.locator('.w-meeting-status .oa-sign')).toHaveText('IN CALL');

  const out = await page.evaluate(async () => {
    const m = await import('/panel/main.js');
    const origFetch = window.fetch;

    m.applyState({ ts: Date.now(), privacy: { mic: true, camera: false, micApps: ['Zoom'] }, audio: { volume: 30, muted: false, canControl: true } });
    const meetingBg = getComputedStyle(document.querySelector('.w-meeting-status .oa-sign')).backgroundColor;

    // Gated out-of-order loadWork() vs SSE 'work'
    let releaseStaleWork;
    const workGate = new Promise((r) => { releaseStaleWork = r; });
    let gateWork = true;
    window.fetch = (input, init) => {
      const u = String(typeof input === 'string' ? input : input.url);
      if (gateWork && u.endsWith('/api/work')) {
        gateWork = false;
        return workGate.then(() => Response.json({ sessions: [{ id: 's1', name: 'Claude', status: 'busy' }], prs: null }));
      }
      return origFetch(input, init);
    };
    m.applyWork({ sessions: [{ id: 's1', name: 'Claude', status: 'busy' }], prs: null });
    const staleWork = m.loadWork();
    window.onAgentStream('open', '{}');
    window.onAgentStream('work', JSON.stringify({ sessions: [{ id: 's1', name: 'Claude', status: 'waiting' }], prs: null }));
    releaseStaleWork();
    await staleWork;
    window.onAgentStream('close', '{}');

    // Gated out-of-order loadPush()
    const pushGates = [];
    window.fetch = (input, init) => {
      const u = String(typeof input === 'string' ? input : input.url);
      if (u.endsWith('/api/push')) return new Promise((r) => pushGates.push(r));
      return origFetch(input, init);
    };
    const p1 = m.loadPush();
    const p2 = m.loadPush();
    pushGates[1](Response.json({ version: 5, items: { k: { data: 'fresh' } } }));
    await p2;
    pushGates[0](Response.json({ version: 4, items: { k: { data: 'stale' } } }));
    await p1;
    window.fetch = origFetch;

    // Volume pointercancel releases dragging
    const bar = document.querySelector('.w-volume .vb');
    const rect = bar.getBoundingClientRect();
    bar.dispatchEvent(new PointerEvent('pointerdown', { pointerId: 1, clientX: rect.left + 10, clientY: rect.top + 5, bubbles: true }));
    bar.dispatchEvent(new PointerEvent('pointercancel', { pointerId: 1, bubbles: true }));
    m.applyState({ ts: Date.now() + 500, privacy: { mic: true, camera: false }, audio: { volume: 82, muted: false, canControl: true } });

    return {
      meetingBg,
      workStatus: m.D.work.sessions[0].status,
      pushVal: m.D.push.k.data,
      volText: document.querySelector('.w-volume .vb-v').textContent,
    };
  });

  expect(out).toEqual({
    meetingBg: 'rgb(220, 38, 38)',
    workStatus: 'waiting',
    pushVal: 'fresh',
    volText: '82%',
  });
});

test('Control Deck settings update on input without blur and Smart Stack canvas drop enforces defaults and 12-item cap', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 860 });
  await page.goto('/settings/#general');
  await expect(page.locator('[data-bind="ping.host"]')).toBeVisible();

  await page.evaluate(() => {
    const cfgObj = JSON.parse(localStorage.getItem('pb-demo-config'));
    const eleven = Array.from({ length: 11 }, (_, i) => ({ id: `card-seed-${i}`, type: 'clock', enabled: true, options: {} }));
    cfgObj.pages = [{
      id: 'stack-page', title: 'Stack Page', enabled: true,
      widgets: [{ id: 'st1', type: 'stack', x: 0, y: 0, w: 6, h: 4, options: { widgets: eleven, interval: 10, showDots: true } }],
    }];
    localStorage.setItem('pb-demo-config', JSON.stringify(cfgObj));
  });
  await page.reload();
  await expect(page.locator('#save')).toBeDisabled();

  await page.locator('#controlSettings summary').filter({ hasText: 'Spotify connection' }).click();
  await page.getByLabel('Spotify Client ID').focus();
  await page.keyboard.type('cid-live');
  await expect(page.locator('#save')).toBeEnabled();

  await page.locator('#controlSettings summary').filter({ hasText: /^Meeting$/ }).click();
  await page.getByLabel('Profile action IDs').first().focus();
  await page.keyboard.type('build\ntests');
  await page.keyboard.press('Control+s');
  await expect(page.locator('#save')).toBeDisabled();

  const saved = await page.evaluate(() => JSON.parse(localStorage.getItem('pb-demo-config')));
  expect(saved.controls.spotifyClientId).toBe('cid-live');
  expect(saved.controls.profiles[0].actions).toEqual(['build', 'tests']);

  await page.goto('/settings/#pages');
  await expect(page.locator('#canvas .wb').first()).toBeVisible();
  const dropRes = await page.evaluate(() => {
    const stackEl = document.querySelector('#canvas .wb');
    const drop = (type) => {
      const dt = new DataTransfer();
      dt.setData('application/phonebox-widget-type', type);
      stackEl.dispatchEvent(new DragEvent('drop', { bubbles: true, cancelable: true, dataTransfer: dt }));
    };
    drop('pomodoro');
    drop('onair');
    const items = cfg.pages[0].widgets[0].options.widgets;
    return { count: items.length, id: items[11]?.id, focus: items[11]?.options?.focus };
  });
  expect(dropRes.count).toBe(12);
  expect(dropRes.id).toMatch(/^card-/);
  expect(dropRes.focus).toBe(25);
});

// Three hold buttons do not fit side by side in a small widget: they take as many rows as they need.
test('power buttons in a small widget do not lie on top of each other', async ({ page }) => {
  await page.setViewportSize({ width: 800, height: 360 });
  await page.goto('/panel/style.css');
  await page.evaluate(() => {
    localStorage.clear();
    localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [],
      pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'control', type: 'power-controls', x: 0, y: 0, w: 3, h: 2, options: {} }] }] }));
  });
  await page.goto('/panel/');
  const buttons = page.getByRole('button', { name: /Hold:/ });
  await expect(buttons).toHaveCount(3);
  const boxes = await buttons.evaluateAll((all) => all.map((b) => b.getBoundingClientRect().toJSON()));
  for (const [i, a] of boxes.entries()) {
    for (const b of boxes.slice(i + 1)) {
      const overlaps = a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1;
      expect(overlaps).toBe(false);
    }
  }
});

// A small widget has room for one button, so a drag that starts on a button has to scroll, and must not count as holding it.
test.describe('power buttons under a finger', () => {
  test.use({ hasTouch: true });

  test('a drag on a button scrolls to the others without firing it, and holding still fires', async ({ page }) => {
    await page.setViewportSize({ width: 800, height: 360 });
    await page.goto('/panel/style.css');
    await page.evaluate(() => {
      localStorage.clear();
      localStorage.setItem('pb-demo-config', JSON.stringify({ night: { enabled: false }, shortcuts: [], controls: { allowPower: true },
        pages: [{ id: 'controls', title: 'Controls', widgets: [{ id: 'control', type: 'power-controls', x: 0, y: 0, w: 3, h: 2, options: {} }] }] }));
    });
    await page.goto('/panel/');
    // the demo refuses power commands, so answer them here and keep what was asked
    await page.evaluate(() => {
      window.__power = [];
      const original = window.fetch;
      window.fetch = (url, init) => {
        const asked = new URL(url, location.href);
        const command = asked.pathname.match(/\/controls\/command\/(power(?:-arm)?)$/);
        if (!command) return original(url, init);
        window.__power.push(`${command[1]} ${asked.searchParams.get('id')}`);
        return Promise.resolve(new Response('{"ok":true,"lease":"test"}', { headers: { 'Content-Type': 'application/json' } }));
      };
    });
    const sleep = page.getByRole('button', { name: 'Hold: sleep' });
    await expect(sleep).toBeEnabled();
    const grid = page.locator('.deck-power-grid');
    const fired = () => page.evaluate(() => window.__power.filter((c) => c.startsWith('power ')));
    const cdp = await page.context().newCDPSession(page);
    const finger = (type, x, y) => cdp.send('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y }] });
    const middle = async (locator) => { const box = await locator.boundingBox(); return { x: box.x + box.width / 2, y: box.y + box.height / 2 }; };

    // drag up from the first button and rest the finger for longer than a hold takes
    const from = await middle(sleep);
    await finger('touchStart', from.x, from.y);
    for (let step = 1; step <= 8; step++) await finger('touchMove', from.x, from.y - step * 12);
    await page.waitForTimeout(2200);
    await finger('touchEnd');
    expect(await grid.evaluate((g) => g.scrollTop)).toBeGreaterThan(0);
    expect(await fired()).toEqual([]);

    // further drags reach the third button
    const shutdown = page.getByRole('button', { name: 'Hold: shutdown' });
    const room = await grid.boundingBox();
    for (let drag = 0; drag < 6; drag++) {
      const y = room.y + room.height - 8;
      await finger('touchStart', from.x, y);
      for (let step = 1; step <= 6; step++) await finger('touchMove', from.x, y - step * 10);
      await finger('touchEnd');
      await page.waitForTimeout(300);
    }
    await expect(shutdown).toBeInViewport({ ratio: 0.9 });
    expect(await fired()).toEqual([]);

    // a finger that stays put still runs the action
    const at = await middle(shutdown);
    await finger('touchStart', at.x, at.y);
    await expect.poll(fired, { timeout: 5000 }).toEqual(['power shutdown']);
    await finger('touchEnd');
  });
});

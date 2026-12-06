// Pet: a slime with eyes and a mouth that wobbles, breathes, blinks and pulls faces. It reacts to a tap and, through
// pet-mood.js, to what the computer is doing (AI sessions, load, GitHub CI, music and quotas). Drawn as one SVG whose
// attributes change every frame; the loop runs only while the widget is really on screen.
import { W } from '../registry.js';
import { D, I18n, approvals, curPage, eInk, gpusOf, haptic, idle, media, pages, playSound, quotaProviders } from '../main.js';
import { babbles, petMood, petOptions, readSignals } from './pet-mood.js';
import { babblePlan, playPlan, touchPlan } from './pet-voice.js';

const SVG_NS = 'http://www.w3.org/2000/svg';
const HEX = /^#[0-9a-f]{6}$/i;
const reducedMotion = typeof matchMedia === 'function' ? matchMedia('(prefers-reduced-motion: reduce)') : { matches: false };

// Each face as numbers the drawing eases towards, so one face melts into the next.
// browTilt: + = cross (inner ends down), - = worried (inner ends up). The fades (sweat, tear, zzz, hearts, phones) are 0–1.
const BASE = { mouthW: 12, mouthOpen: 1, smile: 3, browTilt: 0, browLift: 0, brow: 0, eyeH: 1, pupil: 1, cheek: 0,
  sweat: 0, tear: 0, zzz: 0, hearts: 0, phones: 0, nod: 0, jitter: 0, lookY: 0 };
const FACES = {
  idle: {},
  happy: { mouthW: 20, mouthOpen: 9, smile: 10, eyeH: 0.75, cheek: 0.6 },
  surprised: { mouthW: 9, mouthOpen: 12, smile: 0, browLift: 5, brow: 1, eyeH: 1.25, pupil: 0.7 },
  sad: { mouthW: 13, smile: -6, browTilt: -5, brow: 1, eyeH: 0.9, tear: 1, lookY: 0.4 },
  angry: { mouthW: 16, mouthOpen: 3, smile: -4, browTilt: 6, brow: 1, eyeH: 0.7, jitter: 1 },
  love: { mouthW: 16, mouthOpen: 5, smile: 8, eyeH: 0.85, cheek: 1, hearts: 1 },
  sleepy: { mouthW: 8, mouthOpen: 3, smile: 0, eyeH: 0.08, cheek: 0.2, zzz: 1, lookY: 0.3 },
  focused: { mouthW: 9, smile: 0, browTilt: 2, brow: 1, eyeH: 0.55, lookY: 0.5 },
  hot: { mouthW: 14, mouthOpen: 8, smile: -1, browTilt: -3, brow: 1, eyeH: 0.8, cheek: 1, sweat: 1, jitter: 0.35 },
  // something is playing (music, a podcast, a video): headphones on, eyes half closed, a calm smile and a slow nod
  headphones: { mouthW: 10, mouthOpen: 1, smile: 4, eyeH: 0.45, cheek: 0.3, phones: 1, nod: 1, lookY: 0.2 },
};

const face = (mood) => ({ ...BASE, ...(FACES[mood] || {}) });

// The drawing has no text from settings, the agent or the network: a fixed template, filled in with setAttribute.
const TEMPLATE = `<svg class="pet-svg" viewBox="10 46 180 138" preserveAspectRatio="xMidYMid meet" role="button" tabindex="0">
<defs><radialGradient cx="38%" cy="30%" r="75%"><stop offset="0"/><stop offset=".55"/><stop offset="1"/></radialGradient></defs>
<ellipse class="pt-shadow" cx="100" cy="172" rx="52" ry="7" fill="#000" opacity=".3"/>
<g class="pt-body"><path class="pt-drip"/><path class="pt-blob"/>
<ellipse class="pt-shine" rx="11" ry="6" fill="#fff" opacity=".45"/>
<ellipse class="pt-cheek" rx="7" ry="4" fill="#ff6b9a" opacity="0"/><ellipse class="pt-cheek" rx="7" ry="4" fill="#ff6b9a" opacity="0"/>
<g class="pt-eye"><ellipse class="pt-white" rx="9" ry="11" fill="#fff"/><circle class="pt-pupil" r="5"/><circle class="pt-glint" r="1.6" fill="#fff"/><path class="pt-heart" fill="#ff3b6b"/></g>
<g class="pt-eye"><ellipse class="pt-white" rx="9" ry="11" fill="#fff"/><circle class="pt-pupil" r="5"/><circle class="pt-glint" r="1.6" fill="#fff"/><path class="pt-heart" fill="#ff3b6b"/></g>
<path class="pt-brow" stroke-width="3" stroke-linecap="round" fill="none"/><path class="pt-brow" stroke-width="3" stroke-linecap="round" fill="none"/>
<path class="pt-mouth" fill="#3b0d1a" stroke-width="2.5" stroke-linejoin="round"/>
<path class="pt-tear" fill="#7dd3fc" opacity="0"/><path class="pt-sweat" fill="#bae6fd" opacity="0"/></g>
<g class="pt-phones" opacity="0"><path class="pt-band" fill="none" stroke-width="6" stroke-linecap="round"/>
<ellipse class="pt-cup" rx="9" ry="15"/><ellipse class="pt-cup" rx="9" ry="15"/>
<ellipse class="pt-pad" rx="4" ry="9"/><ellipse class="pt-pad" rx="4" ry="9"/></g>
<text class="pt-zzz" opacity="0">z</text></svg>`;

let seq = 0;

/** 'r,g,b' mixed towards white (f > 0) or black (f < 0). */
function shade(hex, f) {
  const n = parseInt(hex.slice(1), 16);
  const m = (v) => Math.round(f > 0 ? v + (255 - v) * f : v * (1 + f));
  return `rgb(${m(n >> 16)},${m((n >> 8) & 255)},${m(n & 255)})`;
}

/** A smooth closed curve through the points (Catmull-Rom as cubic Béziers). */
function closedPath(pts) {
  const n = pts.length, f = (v) => v.toFixed(1);
  let d = `M${f(pts[0][0])},${f(pts[0][1])}`;
  for (let i = 0; i < n; i++) {
    const p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
    d += `C${f(p1[0] + (p2[0] - p0[0]) / 6)},${f(p1[1] + (p2[1] - p0[1]) / 6)} ${f(p2[0] - (p3[0] - p1[0]) / 6)},${f(p2[1] - (p3[1] - p1[1]) / 6)} ${f(p2[0])},${f(p2[1])}`;
  }
  return d + 'Z';
}

/** What the panel knows right now, in the shape readSignals() takes. Every part may be missing. */
function rawSignals(opts) {
  const pc = D.state?.pc;
  const temps = gpusOf(D.state).map((g) => g?.temp).filter((v) => typeof v === 'number');
  let quotaMax = null;
  if (opts.reactQuota) for (const p of quotaProviders()) for (const l of p?.limits || []) if (typeof l?.percent === 'number') quotaMax = Math.max(quotaMax ?? 0, l.percent);
  return {
    sessions: D.work ? D.work.sessions || [] : undefined,
    approvalPending: approvals.length > 0,
    cpu: pc?.cpu,
    ram: pc?.ramTotalGb ? (pc.ramUsedGb / pc.ramTotalGb) * 100 : undefined,
    gpuTemp: temps.length ? Math.max(...temps) : undefined,
    prs: D.work?.github ? D.work.github.myPrs || [] : undefined,
    musicPlaying: media?.playing === true,
    quotaMax,
  };
}

W.pet = {
  needs: ['tick', 'state'],
  create(box, { o, page, w, at }) {
    const opts = petOptions(o);
    const body = HEX.test(o.color || '') ? o.color : '#4ade80';
    const ink = HEX.test(o.eyeColor || '') ? o.eyeColor : '#111111';
    const lips = HEX.test(o.mouthColor || '') ? o.mouthColor : '#111111';

    box.insertAdjacentHTML('beforeend', TEMPLATE);
    const svg = box.querySelector('.pet-svg');
    svg.setAttribute('aria-label', I18n?.tc?.('Pet') ?? 'Pet');
    const q = (s) => svg.querySelector(s), qa = (s) => [...svg.querySelectorAll(s)];
    const grad = q('radialGradient'), gid = `pet-g-${++seq}`;
    grad.id = gid;
    const stops = grad.querySelectorAll('stop');
    stops[0].setAttribute('stop-color', shade(body, 0.45));
    stops[1].setAttribute('stop-color', body);
    stops[2].setAttribute('stop-color', shade(body, -0.45));
    const blob = q('.pt-blob'), drip = q('.pt-drip'), shadow = q('.pt-shadow'), shine = q('.pt-shine');
    blob.setAttribute('fill', `url(#${gid})`);
    drip.setAttribute('fill', `url(#${gid})`);
    const eyes = qa('.pt-eye').map((g) => ({ white: g.querySelector('.pt-white'), pupil: g.querySelector('.pt-pupil'),
      glint: g.querySelector('.pt-glint'), heart: g.querySelector('.pt-heart') }));
    for (const e of eyes) e.pupil.setAttribute('fill', ink);
    const brows = qa('.pt-brow'), cheeks = qa('.pt-cheek');
    for (const b of brows) b.setAttribute('stroke', ink);
    const mouth = q('.pt-mouth'), tear = q('.pt-tear'), sweat = q('.pt-sweat'), zzz = q('.pt-zzz');
    mouth.setAttribute('stroke', lips);
    zzz.setAttribute('fill', shade(body, 0.5));
    const phones = q('.pt-phones'), band = q('.pt-band'), cups = qa('.pt-cup'), pads = qa('.pt-pad');
    band.setAttribute('stroke', '#2a2f38');
    for (const c of cups) c.setAttribute('fill', '#2a2f38');
    for (const p of pads) p.setAttribute('fill', shade(body, -0.2));

    // ---- mood
    const born = Date.now();
    let memory = null, signals = {}, mood = 'idle', reason = 'free';
    let touchAt = 0, touchMood = 'happy', activeAt = born, freeMood = 'idle', freeUntil = born + 12_000;
    // ---- its voice (the "sound" option, off by default): playSound() keeps quiet on the night screen
    // heard is what is going on under a tap's face too, so the face passing does not make it new again; due is a
    // babble for something that started under the tap's face, said once the face has passed
    // seenAt is the last update it had on screen: one on screen gets one every second (the tick), so a longer gap means
    // it was away (a page further than the next one gets no updates) and heard may be stale
    let babbledAt = 0, bloopedAt = 0, heard = 'free', due = null, seenAt = 0, wasOnScreen = null;
    // a sound can wait up to 3 s for the output to resume: by then the pet may be gone or off screen
    const voice = (plan) => {
      if (opts.sound && box.isConnected) playSound((ctx, lead) => (box.isConnected && shows() ? playPlan(ctx, plan, opts.soundVolume, lead) : 0));
    };
    const decide = () => {
      const now = Date.now();
      if (now >= freeUntil) {
        const pool = ['idle', 'idle', 'idle', 'happy', 'love'];
        freeMood = pool[Math.floor(Math.random() * pool.length)];
        freeUntil = now + 10_000 + Math.random() * 20_000;
      }
      const r = petMood({ ...signals, touchAt, touchMood, activeAt, freeMood }, opts, now);
      if (r.reason !== 'free' && r.reason !== 'sleep' && r.reason !== 'touch') activeAt = now;
      if (r.mood !== mood) {
        if (r.mood === 'happy' || r.mood === 'love') hopV -= 3;
        if (r.mood === 'surprised') { squishV -= 2.5; hopV -= 2; }
      }
      const changed = r.mood !== mood || r.reason !== reason;
      const under = r.reason === 'touch' ? petMood({ ...signals, touchAt: 0, activeAt, freeMood }, opts, now).reason : r.reason;
      const onScreen = shows();
      // Back from another page (or a stack card) is a fresh start: seenAt went stale while it was away, so a change
      // that starts just after the return must not look like one that was missed. Hidden updates keep heard current;
      // this only makes the first update after the return count as seen now, not as catch-up.
      if (onScreen && wasOnScreen === false) seenAt = now;
      wasOnScreen = onScreen;
      const followed = onScreen && now - seenAt < 2500;
      if (onScreen) seenAt = now;
      if (under !== heard) {
        // not for what was already going on when the panel opened, nor for what started while it was off screen
        due = now - born > 3000 && followed && babbles(heard, under, opts, babbledAt, now) ? under : null;
        heard = under;
      }
      if (due && r.reason !== 'touch') {
        // nor on a page nobody is looking at
        if (due === r.reason && shows()) { babbledAt = now; voice(babblePlan(r.mood, now)); }
        due = null;
      }
      mood = r.mood;
      reason = r.reason;
      box.dataset.mood = mood;
      box.dataset.reason = reason;
      if (changed) kick(true);
    };
    const read = () => {
      const r = readSignals(rawSignals(opts), memory);
      memory = r.memory;
      signals = r.signals;
      decide();
    };

    // ---- motion state (springs, gaze, blink) and the eased face
    let squish = 0, squishV = 0, hop = 0, hopV = 0, blink = 0, nextBlink = 1.5;
    let lookX = 0, lookY = 0, gazeX = 0, gazeY = 0, gazeUntil = 0;
    const cur = face('idle');

    const still = () => eInk || reducedMotion.matches;
    box.dataset.still = still() ? '1' : '0';

    const draw = (t, dt) => {
      const moving = !still();
      const target = face(mood);
      const k = moving ? Math.min(1, dt * 8) : 1;
      for (const key in cur) cur[key] += (target[key] - cur[key]) * k;

      if (moving) {
        squishV += (-squish * 90 - squishV * 9) * dt; squish += squishV * dt * 10;
        hopV += (-hop * 60 - hopV * 7) * dt; hop += hopV * dt * 10;
        nextBlink -= dt;
        if (nextBlink < 0) { blink = 1; nextBlink = 2 + Math.random() * 3; }
        blink = Math.max(0, blink - dt * 7);
      } else { squish = squishV = hop = hopV = blink = 0; }

      const sleepy = mood === 'sleepy';
      const breathe = moving ? Math.sin(t * (sleepy ? 1.2 : 2.2)) * (sleepy ? 0.035 : 0.025) : 0;
      const sy = 1 - squish * 0.25 + breathe, sx = 1 + squish * 0.3 - breathe * 0.8;
      const lift = Math.min(0, hop) * 14 + (moving ? Math.max(0, Math.sin(t * 5.2)) * 2.5 * cur.nod : 0);
      const jitter = moving ? Math.sin(t * 40) * 0.7 * cur.jitter : 0;
      const cx = 100 + jitter, base = 168, R = 56, H = 62;

      const pts = [];
      for (let i = 0; i < 16; i++) {
        const a = (i / 16) * Math.PI * 2;
        const wob = moving ? Math.sin(a * 3 + t * 2.1) * 2.2 + Math.sin(a * 5 - t * 3.3) * 1.4 + Math.sin(a * 9 + t * 25) * 1.2 * cur.jitter : 0;
        const x = Math.cos(a) * (R + wob) * sx;
        let y = Math.sin(a) * (H + wob) * sy;
        if (y > 0) y *= 0.55; // a flat-ish bottom: it sits on the floor
        pts.push([cx + x, base - H * 0.55 * sy + y + lift]);
      }
      blob.setAttribute('d', closedPath(pts));
      const dl = 6 + (moving ? Math.sin(t * 1.3) * 3 : 0) + squish * 6, dx = cx + R * 0.62 * sx, dy = base - 12 + lift;
      drip.setAttribute('d', `M${(dx - 6).toFixed(1)},${(dy - 10).toFixed(1)} Q${(dx - 5).toFixed(1)},${(dy + dl).toFixed(1)} ${dx.toFixed(1)},${(dy + dl + 3).toFixed(1)} Q${(dx + 5).toFixed(1)},${(dy + dl).toFixed(1)} ${(dx + 6).toFixed(1)},${(dy - 10).toFixed(1)}Z`);
      shadow.setAttribute('rx', (52 * sx * (1 + lift / 60)).toFixed(1));
      shadow.setAttribute('cx', (100 + jitter).toFixed(1));

      // gaze: a finger on the widget, else darting while an AI waits, else ahead with the face's own tilt
      let gx = 0, gy = cur.lookY;
      if (Date.now() < gazeUntil) { gx = gazeX; gy = gazeY; }
      else if (reason === 'ai-waiting' && moving) gx = Math.sin(t * 2.5) > 0 ? 0.9 : -0.9;
      const lk = moving ? Math.min(1, dt * 6) : 1;
      lookX += (gx - lookX) * lk; lookY += (gy - lookY) * lk;

      const faceY = base - H * 0.62 * sy + lift, faceX = cx + lookX * 6;
      const shut = 1 - Math.sin(blink * Math.PI);
      shine.setAttribute('cx', (faceX - 26).toFixed(1));
      shine.setAttribute('cy', (faceY - 26).toFixed(1));
      shine.setAttribute('transform', `rotate(-25 ${(faceX - 26).toFixed(1)} ${(faceY - 26).toFixed(1)})`);
      eyes.forEach((e, i) => {
        const side = i ? 1 : -1, ex = faceX + side * 20 * sx, ey = faceY - 6 + lookY * 3;
        const eh = 11 * cur.eyeH * shut * (1 - cur.hearts);
        e.white.setAttribute('cx', ex.toFixed(1)); e.white.setAttribute('cy', ey.toFixed(1));
        e.white.setAttribute('ry', Math.max(0.6, eh).toFixed(2));
        e.white.setAttribute('rx', (9 * (1 + (cur.browLift / 5) * 0.1)).toFixed(2));
        e.white.setAttribute('opacity', cur.hearts > 0.95 ? '0' : '1');
        const pr = eh > 3 ? Math.min(5, eh * 0.6) * cur.pupil : 0;
        const px = ex + lookX * 3, py = ey + lookY * 3;
        e.pupil.setAttribute('cx', px.toFixed(1)); e.pupil.setAttribute('cy', py.toFixed(1)); e.pupil.setAttribute('r', pr.toFixed(2));
        e.glint.setAttribute('cx', (px + 1.8).toFixed(1)); e.glint.setAttribute('cy', (py - 2).toFixed(1)); e.glint.setAttribute('r', pr > 2 ? '1.6' : '0');
        const hs = cur.hearts * (1 + (moving ? Math.sin(t * 8) * 0.12 : 0));
        e.heart.setAttribute('d', hs < 0.05 ? '' : `M${ex},${ey + 6 * hs} C${ex - 12 * hs},${ey - 2 * hs} ${ex - 6 * hs},${ey - 11 * hs} ${ex},${ey - 4 * hs} C${ex + 6 * hs},${ey - 11 * hs} ${ex + 12 * hs},${ey - 2 * hs} ${ex},${ey + 6 * hs}Z`);
        const by = ey - 15 - cur.browLift * 0.6, tilt = cur.browTilt * -side;
        brows[i].setAttribute('d', `M${(ex - 7).toFixed(1)},${(by - tilt * 0.5).toFixed(1)} L${(ex + 7).toFixed(1)},${(by + tilt * 0.5).toFixed(1)}`);
        brows[i].setAttribute('opacity', cur.brow.toFixed(2));
        cheeks[i].setAttribute('cx', (ex + side * 7).toFixed(1)); cheeks[i].setAttribute('cy', (ey + 12).toFixed(1));
        cheeks[i].setAttribute('opacity', (cur.cheek * 0.8).toFixed(2));
      });

      const mx = faceX, my = faceY + 16 + lookY * 2, w = cur.mouthW * sx, s = cur.smile;
      const pant = mood === 'hot' && moving ? 0.6 + Math.sin(t * 9) * 0.4 : sleepy && moving ? 0.6 + Math.sin(t * 1.2) * 0.4 : 1;
      const open = cur.mouthOpen * pant;
      mouth.setAttribute('d', `M${(mx - w).toFixed(1)},${(my - s * 0.4).toFixed(1)} Q${mx.toFixed(1)},${(my + s * 0.6).toFixed(1)} ${(mx + w).toFixed(1)},${(my - s * 0.4).toFixed(1)} Q${mx.toFixed(1)},${(my + s * 0.6 + open * 1.6).toFixed(1)} ${(mx - w).toFixed(1)},${(my - s * 0.4).toFixed(1)}Z`);

      // a tear running down from the left eye, sweat from the top of the head: each slides and starts again
      const drop = (el, x, y, fade, p) => {
        el.setAttribute('opacity', (fade * (1 - p)).toFixed(2));
        el.setAttribute('d', fade < 0.05 ? '' : `M${x.toFixed(1)},${(y - 4).toFixed(1)} Q${(x + 3.5).toFixed(1)},${(y + 2).toFixed(1)} ${x.toFixed(1)},${(y + 4).toFixed(1)} Q${(x - 3.5).toFixed(1)},${(y + 2).toFixed(1)} ${x.toFixed(1)},${(y - 4).toFixed(1)}Z`);
      };
      const tp = moving ? (t * 0.7) % 1 : 0.3, sp = moving ? (t * 0.9) % 1 : 0.3;
      drop(tear, faceX - 26 * sx, faceY + 2 + tp * 20, cur.tear, tp);
      drop(sweat, faceX + 34 * sx, faceY - 34 + sp * 22, cur.sweat, sp);

      const zp = moving ? (t * 0.6) % 1 : 0.3;
      zzz.setAttribute('x', (cx + 40 + zp * 14).toFixed(1));
      zzz.setAttribute('y', (base - H * 1.1 - zp * 24 + lift).toFixed(1));
      zzz.setAttribute('font-size', (10 + zp * 10).toFixed(1));
      zzz.setAttribute('opacity', (cur.zzz * (1 - zp)).toFixed(2));

      // headphones: they slide down onto the head as they fade in, the band over the top, a cup on each side
      const hp = cur.phones;
      phones.setAttribute('opacity', (hp < 0.02 ? 0 : Math.min(1, hp * 1.4)).toFixed(2));
      if (hp >= 0.02) {
        const slide = (1 - hp) * 22, top = base - H * 1.55 * sy + lift - slide, cy = faceY - 2 - slide;
        const lx = cx - (R - 3) * sx, rx = cx + (R - 3) * sx;
        band.setAttribute('d', `M${lx.toFixed(1)},${(cy - 10).toFixed(1)} C${(lx + 4).toFixed(1)},${(top - 13).toFixed(1)} ${(rx - 4).toFixed(1)},${(top - 13).toFixed(1)} ${rx.toFixed(1)},${(cy - 10).toFixed(1)}`);
        [lx, rx].forEach((x, i) => {
          cups[i].setAttribute('cx', x.toFixed(1)); cups[i].setAttribute('cy', cy.toFixed(1));
          pads[i].setAttribute('cx', (x + (i ? -5 : 5)).toFixed(1)); pads[i].setAttribute('cy', cy.toFixed(1));
        });
      }
    };

    // ---- the loop: only while the widget is really visible (as Spectrum bars: not on a neighbouring page, under the
    // night screen, in a hidden Smart Stack card, or on a panel nobody can see)
    const shows = () => !idle() && !document.body.classList.contains('night') && box.isConnected
      && pages[curPage] === page && !box.closest('.stack-item:not(.active)');
    let raf = 0, last = 0, lastDrawn = 0, avg = 16;
    const step = (now) => {
      raf = 0;
      if (!shows() || still()) { last = 0; box.dataset.running = '0'; return; }
      const dt = last ? Math.min(0.05, (now - last) / 1000) : 0;
      last = now;
      if (dt) avg = avg * 0.9 + dt * 1000 * 0.1;
      // a slow phone (frames over ~25 ms) draws at 30 fps rather than falling behind every frame
      if (avg <= 25 || now - lastDrawn >= 33) { draw(now / 1000, lastDrawn ? Math.min(0.05, (now - lastDrawn) / 1000) : dt); lastDrawn = now; }
      box.dataset.running = '1';
      raf = requestAnimationFrame(step);
    };
    function kick(changed = false) {
      box.dataset.still = still() ? '1' : '0';
      if (!box.isConnected) return;
      if (still()) { if (changed || box.dataset.running !== 'still') { draw(0, 0); box.dataset.running = 'still'; } return; }
      if (!raf && shows()) { lastDrawn = 0; raf = requestAnimationFrame(step); }
    }
    const watch = setInterval(() => { if (!box.isConnected) clearInterval(watch); else kick(); }, 1000);

    // ---- touch: a squish, a face, and the eyes follow the finger while it is down
    const gazeAt = (e) => {
      const r = svg.getBoundingClientRect();
      if (!r.width || !r.height) return;
      gazeX = Math.max(-1, Math.min(1, ((e.clientX - r.left) / r.width - 0.5) * 2));
      gazeY = Math.max(-1, Math.min(1, ((e.clientY - r.top) / r.height - 0.5) * 2));
      gazeUntil = Date.now() + 1200;
    };
    let down = false;
    // a tap, or Enter or Space on the focused pet: the same squish and face
    const poke = () => {
      haptic();
      squishV += 4.5;
      const r = Math.random();
      touchMood = mood === 'sleepy' ? 'surprised' : r < 0.5 ? 'happy' : r < 0.8 ? 'love' : 'surprised';
      touchAt = Date.now();
      decide();
      kick(true);
      // a quick run of taps makes one sound at a time, not a buzz
      if (touchAt - bloopedAt > 150) { bloopedAt = touchAt; voice(touchPlan(touchMood)); }
    };
    svg.addEventListener('pointerdown', (e) => { down = true; gazeAt(e); poke(); });
    // a screen reader's "activate" arrives as a click with no pointer behind it (detail 0); a real tap's click
    // (detail 1 or more) was already handled on pointerdown
    svg.addEventListener('click', (e) => { if (e.detail === 0) poke(); });
    svg.addEventListener('keydown', (e) => {
      if (e.key !== 'Enter' && e.key !== ' ') return;
      e.preventDefault(); // Space would scroll
      if (!e.repeat) poke();
    });
    svg.addEventListener('pointermove', (e) => { if (down) gazeAt(e); });
    const up = () => { down = false; };
    svg.addEventListener('pointerup', up);
    svg.addEventListener('pointercancel', up);

    draw(0, 0);
    read();
    kick(true);

    const needs = ['tick', 'state'];
    if (opts.reactAi || opts.reactCi) needs.push('work');
    // quotas makes the panel load them; media makes the agent read the players while the pet is on screen
    if (opts.reactQuota) needs.push('quotas');
    if (opts.reactMusic) needs.push('media');
    return { needs, update: read };
  },
};

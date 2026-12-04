// M3 WebGL smoke test: the shipped build ignores ?qa; on the QA build (DW_QA): desktop flow with deploy hints, a mid-battle
// Rally that replays to the same hash, readable loss reasons, real-clock touch taps, a phone-sized layout, and per-isle
// determinism against the pure sim's hashes.
// Usage: NODE_PATH=<dir with puppeteer-core> node Tools/qa/webgl_smoke.mjs [qaBaseUrl] [shotDir]   (SHIP=<shipped build url>)
// Needs Chrome at /usr/bin/google-chrome (override with CHROME). Exits non-zero on any failure.
import { createRequire } from 'module';
import fs from 'fs';
const puppeteer = createRequire(import.meta.url)('puppeteer-core');

const BASE = process.argv[2] || 'http://localhost:8814/';
const SHIP = process.env.SHIP || 'http://localhost:8813/';
const SHOTS = process.argv[3] || '/workspace/dino-worlds-reboot-previews';
const HOLD = 350;
const TAP_HOLD = +(process.env.TAP_HOLD || 300); // M2 dropped presses >= 250 ms on slow frames; M3 taps use the browser clock // ms each key/tap is held so Unity's frame loop always sees it
// Expected results from the engine-free sim (EditMode Presets tests use the same table).
const EXPECT = [
  { isle: 0, preset: 'strong', outcome: 'Win', hash: '5ddb15e2838c28a6' },
  { isle: 1, preset: 'strong', outcome: 'Win', hash: '0b03053c29d99c45' },
  { isle: 2, preset: 'strong', outcome: 'Win', hash: '869e07a902ee5924' },
  { isle: 3, preset: 'strong', outcome: 'Win', hash: '086fad863f83d1a1' },
  { isle: 0, preset: 'short', outcome: 'LoseTimeUp', hash: 'ff46a70bfa1fbc9a' },
  { isle: 3, preset: 'weak', outcome: 'Lose' },
];
const STRONG0 = 'slot0:AVV slot1:AVV slot2:AVV';
const ONLY = process.env.SMOKE_ONLY || ''; // e.g. SMOKE_ONLY=touch to rerun one section
const run = (name) => !ONLY || ONLY.split(',').includes(name);

fs.mkdirSync(SHOTS, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
let failed = 0;
function check(name, ok, detail = '') {
  results.push(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ' - ' + detail : ''}`);
  if (!ok) failed++;
  console.log(results[results.length - 1]);
}

const browser = await puppeteer.launch({
  executablePath: process.env.CHROME || '/usr/bin/google-chrome',
  headless: 'new',
  args: ['--no-sandbox', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--window-size=1280,860'],
  defaultViewport: { width: 1280, height: 860 },
});

const PHONE_UA = 'Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.0 Mobile/15E148 Safari/604.1';
async function open(query, touch = false, base = BASE, phone = null) {
  const page = await browser.newPage();
  if (phone) { await page.setUserAgent(PHONE_UA); await page.setViewport({ width: phone.w, height: phone.h, deviceScaleFactor: phone.dpr, isMobile: true, hasTouch: true }); }
  else if (touch) await page.setViewport({ width: 1280, height: 860, hasTouch: true });
  const ctx = { page, logs: [], errors: [], ui: new Map() };
  page.on('console', (m) => {
    const t = m.text().trim();
    ctx.logs.push(t);
    if (m.type() === 'error') ctx.errors.push(t);
    if (/not loaded yet/.test(t)) ctx.audioInfo = (ctx.audioInfo || 0) + 1;
    const u = /^DW:UI (\S+) ([\d.]+) ([\d.]+) ([01])$/.exec(t);
    if (u) ctx.ui.set(u[1], { fx: +u[2], fy: +u[3], on: u[4] === '1' });
  });
  page.on('pageerror', (e) => ctx.errors.push('pageerror: ' + e.message));
  page.on('requestfailed', (r) => ctx.errors.push('requestfailed: ' + r.url()));
  await page.goto(base + query, { waitUntil: 'load', timeout: 120000 });
  ctx.cdp = await page.target().createCDPSession();
  return ctx;
}
async function waitLog(ctx, re, ms, from = 0) {
  const t0 = Date.now();
  while (Date.now() - t0 < ms) {
    for (let i = from; i < ctx.logs.length; i++) if (re.test(ctx.logs[i])) return ctx.logs[i];
    await sleep(200);
  }
  return null;
}
async function canvas(ctx) {
  return ctx.page.evaluate(() => { const r = document.querySelector('#unity-canvas').getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; });
}
async function shot(ctx, name) {
  const b = await canvas(ctx);
  await ctx.page.screenshot({ path: `${SHOTS}/m3-${name}.png`, clip: { x: b.x, y: b.y, width: b.w, height: b.h } });
}
async function key(ctx, k) { await ctx.page.keyboard.down(k); await sleep(HOLD); await ctx.page.keyboard.up(k); await sleep(150); }
async function point(ctx, fx, fy) { const b = await canvas(ctx); return { x: b.x + fx * b.w, y: b.y + fy * b.h }; }
async function click(ctx, fx, fy) {
  const p = await point(ctx, fx, fy);
  await ctx.page.mouse.move(p.x, p.y); await sleep(80);
  await ctx.page.mouse.down(); await sleep(HOLD); await ctx.page.mouse.up(); await sleep(250);
}
// Each event carries its input timestamp, like real hardware: CDP only resolves after the (slow, headless) renderer has
// handled the previous event, so without it a 300 ms press would reach the page as ~1 s.
let touchClock = 0;
async function touches(ctx, type, pts, dtMs = 0) {
  const now = Date.now() / 1000;
  touchClock = type === 'touchStart' || dtMs === 0 ? Math.max(now, touchClock + 0.001) : touchClock + dtMs / 1000;
  await ctx.cdp.send('Input.dispatchTouchEvent', { type, timestamp: touchClock, touchPoints: pts.map((p, i) => ({ x: p.x, y: p.y, id: i, radiusX: 4, radiusY: 4, force: 1 })) });
}
async function tap(ctx, fx, fy) {
  const p = await point(ctx, fx, fy);
  if (process.env.SMOKE_DEBUG) ctx.logs.push(`DW:TOUCH (smoke) tap at ${Math.round(p.x)},${Math.round(p.y)}`);
  await touches(ctx, 'touchStart', [p]); await sleep(TAP_HOLD); await touches(ctx, 'touchEnd', [], TAP_HOLD); await sleep(800); // slow headless frames: keep taps in separate frames
}
async function drag(ctx, a, b, steps = 12) {
  const p0 = await point(ctx, a[0], a[1]), p1 = await point(ctx, b[0], b[1]);
  await touches(ctx, 'touchStart', [p0]);
  for (let i = 1; i <= steps; i++) { await sleep(40); await touches(ctx, 'touchMove', [{ x: p0.x + (p1.x - p0.x) * i / steps, y: p0.y + (p1.y - p0.y) * i / steps }]); }
  await sleep(120); await touches(ctx, 'touchEnd', []); await sleep(300);
}
async function pinch(ctx, cx, cy, from, to, steps = 12) {
  const c = await point(ctx, cx, cy);
  const at = (d) => [{ x: c.x - d, y: c.y }, { x: c.x + d, y: c.y }];
  await touches(ctx, 'touchStart', at(from));
  for (let i = 1; i <= steps; i++) { await sleep(40); await touches(ctx, 'touchMove', at(from + (to - from) * i / steps)); }
  await sleep(120); await touches(ctx, 'touchEnd', []); await sleep(300);
}
// press a UI button by its QA id (positions come from the game's own DW:UI log)
async function button(ctx, id, how = 'click') {
  const b = await waitFor(() => ctx.ui.get(id), 8000);
  if (!b) { check(`button ${id} visible`, false); return false; }
  if (how === 'tap') await tap(ctx, b.fx, b.fy); else await click(ctx, b.fx, b.fy);
  return true;
}
async function waitFor(fn, ms) { const t0 = Date.now(); while (Date.now() - t0 < ms) { const v = fn(); if (v) return v; await sleep(150); } return null; }
function slots(ctx, from) { const m = new Map(); for (let i = from; i < ctx.logs.length; i++) { const s = /^DW:SLOT (\d+) ([\d.]+) ([\d.]+)/.exec(ctx.logs[i]); if (s) m.set(+s[1], [+s[2], +s[3]]); } return m; }
function field(line, name) { const m = new RegExp(`\\b${name}=(\\S+)`).exec(line || ''); return m ? m[1] : null; }
function noErrors(ctx, name) {
  check(`${name}: zero console errors`, ctx.errors.length === 0, ctx.errors.slice(0, 3).join(' | ') || (ctx.audioInfo ? `(info: Unity audio runtime logged "not loaded yet" x${ctx.audioInfo}, a log not an error)` : ''));
}

// Build a plan on the deploy screen: tap/click shore slots then add dinos per craft.
async function buildPlan(ctx, how, plan, sinceIdx) {
  const sl = await waitFor(() => { const m = slots(ctx, sinceIdx); return m.size ? m : null; }, 20000);
  if (!sl) { check('slot positions logged', false); return; }
  for (const [slot, load] of plan) {
    const [fx, fy] = sl.get(slot);
    if (how === 'tap') await tap(ctx, fx, fy); else await click(ctx, fx, fy);
    for (const ch of load) {
      if (how === 'tap') await button(ctx, `raid.add.${ch}`, 'tap');
      else await key(ctx, String('VADT'.indexOf(ch) + 1));
    }
  }
}

// ---------- 1. shipped build: plain load, and ?qa is ignored ----------
if (run('plain')) {
  const ctx = await open('', false, SHIP);
  await sleep(12000);
  await shot(ctx, 'ship-home');
  check('shipped: no DW: QA logs without ?qa', !ctx.logs.some((l) => l.startsWith('DW:')));
  noErrors(ctx, 'shipped plain');
  await ctx.page.close();
  const q = await open('?qa&isle=3&preset=strong&autostart&speed=8&grant=99999,999', false, SHIP);
  await sleep(20000);
  await shot(q, 'ship-qa-ignored');
  const dw = q.logs.filter((l) => l.startsWith('DW:'));
  check('shipped: ?qa hooks compiled out (no DW: logs, no jump, no grant)', dw.length === 0, dw.slice(0, 3).join(' | '));
  noErrors(q, 'shipped ?qa');
  await q.page.close();
}

// ---------- 2. desktop flow ----------
if (run('desktop')) {
  const ctx = await open('?qa&speed=4');
  check('desktop: home screen', !!(await waitLog(ctx, /^DW:UI-END Home/, 90000)));
  await sleep(1500);
  await shot(ctx, 'home');
  let n = ctx.logs.length;
  await button(ctx, 'home.build.Workshop');
  const built = await waitLog(ctx, /^DW:ECON .*workshop=1/, 6000, n);
  check('desktop: Workshop built and economy logged', !!built, built || '');
  await shot(ctx, 'home-workshop');
  n = ctx.logs.length;
  await button(ctx, 'home.raid');
  check('desktop: map opens', !!(await waitLog(ctx, /^DW:SCREEN Map/, 6000, n)));
  await sleep(800);
  await shot(ctx, 'map');
  check('desktop: isle 1 locked before first clear', ctx.ui.get('map.isle1') && !ctx.ui.get('map.isle1').on);
  n = ctx.logs.length;
  await button(ctx, 'map.isle0');
  check('desktop: raid isle 0 opens', !!(await waitLog(ctx, /^DW:SCREEN Raid isle=0/, 8000, n)));
  await sleep(1000);
  await key(ctx, 'Space');
  const ref = await waitLog(ctx, /^DW:REFUSED/, 3000, n);
  check('desktop: START refused with feedback on empty plan', /NoCraft/.test(ref || ''), ref || 'none');
  await shot(ctx, 'refused');
  await buildPlan(ctx, 'click', [[0, 'AVV'], [1, 'AVV'], [2, 'AVV']], n);
  await sleep(600);
  await shot(ctx, 'hints');
  n = ctx.logs.length;
  await key(ctx, 'Space');
  const battleLine = await waitLog(ctx, /^DW:PHASE Battle/, 5000, n);
  const battleIdx = ctx.logs.indexOf(battleLine);
  check('desktop: battle starts', !!battleLine);
  await waitLog(ctx, /^DW:TICK t=(2|3)\d/, 60000, n);
  await key(ctx, 'p');
  const p1 = await waitLog(ctx, /^DW:PAUSE 1/, 3000, n);
  await sleep(500);
  await shot(ctx, 'pause');
  await key(ctx, 'p');
  check('desktop: pause overlay toggles', !!p1 && !!(await waitLog(ctx, /^DW:PAUSE 0/, 3000, n)));
  await waitLog(ctx, /^DW:TICK t=(5|6)\d/, 60000, n);
  await shot(ctx, 'battle');
  const res = await waitLog(ctx, /^DW:RESULT/, 180000, n);
  const secs = +field(res, 'seconds');
  check('desktop: isle 0 strong plan wins in 40-150 s', field(res, 'outcome') === 'Win' && secs >= 40 && secs <= 150, res || 'no result');
  check('desktop: first clear reward', field(res, 'first') === '1');
  check('desktop: hand-built plan matches preset and hash', (res || '').includes('plan=' + STRONG0) && field(res, 'hash') === EXPECT[0].hash, `hash=${field(res, 'hash')}`);
  n = ctx.logs.length;
  for (let i = 0; i < 6; i++) { await key(ctx, i % 2 ? 'Enter' : 'Space'); }
  await sleep(1200);
  check('desktop: Space/Enter mashing does not leave the result screen', !ctx.logs.slice(n).some((l) => /^DW:PHASE Deploy|^DW:SCREEN/.test(l)));
  await shot(ctx, 'result');
  n = ctx.logs.length;
  await key(ctx, 'c');
  check('desktop: C resets camera', !!(await waitLog(ctx, /^DW:CAM reset/, 3000, n)));
  await button(ctx, 'result.home');
  check('desktop: result HOME returns home', !!(await waitLog(ctx, /^DW:SCREEN Home/, 5000, n)));
  const loot = await waitLog(ctx, /^DW:ECON .*cleared=1000/, 5000, battleIdx);
  check('desktop: loot banked and isle 0 cleared', !!loot, loot || ctx.logs.filter((l) => l.startsWith('DW:ECON')).slice(-2).join(' / '));
  n = ctx.logs.length;
  await key(ctx, 'm');
  await waitLog(ctx, /^DW:UI-END Map/, 5000, n);
  await sleep(500);
  check('desktop: isle 1 unlocked after clear', !!(ctx.ui.get('map.isle1') || {}).on);
  await shot(ctx, 'map-unlocked');
  check('desktop: both music loops started', ctx.logs.filter((l) => l.startsWith('DW:MUSIC start')).length === 2);
  noErrors(ctx, 'desktop');
  await ctx.page.close();
}

// ---------- 3. touch flow ----------
if (run('touch')) {
  const ctx = await open('?qa&speed=4', true);
  check('touch: home screen', !!(await waitLog(ctx, /^DW:UI-END Home/, 90000)));
  await sleep(1500);
  let n = ctx.logs.length;
  await button(ctx, 'home.raid', 'tap');
  check('touch: tap opens map', !!(await waitLog(ctx, /^DW:SCREEN Map/, 6000, n)));
  await sleep(600);
  n = ctx.logs.length;
  await button(ctx, 'map.isle0', 'tap');
  check('touch: tap opens isle 0', !!(await waitLog(ctx, /^DW:SCREEN Raid isle=0/, 8000, n)));
  await sleep(1000);
  await buildPlan(ctx, 'tap', [[0, 'AVV'], [1, 'AVV'], [2, 'AVV']], n);
  await sleep(500);
  // REMOVE CRAFT (touch has no Delete key): pull the selected craft 3, then place it again
  await button(ctx, 'raid.craft2', 'tap'); // select the third craft explicitly
  await sleep(400);
  const before = ctx.logs.length;
  await button(ctx, 'raid.pull', 'tap');
  await sleep(500);
  const pulled = await waitLog(ctx, /^DW:UI-END Raid/, 4000, before);
  check('touch: REMOVE CRAFT pulls the selected craft', !!pulled && !ctx.logs.slice(before).some((l) => /^DW:UI raid\.craft2 /.test(l)), pulled || 'no UI change');
  await buildPlan(ctx, 'tap', [[2, 'AVV']], n);
  await sleep(500);
  await shot(ctx, 'touch-deploy');
  n = ctx.logs.length;
  await drag(ctx, [0.55, 0.45], [0.40, 0.30]);
  const dl = await waitLog(ctx, /^DW:CAM gesture drag/, 3000, n);
  check('touch: one-finger drag pans', !!dl, dl || 'none');
  n = ctx.logs.length;
  await pinch(ctx, 0.5, 0.45, 60, 220);
  const pl = await waitLog(ctx, /^DW:CAM gesture pinch/, 3000, n);
  check('touch: two-finger pinch zooms', !!pl, pl || 'none');
  await sleep(400);
  await shot(ctx, 'touch-pinched');
  n = ctx.logs.length;
  await button(ctx, 'cam.reset', 'tap');
  check('touch: RE-CENTRE button resets camera', !!(await waitLog(ctx, /^DW:CAM reset/, 3000, n)));
  n = ctx.logs.length;
  await button(ctx, 'raid.start', 'tap');
  let started = await waitLog(ctx, /^DW:PHASE Battle/, 5000, n);
  const diag = ctx.logs.slice(n).filter((l) => /^DW:(TAP|TOUCH|REFUSED)/.test(l)).join(' / ');
  check('touch: START tap begins battle', !!started, started ? '' : diag + ` start=${JSON.stringify(ctx.ui.get('raid.start'))}`);
  const res = await waitLog(ctx, /^DW:RESULT/, 180000, n);
  check('touch: plan and hash identical to desktop/sim', (res || '').includes('plan=' + STRONG0) && field(res, 'hash') === EXPECT[0].hash, res || 'no result');
  await sleep(1200);
  await shot(ctx, 'touch-result');
  n = ctx.logs.length;
  await button(ctx, 'result.retry', 'tap');
  check('touch: RETRY returns to deploy with the plan kept', !!(await waitLog(ctx, /^DW:PHASE Deploy/, 5000, n)));
  check('touch: retry re-centres camera', !!(await waitLog(ctx, /^DW:CAM reset/, 3000, n)));
  await sleep(800);
  n = ctx.logs.length;
  await button(ctx, 'raid.home', 'tap');
  check('touch: deploy HOME asks first', !!(await waitLog(ctx, /^DW:LEAVE armed/, 4000, n)) && !ctx.logs.slice(n).some((l) => /^DW:SCREEN Home/.test(l)));
  await sleep(300);
  await button(ctx, 'raid.home', 'tap');
  check('touch: second HOME tap returns home', !!(await waitLog(ctx, /^DW:SCREEN Home/, 5000, n)));
  const taps = ctx.logs.filter((l) => /^DW:TAP /.test(l));
  check(`touch: ${TAP_HOLD} ms presses count as taps on the browser clock`, taps.length >= 10 && taps.every((l) => /clock=real/.test(l)), `${taps.length} taps, e.g. ${taps[0] || '-'}`);
  await sleep(1500);
  if (process.env.SMOKE_DEBUG) console.log(ctx.logs.filter((l) => /^DW:(TAP|TOUCH|SCREEN|UI-END|REFUSED|CAM)/.test(l)).join('\n'));
  noErrors(ctx, 'touch');
  await ctx.page.close();
}

// ---------- 4. Rally Call mid-battle, then replay the logged input to the same hash ----------
async function rallyOnHeart(ctx, how, from) {
  await waitLog(ctx, /^DW:RALLY-READY/, 120000, from);
  await waitLog(ctx, /^DW:HEART /, 5000, from);
  const hl = ctx.logs.slice(from).find((l) => /^DW:HEART /.test(l)) || '';
  const m = /^DW:HEART ([\d.]+) ([\d.]+)/.exec(hl);
  for (let i = 0; m && i < 4; i++) {
    const k = ctx.logs.length;
    if (how === 'tap') await tap(ctx, +m[1], +m[2]); else await click(ctx, +m[1], +m[2]);
    const r = await waitLog(ctx, /^DW:RALLY tick=/, 4000, k);
    if (r) return r;
  }
  console.log('  rally debug: ' + ctx.logs.slice(from).filter((l) => /^DW:(RALLY|HEART|TAP|PAUSE|CAM|RT 2)/.test(l)).slice(-14).join(' || '));
  return null;
}
let rallyInputs = null, rallyHash = null;
if (run('rally')) {
  const ctx = await open('?qa&isle=0&preset=short&speed=2&scenery=3');
  await waitLog(ctx, /^DW:QA jump/, 90000);
  await waitLog(ctx, /^DW:SLOT 0/, 10000);
  await sleep(1200);
  let n = ctx.logs.length;
  for (let tries = 0; tries < 4; tries++) { await key(ctx, 'Space'); if (await waitLog(ctx, /^DW:PHASE Battle/, 6000, n)) break; }
  const r = await rallyOnHeart(ctx, 'click', n);
  check('rally: a click on the Roost Heart rallies the flock', !!r && /kind=RoostHeart/.test(r), r || 'no DW:RALLY');
  await sleep(700);
  await shot(ctx, 'rally');
  const res = await waitLog(ctx, /^DW:RESULT/, 240000, n);
  rallyInputs = field(res, 'inputs'); rallyHash = field(res, 'hash');
  check('rally: the result logs the tick-stamped input', !!rallyInputs && rallyInputs !== '-' && /^\d+:R:\d+,\d+/.test(rallyInputs), res || 'no result');
  check('rally: the rally turns the Driftwood timeout preset into a win', field(res, 'outcome') === 'Win', field(res, 'outcome') || '');
  noErrors(ctx, 'rally');
  await ctx.page.close();
  if (rallyInputs && rallyInputs !== '-') {
    const rp = await open(`?qa&isle=0&preset=short&speed=6&scenery=4&replay=${encodeURIComponent(rallyInputs)}`);
    await waitLog(rp, /^DW:QA jump/, 90000);
    await waitLog(rp, /^DW:SLOT 0/, 10000);
    await sleep(1200);
    let k = rp.logs.length;
    for (let tries = 0; tries < 4; tries++) { await key(rp, 'Space'); if (await waitLog(rp, /^DW:PHASE Battle/, 6000, k)) break; }
    const rr = await waitLog(rp, /^DW:RESULT/, 240000, k);
    check('rally: replaying the log gives the same hash', field(rr, 'hash') === rallyHash && field(rr, 'inputs') === rallyInputs, `live ${rallyHash} replay ${field(rr, 'hash')}`);
    noErrors(rp, 'rally replay');
    await rp.page.close();
  }
}

// ---------- 5. phone: landscape phone viewport, bigger UI, tap to rally ----------
if (run('phone')) {
  const ctx = await open('?qa&speed=3', true, BASE, { w: 844, h: 390, dpr: 2 });
  const home = await waitLog(ctx, /^DW:UI-END Home/, 120000);
  const sc = +field(home, 'scale'), dpr = +field(home, 'dpr');
  check('phone: phone layout at 844x390 css', field(home, 'phone') === '1' && sc / dpr >= 0.8, home || 'no UI');
  await sleep(1500);
  await shot(ctx, 'phone-home');
  let n = ctx.logs.length;
  await button(ctx, 'home.raid', 'tap');
  check('phone: tap opens map', !!(await waitLog(ctx, /^DW:SCREEN Map/, 8000, n)));
  await sleep(800);
  await shot(ctx, 'phone-map');
  n = ctx.logs.length;
  await button(ctx, 'map.isle0', 'tap');
  check('phone: tap opens isle 0', !!(await waitLog(ctx, /^DW:SCREEN Raid isle=0/, 8000, n)));
  await sleep(1000);
  await buildPlan(ctx, 'tap', [[0, 'AVV'], [1, 'AVV'], [2, 'AVV']], n);
  await sleep(600);
  await shot(ctx, 'phone-deploy');
  n = ctx.logs.length;
  await button(ctx, 'raid.start', 'tap');
  const nStart = n;   // DW:HEART is logged when the battle starts
  check('phone: START tap begins battle', !!(await waitLog(ctx, /^DW:PHASE Battle/, 6000, n)));
  // held upright: a "turn your phone" overlay and the raid pauses; turning back and RESUME carries on (agy M3 review)
  n = ctx.logs.length;
  await ctx.page.setViewport({ width: 390, height: 844, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
  const pp = await waitLog(ctx, /^DW:PAUSE portrait/, 8000, n);
  check('phone: portrait shows the turn-sideways overlay and pauses the raid', !!pp, pp || 'no pause');
  await sleep(800);
  await shot(ctx, 'phone-portrait');
  await ctx.page.setViewport({ width: 844, height: 390, deviceScaleFactor: 2, isMobile: true, hasTouch: true });
  await sleep(1200);
  n = ctx.logs.length;
  await button(ctx, 'pause.resume', 'tap');
  check('phone: back in landscape, RESUME continues the raid', !!(await waitLog(ctx, /^DW:PAUSE 0/, 8000, n)));
  n = ctx.logs.length;
  const r = await rallyOnHeart(ctx, 'tap', nStart);
  check('phone: a tap on the Roost Heart rallies', !!r, r || 'none');
  await sleep(600);
  await shot(ctx, 'phone-rally');
  const res = await waitLog(ctx, /^DW:RESULT/, 240000, n);
  check('phone: raid finishes', !!res, res || 'no result');
  await sleep(1500);
  await shot(ctx, 'phone-result');
  noErrors(ctx, 'phone');
  await ctx.page.close();
}

// ---------- 6. per-isle determinism ----------
for (const e of run('isles') ? EXPECT : []) {
  const ctx = await open(`?qa&isle=${e.isle}&preset=${e.preset}&speed=6&scenery=${e.isle + 3}`);
  const j = await waitLog(ctx, /^DW:QA jump/, 90000);
  check(`isle ${e.isle} ${e.preset}: QA jump`, !!j, j || '');
  await waitLog(ctx, /^DW:SLOT 0/, 10000);
  await sleep(1500);
  if (e.preset === 'strong') await shot(ctx, `isle${e.isle}-deploy`);
  let n = ctx.logs.length;
  for (let tries = 0; tries < 4; tries++) { // a held key can still be missed by a very slow swiftshader frame
    await key(ctx, 'Space');
    if (await waitLog(ctx, /^DW:PHASE Battle/, 6000, n)) break;
  }
  await waitLog(ctx, /^DW:TICK t=(4|5)\d/, 120000, n);
  if (e.preset === 'strong') await shot(ctx, `isle${e.isle}-battle`);
  const res = await waitLog(ctx, /^DW:RESULT/, 240000, n);
  const outcome = field(res, 'outcome') || '';
  const okOutcome = e.outcome === 'Lose' ? outcome.startsWith('Lose') : outcome === e.outcome;
  const okHash = !e.hash || field(res, 'hash') === e.hash;
  check(`isle ${e.isle} ${e.preset}: ${e.outcome}${e.hash ? ' + hash' : ''}`, okOutcome && okHash, res || 'no result');
  if (e.outcome !== 'Win') {
    const why = /reason=(.*)$/.exec(res || '');
    check(`isle ${e.isle} ${e.preset}: result explains the loss`, !!why && why[1] !== '-' && why[1].length > 12, why ? why[1] : 'none');
    await sleep(1200); await shot(ctx, e.isle === 3 ? 'loss-reason' : 'loss-timeup');
  }
  noErrors(ctx, `isle ${e.isle} ${e.preset}`);
  await ctx.page.close();
}

await browser.close();
console.log(`\n${results.length - failed}/${results.length} checks passed`);
process.exit(failed ? 1 : 0);

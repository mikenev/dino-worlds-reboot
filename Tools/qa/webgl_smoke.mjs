// Headless WebGL smoke + screenshots for Dino Worlds M1.
// usage: NODE_PATH=<dir with puppeteer-core> node webgl_smoke.mjs [baseUrl] [shotDir]
// Serve the build first, e.g.: python3 -m http.server 8811 -d /workspace/dino-worlds-reboot-build/webgl-m1
import puppeteer from 'puppeteer-core';
import fs from 'fs';

const base = process.argv[2] || 'http://localhost:8811/';
const shots = process.argv[3] || '/workspace/dino-worlds-reboot-previews';
fs.mkdirSync(shots, { recursive: true });
const grab = (s, re) => { const m = s && s.match(re); return m ? m[1] : null; };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const results = [];
const check = (name, ok, detail = '') => { results.push({ name, ok }); console.log(`${ok ? 'PASS' : 'FAIL'} ${name}${detail ? ' - ' + detail : ''}`); };

let browser;
process.on('unhandledRejection', async (e) => { console.log('FAIL script error: ' + e); try { await browser?.close(); } catch {} process.exit(1); });
browser = await puppeteer.launch({
  executablePath: '/usr/bin/google-chrome', headless: 'new',
  args: ['--no-sandbox', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist', '--window-size=1280,720'],
  defaultViewport: { width: 1280, height: 720 },
});

async function open(query) {
  const page = await browser.newPage();
  const logs = [], errors = [];
  page.on('console', (m) => { const t = m.text(); logs.push(t); if (m.type() === 'error') errors.push(t); });
  page.on('pageerror', (e) => errors.push('pageerror: ' + e.message));
  page.on('requestfailed', (r) => { if (!r.url().endsWith('favicon.ico')) errors.push('requestfailed: ' + r.url()); });
  page.on('response', (r) => { if (r.status() >= 400 && !r.url().endsWith('favicon.ico')) errors.push('http ' + r.status() + ' ' + r.url()); });
  await page.goto(base + query, { waitUntil: 'load', timeout: 120000 });
  return { page, logs, errors };
}

async function waitLog(ctx, re, timeoutMs) {
  const t0 = Date.now();
  while (Date.now() - t0 < timeoutMs) {
    const hit = ctx.logs.find((l) => re.test(l));
    if (hit) return hit;
    await sleep(250);
  }
  return null;
}

async function canvasBox(page) {
  return page.evaluate(() => { const c = document.querySelector('#unity-canvas') || document.querySelector('canvas'); const r = c.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; });
}

// 1) Plain load (no ?qa): no console errors, no QA logs.
{
  const ctx = await open('');
  await sleep(25000);
  await ctx.page.screenshot({ path: `${shots}/m1-plain-load.png` });
  check('plain load: no console errors', ctx.errors.length === 0, ctx.errors.slice(0, 5).join(' | '));
  check('plain load: QA hooks stay off without ?qa', !ctx.logs.some((l) => l.startsWith('DW:')));
  await ctx.page.close();
}

// 2) Real input: click shore rings, add dinos with keys, Space to start, watch, win, R to retry.
{
  const ctx = await open('?qa&scenery=1&speed=6');
  const ok = await waitLog(ctx, /DW:SLOT 9 /, 90000);
  check('qa load reaches deployment', !!ok);
  const slots = {};
  for (const l of ctx.logs) { const m = l.match(/DW:SLOT (\d+) ([\d.]+) ([\d.]+)/); if (m) slots[+m[1]] = [+m[2], +m[3]]; }
  const box = await canvasBox(ctx.page);
  await ctx.page.mouse.click(box.x + box.w * 0.5, box.y + 8); // focus canvas (open sea)
  for (const s of [4, 5, 6, 3]) {
    if (!slots[s]) { check(`slot ${s} position logged`, false); continue; }
    const [fx, fy] = slots[s];
    await ctx.page.mouse.click(box.x + fx * box.w, box.y + fy * box.h);
    await sleep(300);
    for (const k of ['2', '1', '1']) { await ctx.page.keyboard.press(k); await sleep(150); }
  }
  await sleep(800);
  await ctx.page.screenshot({ path: `${shots}/m1-deployment.png` });
  await ctx.page.keyboard.press('Space');
  const started = await waitLog(ctx, /DW:PHASE Battle/, 10000);
  check('Space starts the raid after clicking shore rings', !!started);
  await waitLog(ctx, /DW:TICK t=(4|5|6)\d /, 120000);
  await ctx.page.screenshot({ path: `${shots}/m1-mid-battle.png` });
  const res = await waitLog(ctx, /DW:RESULT/, 240000);
  check('strong deployment wins', !!res && /outcome=Win/.test(res), res || 'no result');
  const secs = parseFloat(grab(res, /seconds=([\d.]+)/) || '0');
  check('raid length is 2-4 minutes of sim time', secs >= 120 && secs <= 240, secs + 's');
  check('UI-built plan equals the Strong preset', !!res && /plan=slot4:AVV slot5:AVV slot6:AVV slot3:AVV/.test(res), res || '');
  await sleep(1500);
  await ctx.page.screenshot({ path: `${shots}/m1-win.png` });
  const before = ctx.logs.filter((l) => l === 'DW:PHASE Deploy').length;
  await ctx.page.keyboard.press('KeyR');
  await sleep(1500);
  check('R retries back to deployment', ctx.logs.filter((l) => l === 'DW:PHASE Deploy').length > before);
  const fps = ctx.logs.filter((l) => /DW:TICK/.test(l)).map((l) => +(grab(l, /fps=(\d+)/) || 0));
  console.log('fps samples (swiftshader, informational):', fps.join(','));
  check('qa run: no console errors', ctx.errors.length === 0, ctx.errors.slice(0, 5).join(' | '));
  fs.writeFileSync(`${shots}/m1-win-run.log`, ctx.logs.join('\n'));
  globalThis.winHash = grab(res, /hash=(\w+)/);
  await ctx.page.close();
}

// 3) Determinism in the browser: preset Strong, different scenery and speed, same hash. Then a loss.
{
  const ctx = await open('?qa&preset=strong&autostart=1&scenery=99&speed=20');
  const res = await waitLog(ctx, /DW:RESULT/, 240000);
  const h = grab(res, /hash=(\w+)/);
  check('browser determinism: same plan, other scenery/speed -> same hash', !!h && h === globalThis.winHash, `${h} vs ${globalThis.winHash}`);
  check('determinism run: no console errors', ctx.errors.length === 0, ctx.errors.slice(0, 5).join(' | '));
  await ctx.page.close();
}
{
  const ctx = await open('?qa&preset=weak&autostart=1&scenery=3&speed=6');
  const res = await waitLog(ctx, /DW:RESULT/, 240000);
  check('weak deployment loses', !!res && /outcome=LoseWipedOut/.test(res), res || 'no result');
  await sleep(1500);
  await ctx.page.screenshot({ path: `${shots}/m1-lose.png` });
  const box = await canvasBox(ctx.page);
  // click the RETRY button (centre of the result panel, lower part)
  await ctx.page.mouse.click(box.x + box.w * 0.5, box.y + box.h * 0.5 + box.h * 0.12);
  await sleep(1500);
  check('Retry button returns to deployment', ctx.logs.filter((l) => l === 'DW:PHASE Deploy').length >= 2);
  await ctx.page.screenshot({ path: `${shots}/m1-after-retry.png` });
  check('lose run: no console errors', ctx.errors.length === 0, ctx.errors.slice(0, 5).join(' | '));
  await ctx.page.close();
}

await browser.close();
const failed = results.filter((r) => !r.ok).length;
console.log(`TOTAL pass=${results.length - failed} fail=${failed}`);
process.exit(failed ? 1 : 0);

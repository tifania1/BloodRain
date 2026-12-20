// 웹 자동 점검(WP-03): 빌드한 웹 프로토타입과 천하 시안을 헤드리스 크롬으로 열고 자동 판을 돌려
// 콘솔 오류·페이지 오류·멈춤(시계가 안 감)·숫자 깨짐(NaN)·화면 막힘(화면 둘이 겹쳐 뜸)을 찾는다.
// 쓰는 법:
//   python tools/build_web_prototype.py
//   node tools/web_autocheck.js [--runs 3] [--shots <폴더>] [--only prologue,songshan,life,m3,lords,final,crisis,daily,flow,weapons,manuals,links,sixth,fusion]
//   한 생(life)만 몇 몸: SECTS=waterfort,wudang node tools/web_autocheck.js --only life
// 끝 줄에 '문제 N' 을 찍고, 문제가 있으면 1 로 끝난다. 손맛 숫자는 건드리지 않고 보기만 한다.
const http = require('http');
const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright');

const args = process.argv.slice(2);
const opt = (k, d) => { const i = args.indexOf('--' + k); return i >= 0 ? args[i + 1] : d; };
const RUNS = parseInt(opt('runs', '3'), 10);
const SHOTS = opt('shots', '');
const ONLY = (opt('only', 'prologue,songshan,life,m3,lords,final,crisis,daily,flow,weapons,manuals,links,sixth,fusion')).split(',');
const SITE = path.join(__dirname, '..', 'web', 'prototype', 'site');
if (!fs.existsSync(path.join(SITE, 'index.html'))) { console.log('X  site/ 가 없다. python tools/build_web_prototype.py 를 먼저 돌린다'); process.exit(1); }

const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.json': 'application/json', '.png': 'image/png', '.jpg': 'image/jpeg', '.css': 'text/css', '.woff2': 'font/woff2' };
function serve() {
  return new Promise(res => {
    const srv = http.createServer((q, r) => {
      let p = decodeURIComponent(q.url.split('?')[0].split('#')[0]);
      if (p.endsWith('/')) p += 'index.html';
      const f = path.join(SITE, p);
      if (!f.startsWith(SITE) || !fs.existsSync(f)) { r.writeHead(404); r.end(); return; }
      r.writeHead(200, { 'Content-Type': TYPES[path.extname(f)] || 'application/octet-stream' }); r.end(fs.readFileSync(f));
    });
    srv.listen(0, '127.0.0.1', () => res(srv));
  });
}

const problems = [];
const rows = [];
const say = s => console.log(s);

// 페이지 하나: 콘솔 오류·페이지 오류를 모은다. 바깥(구글 글꼴 등) 요청은 막는다(네트워크가 없어도 같은 결과).
async function openPage(browser, url, label, viewport) {
  const ctx = await browser.newContext({ viewport: viewport || { width: 1366, height: 768 } });
  const page = await ctx.newPage();
  const errs = [];
  await page.route('**/*', r => { const u = r.request().url(); return u.startsWith('http://127.0.0.1') || u.startsWith('data:') || u.startsWith('blob:') ? r.continue() : r.abort(); });
  page.on('pageerror', e => errs.push('pageerror: ' + (e.stack || e.message).split('\n').slice(0, 3).join(' | ')));
  page.on('console', m => { if (m.type() === 'error' && !/ERR_FAILED|net::|Failed to load resource/.test(m.text())) errs.push('console: ' + m.text().slice(0, 300)); });
  await page.goto(url, { waitUntil: 'load' });
  await page.waitForTimeout(300);
  return { ctx, page, errs, label };
}
function flush(p, label) {
  for (const e of p.errs.splice(0)) problems.push(`${label}: ${e}`);
}

// 1장 프로토타입: __hyeolu.sim 을 돌리되 걸음마다 멈춤·NaN 을 보고, 0.5초마다 그려 본다(그리기 오류는 sim 만으로는 안 드러난다).
async function protoRun(p, mode, seconds, label) {
  const r = await p.page.evaluate(([mode, seconds]) => {
    const bad = [];
    let lastT = -1, still = 0, n = 0, stuckAt = null;
    const onStep = G => {
      n++;
      if (G.t === lastT) { still++; if (still === 900 && !stuckAt) stuckAt = { t: +G.t.toFixed(1), overlay: __hyeolu.overlay() }; } else { still = 0; lastT = G.t; }
      const pl = G.player;
      if (![pl.x, pl.y, pl.hp].every(Number.isFinite) && bad.length < 5) bad.push(`플레이어 값 깨짐 t=${G.t.toFixed(1)} x=${pl.x} y=${pl.y} hp=${pl.hp}`);
      if (n % 30 === 0) {
        const e = G.enemies.find(e => !Number.isFinite(e.x) || !Number.isFinite(e.y) || Number.isNaN(e.hp));
        if (e && bad.length < 5) bad.push(`적 값 깨짐 t=${G.t.toFixed(1)} ${e.id || e.kind} x=${e.x} hp=${e.hp}`);
      }
      if (n % 15 === 0) { try { render(); } catch (err) { if (bad.length < 5) bad.push(`그리기 오류 t=${G.t.toFixed(1)} overlay=${__hyeolu.overlay()}: ${err.message}`); } }
      if (stuckAt) throw new Error('STUCK');
    };
    let res;
    try { res = __hyeolu.sim(mode, seconds, undefined, onStep); }
    catch (err) { if (err.message !== 'STUCK') bad.push('sim 오류: ' + err.message + ' ' + (err.stack || '').split('\n')[1]); }
    const G = __hyeolu.state();
    return { bad, stuckAt, t: G.t, lv: G.level, kills: G.kills, hp: Math.round(G.player.hp), won: !!G.won, boss: G.boss ? Math.round(G.boss.hp) : null, overlay: __hyeolu.overlay(), prologue: G.mode === 'prologue' };
  }, [mode, seconds]);
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  if (r.stuckAt) problems.push(`${label}: 멈춤 — 시계가 30초 동안 ${r.stuckAt.t}초에 서 있음(떠 있는 화면 ${r.stuckAt.overlay})`);
  return r;
}

// 판이 끝난 뒤 실제 그리기 고리(requestAnimationFrame)를 몇 초 돌려 본다. 떠 있는 화면이 둘 이상이면 막힘으로 센다.
async function liveCheck(p, label, ms, screens) {
  await p.page.waitForTimeout(ms);
  const vis = await p.page.evaluate(ids => ids.filter(id => { const el = document.getElementById(id); return el && !el.hidden && getComputedStyle(el).display !== 'none'; }), screens);
  if (vis.length > 1) problems.push(`${label}: 화면 겹침 — ${vis.join('·')} 가 함께 떠 있음`);
  return vis;
}
async function shot(p, name) { if (SHOTS) { fs.mkdirSync(SHOTS, { recursive: true }); await p.page.screenshot({ path: path.join(SHOTS, name + '.png') }); } }

const PROTO_SCREENS = ['title', 'levelup', 'brk', 'chest', 'merchant', 'find', 'evopick', 'pause', 'result', 'procut', 'profirst', 'inn', 'dex', 'ending'];
const CH_SCREENS = ['title', 'rebirth', 'levelup', 'pause', 'dead'];

async function prologueRuns(browser, base) {
  for (let i = 0; i < RUNS; i++) {
    const label = `서장 ${i + 1}`;
    const p = await openPage(browser, base + '/', label);
    const r = await protoRun(p, 'prologue', 900, label);
    // 장삼을 잡은 걸음에 구슬로 레벨업(보갑 등)이 열리면 sim 은 G.won 에서 바로 멈춰 그 화면이 남고, 컷을 기다리는 몇 초 사이에도
    // 판이 돌아 구슬을 더 먹으면 레벨업이 또 열린다. 게임은 그 화면이 닫힐 때까지 컷을 기다리니(WP-02) 사람처럼 계속 닫아 준다.
    // 안 닫으면 판마다 들쭉날쭉 '컷이 안 뜸'이 났다(WP-04).
    const freeUp = () => p.page.evaluate(() => {
      for (let k = 0; k < 40 && overlay; k++) {
        if (overlay === 'levelup') chooseOffer(0); else if (overlay === 'brk') chooseInsight(0);
        else if (overlay === 'chest' || overlay === 'merchant' || overlay === 'find') closeOverlay(overlay); else if (overlay === 'evopick') choosePick(0);
        else break;
      }
    });
    await freeUp();
    // 장삼을 잡았으면 끝 컷이 떠야 한다. 실제 고리로 돌려 컷이 뜨는지 본다.
    await p.page.evaluate(() => { running = true; lastTs = performance.now(); });
    if (r.won) for (let k = 0; k < 40 && (await p.page.evaluate(() => __hyeolu.overlay())) !== 'procut'; k++) { await p.page.waitForTimeout(200); await freeUp(); }
    const vis = await liveCheck(p, label, 2500, PROTO_SCREENS);
    const ov = await p.page.evaluate(() => __hyeolu.overlay());
    if (r.won && ov !== 'procut') problems.push(`${label}: 장삼을 잡았는데 끝 컷이 안 뜸(떠 있는 화면 ${ov})`);
    let flow = '';
    if (ov === 'procut') {
      // 컷을 넘겨 첫 환혼 화면까지
      for (let k = 0; k < 6 && (await p.page.evaluate(() => __hyeolu.overlay())) === 'procut'; k++) { await p.page.click('#procutnext').catch(() => {}); await p.page.waitForTimeout(700); }
      flow = await p.page.evaluate(() => __hyeolu.overlay());
      // 합친 판(WP-14e): 끝 컷 뒤엔 이 판의 침방(첫 환혼)
      if (flow !== 'inn') problems.push(`${label}: 끝 컷 뒤 침방(첫 환혼)이 아님(${flow})`);
      await liveCheck(p, label + ' 첫 환혼', 500, PROTO_SCREENS);
      if (i === 0) await shot(p, 'prologue_first');
    }
    flush(p, label);
    rows.push({ what: label, res: `${Math.round(r.t)}초 Lv${r.lv} 처치 ${r.kills} ${r.won ? '장삼 격파' : r.hp <= 0 ? '쓰러짐' : '버팀'} → ${flow || vis.join('·') || '전투'}` });
    await p.ctx.close();
  }
}

// 합친 판 한 생(WP-16): 주소 끝 ?life=<문파> 로 아홉 몸 모두 제 땅에서 400초. 지역 기믹·고유 적·정예·원화가 다 이 판에 들어와(WP-13)
// 시안(m3)이 보던 것을 본판에서 본다. 판마다 한 번(RUNS 와 상관없이), 끝 화면이 겹치지 않는지도.
async function lifeRuns(browser, base) {
  const sects = (process.env.SECTS || 'shaolin,gaebang,namgung,tang,waterfort,wudang,huashan,kunlun,demonic').split(',');
  for (const sect of sects) {
    const label = `한 생 ${sect}`;
    const p = await openPage(browser, base + '/?life=' + sect, label);
    const r = await protoRun(p, 'full', 400, label);
    const where = await p.page.evaluate(() => __hyeolu.state().chRegion || '');
    // 운해·역류 파도·배·대숲(LG-01~04): 그 땅에 있었으면 몇 번 일어났는지
    const gim = await p.page.evaluate(() => { const G = __hyeolu.state(), o = [];
      if (G.cloudN) o.push(`운해 ${G.cloudN}곳·숨음 ${Math.round(G.cloudHidT || 0)}초`);
      if (G.rwaveN) o.push(`역류 ${G.rwaveN}번·쓸림 ${G.rwaveKills || 0}`);
      if (G.boatT) o.push(`배 위 ${Math.round(G.boatT)}초`);
      if (G.bambooCuts) o.push(`대숲 벰 ${G.bambooCuts}`);
      if (G.propBreaks) o.push(`소품 깨짐 ${G.propBreaks}`);
      if (G.wellUsed && G.wellUsed.size) o.push(`우물 ${G.wellUsed.size}`);
      if (G.plumN) o.push(`매화 ${G.plumN}번`);
      if (G.iceT) o.push(`빙판 ${Math.round(G.iceT)}초`);
      return o.join(' '); });
    const vis = await liveCheck(p, label, 1200, PROTO_SCREENS);
    if (sect === 'demonic') await shot(p, 'life_demonic');
    flush(p, label);
    rows.push({ what: label, res: `${where} ${gim ? gim + ' ' : ''}${Math.round(r.t)}초 Lv${r.lv} 처치 ${r.kills} ${r.hp <= 0 ? '쓰러짐' : '버팀'} → ${vis.join('·') || '전투'}` });
    await p.ctx.close();
  }
}

async function songshanRuns(browser, base) {
  for (let i = 0; i < RUNS; i++) {
    const label = `숭산 ${i + 1}`;
    const p = await openPage(browser, base + '/', label);
    const r = await protoRun(p, 'full', 1300, label);
    // 화면을 닫은 직후처럼 lastTs 가 rAF 시각보다 늦은 프레임을 30번 만든다(음수 시간 걸음이면 그리기 오류가 난다)
    await p.page.evaluate(() => { running = true; let k = 0; const f = () => { lastTs = performance.now() + 40; if (++k < 30) requestAnimationFrame(f); }; requestAnimationFrame(f); });
    const vis = await liveCheck(p, label, 2500, PROTO_SCREENS);
    if (i === 0) await shot(p, 'songshan_end');
    if (i === 0) {
      // 한 프레임 안에서 쓰러진 뒤 같은 update 끝에 레벨업이 열리면 결과 화면과 겹친다(WP-03 에서 찾음)
      const v = await p.page.evaluate(() => { startRun('full'); G.player.iframe = 0; G.pendingLevels = 1; hurtPlayer(1e6); update(1 / 60); return overlay; });
      if (v !== 'result') problems.push(`${label}: 쓰러진 프레임에 레벨업이 열림(overlay ${v})`);
      await liveCheck(p, label + ' 쓰러진 프레임', 300, PROTO_SCREENS);
    }
    flush(p, label);
    rows.push({ what: label, res: `${Math.round(r.t)}초 Lv${r.lv} 처치 ${r.kills} ${r.won ? '원각 격파' : r.hp <= 0 ? '쓰러짐' : '버팀'} → ${vis.join('·') || '전투'}` });
    await p.ctx.close();
  }
}

// 천하 시안: 자기 땅이 M3 지역인 몸(당가·수로채·무당)과 소림을 자동 조종으로. 걸음마다 멈춤·NaN·그리기를 본다.
async function cheonhaRun(p, sect, seconds, label, before) {
  const r = await p.page.evaluate(([sect, seconds, before]) => {
    const bad = [];
    __ch.reset(); __ch.start(sect);
    if (before) (new Function('__ch', before))(__ch);
    const G = __ch.state(); G.auto = true;
    const ovNow = () => ['title', 'rebirth', 'levelup', 'pause', 'dead'].filter(id => !document.getElementById(id).hidden).join('·') || null;
    let lastT = G.t, still = 0, stuckAt = null, n = 0, err = null;
    const seen = new Set();
    try {
      for (let t = 0; t < seconds && !G.ended; t += 1 / 30) {
        __ch.step(1 / 30); n++;
        seen.add(G.region);
        if (G.t === lastT) { still++; if (still === 900 && !stuckAt) { stuckAt = { t: +G.t.toFixed(1), overlay: ovNow(), brk: !!G.brk }; break; } } else { still = 0; lastT = G.t; }
        if (![G.p.x, G.p.y, G.p.hp, G.view].every(Number.isFinite) && bad.length < 5) bad.push(`플레이어 값 깨짐 t=${G.t.toFixed(1)} x=${G.p.x} hp=${G.p.hp} view=${G.view}`);
        if (n % 30 === 0) {
          const f = G.foes.find(f => !f.dead && (!Number.isFinite(f.x) || !Number.isFinite(f.y) || Number.isNaN(f.hp)));
          if (f && bad.length < 5) bad.push(`적 값 깨짐 t=${G.t.toFixed(1)} ${f.def && f.def.id} x=${f.x} hp=${f.hp}`);
          if (G.fight && !Number.isFinite(G.fight.hp) && bad.length < 5) bad.push(`땅의 주인 기혈 깨짐 t=${G.t.toFixed(1)} ${G.fight.def.id}`);
        }
        if (n % 15 === 0) __ch.render();
      }
    } catch (e) { err = e.message + ' ' + (e.stack || '').split('\n')[1]; }
    if (err) bad.push(`t=${G.t.toFixed(1)} 오류: ${err}`);
    const res = { bad, stuckAt, t: Math.round(G.t), tier: G.tier, lv: G.lv, dead: G.ended, kills: G.kills, bossFirst: G.bossFirst.slice(), regions: [...seen], fight: G.fight ? G.fight.def.id + ' ' + Math.round(G.fight.hp / G.fight.maxHp * 100) + '%' : null };
    if (!G.ended) __ch.sim(0);   // 시안 안의 running 을 켜고 자동 조종을 끈다
    return res;
  }, [sect, seconds, before || '']);
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  if (r.stuckAt) problems.push(`${label}: 멈춤 — 시계가 30초 동안 ${r.stuckAt.t}초에 서 있음(화면 ${r.stuckAt.overlay}, 돌파 ${r.stuckAt.brk})`);
  return r;
}

async function m3Runs(browser, base) {
  const realms = ['삼류', '이류', '일류', '절정', '초절정', '화경', '현경'];
  const plan = [
    { sect: 'tang', region: 'danggata', boss: 'dang_sohye' },
    { sect: 'waterfort', region: 'janggang', boss: 'ma_cheonpae' },
    { sect: 'wudang', region: 'wudangsan', boss: 'hyeolheo' },
    { sect: 'shaolin', region: 'songshan', boss: 'wongak' },
  ];
  for (const pl of plan) {
    for (let i = 0; i < RUNS; i++) {
      const label = `시안 ${pl.region} ${i + 1}`;
      const p = await openPage(browser, base + '/lookdev/cheonha.html', label);
      // 셋째 판은 절정으로 올리고 땅의 주인과 바로 붙여 패턴이 다 도는지 본다
      const before = i === RUNS - 1 && RUNS > 1 ? `__ch.setTier(3); __ch.warp('${pl.region}', 0.05); __ch.fight('${pl.region}');` : '';
      const r = await cheonhaRun(p, pl.sect, 400, label, before);
      const vis = await liveCheck(p, label, 2000, CH_SCREENS);
      if (i === 0) await shot(p, 'cheonha_' + pl.region);
      flush(p, label);
      const end = r.dead ? '쓰러짐' : '버팀';
      rows.push({ what: label + (before ? '(절정·땅의 주인)' : ''), res: `${r.t}초 ${realms[r.tier]} Lv${r.lv} ${end}${r.fight ? ' 싸우는 중 ' + r.fight : ''}${r.bossFirst.length ? ' 잡음 ' + r.bossFirst.join('·') : ''} → ${vis.join('·') || '전투'}` });
      await p.ctx.close();
    }
  }
}

// 땅의 주인 훑기: 지역마다 그 땅 경지 언저리로 올려 땅의 주인과 붙이고, 몸을 죽지 않게 둔 채 60초 동안 패턴을 다 돌린다.
// 자동 판으로는 M4 땅까지 잘 안 가서, 모양 처리(속도 없는 줄 등)가 값을 깨는지 여기서 본다.
async function lordRuns(browser, base) {
  const p = await openPage(browser, base + '/lookdev/cheonha.html', '땅의 주인 훑기');
  const regions = await p.page.evaluate(() => __ch.data.cheonha.regions.filter(r => r.boss && r.id !== 'bongmagok').map(r => r.id));
  for (const reg of regions) {
    const label = `땅의 주인 ${reg}`;
    const r = await p.page.evaluate(reg => {
      __ch.reset(); __ch.start('huashan'); __ch.setTier(4); __ch.warp(reg, 0.05);
      const nm = __ch.fight(reg), G = __ch.state(); G.auto = true; G.p.maxHp = G.p.hp = 1e9;
      const bad = [], used = new Set(); let n = 0, lastTimer = 1e9;
      try {
        for (; n < 30 * 60 && G.fight; n++) {
          // 기혈을 붙잡아 둔다: 처음 40초는 반, 그 뒤는 2막(phase2At 30%) 아래로
          const f0 = G.fight; if (f0 && !(f0.pat && f0.pat.split && f0.pat.split.on)) f0.hp = f0.maxHp * (n < 30 * 40 ? 0.5 : 0.2);
          __ch.step(1 / 30); const f = G.fight; if (!f) break;
          // 새 패턴을 고르면 timer 가 간격으로 다시 찬다. 그때 order 에서 고른 것(cycle-1)을 적는다
          if (f.pat && f.pat.timer > lastTimer + 0.5) used.add(f.pat.set.order[(f.pat.cycle - 1) % f.pat.set.order.length]);
          if (f.pat) lastTimer = f.pat.timer;
          if (f.pat && f.pat.phase2 && !used.has('2막')) used.add('2막');
          if (![f.x, f.y, f.hp].every(Number.isFinite)) { bad.push(`값 깨짐 t=${G.t.toFixed(1)} x=${f.x} hp=${f.hp} 마지막 패턴 ${[...used].pop()}`); break; }
          if (G.foes.some(e => !e.dead && !Number.isFinite(e.x))) { bad.push(`부른 적 값 깨짐 t=${G.t.toFixed(1)}`); break; }
          if (n % 15 === 0) __ch.render();
        }
      } catch (e) { bad.push('오류: ' + e.message + ' ' + (e.stack || '').split('\n')[1]); }
      const out = { nm, bad, used: [...used], t: Math.round(G.t), left: G.fight ? Math.round(G.fight.hp / G.fight.maxHp * 100) + '%' : '잡음' };
      G.p.maxHp = G.p.hp = 100; return out;
    }, reg);
    for (const b of r.bad) problems.push(`${label}: ${b}`);
    flush(p, label);
    rows.push({ what: `${label}(초절정·무적 60초, 40초부터 2막)`, res: `${r.nm} — 차례가 온 패턴 ${r.used.join('·') || '없음'}, ${r.left}` });
  }
  await p.ctx.close();
}

// 종장(WP-13e): 프로토타입 한 생 판에서 봉인석 일곱·현경이면 봉마곡이 깨어나는지, 혈영 일곱 → 혈마 세 단계가 차례로 이어지는지.
// 상대마다 무적으로 8초 붙어 패턴을 돌리고(그리기 포함) 쓰러뜨려 다음으로 넘긴다
async function finalRuns(browser, base) {
  const label = '종장';
  const p = await openPage(browser, base + '/?life=shaolin', label);
  const r = await p.page.evaluate(() => {
    const bad = [], names = [];
    try {
      startRun('full'); G.auto = true; running = false;
      G.soul0.stones = (DATA.regions || []).filter(x => x.sealStone).map(x => x.sealStone);
      G.realm = REALMS.find(x => x.id === LR.finalRequires.realm); recomputeStats();
      lordTick(1 / 30);
      const f = LORD_REGS.find(x => x.final);
      if (G.lords[f.id] !== 'awake') bad.push(`봉마곡이 안 깨어남(${G.lords[f.id]})`);
      lordBegin(f);
      for (let k = 0; k < 12 && G.boss; k++) {
        const e = G.boss; names.push(e.name.replace(/^혈영 /, '').split(' ').pop());
        for (let i = 0; i < 240; i++) { G.player.hp = G.player.maxHp; step(1 / 30); if (i % 15 === 0) render(); if (![e.x, e.y, e.hp].every(Number.isFinite)) { bad.push(`값 깨짐 ${e.name}`); break; } }
        if (G.boss === e) killEnemy(e);
        for (let i = 0; i < 3; i++) step(1 / 30);
      }
      if (G.lords[f.id] !== 'down') bad.push(`종장이 안 끝남(${G.lords[f.id]})`);
      // 엔딩 고르기: 1회차는 봉인만 → 컷 끝까지 → 정산, 혼 기록이 회귀(2회차·봉인석 비움)
      localStorage.removeItem('cheonha_meta2');
      overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(id => $(id).hidden = true);   // 싸우는 동안 열린 레벨업은 닫고 본다(게임에선 닫힐 때까지 기다림)
      running = true; endingWhenFree();
      if (overlay !== 'ending') bad.push(`엔딩 화면이 안 열림(${overlay})`);
      const open = [...document.querySelectorAll('#endingcards button:not([disabled])')].length;
      if (open !== 1) bad.push(`1회차 고를 수 있는 엔딩이 ${open}개`);
      chooseEnding('seal'); names.push('봉인');
      for (let i = 0; i < 10 && overlay === 'ending'; i++) nextEndingCut();
      const m = soulLoad();
      if (overlay !== 'result' || m.cycle !== 2 || (m.stones || []).length || !(m.endingsSeen || []).includes('seal')) bad.push(`봉인 뒤 회귀가 안 됨(${overlay}, 회차 ${m.cycle}, 봉인석 ${(m.stones || []).length})`);
      // 2회차(혈월 천하): 적 기혈·걸음 배율, 정산에 혈월 줄
      startRun('full'); G.auto = true; running = false;
      const a = spawnEnemy('sigang', G.player.x + 30, G.player.y), d = E_BY_ID.sigang;
      if (!G.moon || Math.abs(a.speed - d.speed / 100 * MOVE * BM.enemySpeed) > 1e-6) bad.push(`혈월 배율이 안 붙음(moon ${G.moon})`);
      if (!lifeSettle().rows.some(x => x[0].startsWith('혈월 천하'))) bad.push('혈월 정산 줄 없음');
      names.push('혈월');
      // 은빛 등롱 → 의서, 진엔딩 조건(의서 7·종장 문파 4·목 노인 의서 줄 끝까지)을 채우면 셋 다 열림
      const rnd = Math.random; Math.random = () => 0; G.lanterns.push({ x: G.player.x, y: G.player.y, silver: true }); breakLantern(G.lanterns[G.lanterns.length - 1]); Math.random = rnd;
      if (G.manus !== 1) bad.push(`은빛 등롱에서 의서가 안 나옴(${G.manus})`);
      const m2 = soulLoad(); m2.manuscripts = 6; m2.finalClears = { wudang: 1, huashan: 1, kunlun: 1 };
      m2.seen = (m2.seen || []).concat((DATA.mokReturn || []).filter(l => l.when.startsWith('manuscript:')).map(l => 'mok.' + l.id)); soulSave(m2);
      G.finalClear = true; overlay = null; running = true; endingWhenFree();
      const open2 = [...document.querySelectorAll('#endingcards button:not([disabled])')].length;
      if (open2 !== 3) bad.push(`진엔딩 조건을 채웠는데 열린 엔딩이 ${open2}개`);
      names.push('진엔딩 열림');
      // 진혈마 10%: 목 노인 컷 → 고르는 화면 → 의심이면 싸움이 거기서 끝나고 진엔딩 컷 2부터 → 정산, 여정 끝
      $('ending').hidden = true; overlay = null; G.ending = 'x';
      const m3 = soulLoad(); m3.manuscripts = 7; soulSave(m3);
      startRun('full'); G.auto = true; running = false;
      const f3 = LORD_REGS.find(x => x.final), e3 = finalStage(f3, FB.shadows.length + FB.stages.length - 1, FB.stages.length - 1, { x: G.player.x + 5, y: G.player.y });
      e3.hp = e3.maxHp * 0.05; lordTick(1 / 30);
      if (overlay !== 'ending' || G.trueCut !== 'cut') bad.push(`진혈마 10% 에 목 노인 컷이 안 나옴(${overlay}, ${G.trueCut})`);
      nextEndingCut(); trueCutPick('true');
      for (let i = 0; i < 10 && overlay === 'ending'; i++) nextEndingCut();
      if (overlay !== 'result' || !soulLoad().journeyOver) bad.push(`의심 뒤 여정이 안 끝남(${overlay})`);
      names.push('의심');
      // 혈해: 단계가 서자마자 차오르는 피바다(WP-17). 섬 밖에 세워 두면 맞고, 섬 가운데는 섬 위
      $('result').hidden = true; overlay = null; startRun('full'); G.auto = false; running = false;
      const si = FB.stages.findIndex(s => s.id === 'hyeolhae'), e4 = finalStage(LORD_REGS.find(x => x.final), FB.shadows.length + si, si, { x: G.player.x + 5, y: G.player.y });
      const I = (G.lordDraw || []).find(o => o.kind === 'islands' && o.e === e4);
      if (!I) bad.push('혈해에 피바다가 안 섬');
      else {
        const hp0 = G.player.maxHp = G.player.hp = 1e6; let off = 0;
        for (let i = 0; i < 120; i++) { G.player.x = e4.x; G.player.y = e4.y; if (!onIsland(I.P, I.t, I.list, G.player.x, G.player.y)) off++; step(1 / 30); if (i % 15 === 0) render(); }
        if (!off || G.player.hp >= hp0) bad.push(`피 위에 서 있어도 안 맞음(섬 밖 ${off}프레임)`);
        if (!onIsland(I.P, I.t, I.list, I.list[0][0], I.list[0][1])) bad.push('섬 가운데가 섬 위가 아님');
        if (!(I.R < I.P.radius && I.R >= I.P.minRadius)) bad.push(`섬 반경이 안 줄어듦(${I.R})`);
        names.push('피바다');
      }
      localStorage.removeItem('cheonha_meta2');
    } catch (err) { bad.push('오류: ' + err.message + ' ' + (err.stack || '').split('\n')[1]); }
    return { bad, names };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: `${label}(봉인석 7·현경, 상대마다 무적 8초)`, res: `${r.names.length}차례 — ${r.names.join('→')}` });
  await p.ctx.close();
}

// 서장 끝 → 침방(첫 환혼) → 한 생 → 정산 → 침방, 휴대폰 화면(WP-14e: 시안 #first= 대신 합친 프로토타입 한 판에서)
async function flowRuns(browser, base) {
  const label = '이어 받기';
  const p = await openPage(browser, base + '/', label, { width: 360, height: 780 });
  await p.page.waitForTimeout(500);
  await p.page.evaluate(() => { try { localStorage.removeItem('cheonha_meta2'); } catch (e) { /* 새 혼으로 */ } });
  const cands = await p.page.evaluate(() => __hyeolu.prologueEnd(900, 'ilryu').map(c => c.sect).join('·'));
  const ov0 = (await liveCheck(p, label + ' 첫 환혼', 300, PROTO_SCREENS)).join('·');
  if (ov0 !== 'inn' || cands !== 'shaolin·gaebang·namgung') problems.push(`${label}: 서장 끝 뒤 첫 환혼 침방이 아님(${ov0}, 후보 ${cands})`);
  await shot(p, 'proto_first_inn_phone');
  await p.page.evaluate(() => __hyeolu.pick(0));
  await p.page.waitForTimeout(1500);
  const st = await p.page.evaluate(() => { const b = __hyeolu.body(), s = __hyeolu.soul(); return { sect: b && b.id, prologue: s.prologue }; });
  if (st.sect !== 'shaolin' || !st.prologue) problems.push(`${label}: 소림 첫 생이 시작되지 않았거나 서장 정산이 없음(${JSON.stringify(st)})`);
  await shot(p, 'proto_first_life_phone');
  await p.page.evaluate(() => __hyeolu.die());
  await liveCheck(p, label + ' 정산', 300, PROTO_SCREENS);
  await shot(p, 'proto_settle_phone');
  await p.page.click('#again').catch(e => problems.push(`${label}: 정산 화면 '윤회' 단추를 못 누름 ${e.message.split('\n')[0]}`));
  await p.page.waitForTimeout(500);
  const ov = (await liveCheck(p, label + ' 침방', 300, PROTO_SCREENS)).join('·');
  if (ov !== 'inn') problems.push(`${label}: 정산 뒤 침방이 아님(${ov})`);
  const lives = await p.page.evaluate(() => __hyeolu.soul().lives);
  if (lives !== 1) problems.push(`${label}: 첫 생을 마쳤는데 혼 기록 생 횟수가 ${lives}`);
  await shot(p, 'proto_inn_phone');
  flush(p, label);
  rows.push({ what: '서장 끝 → 침방·첫 생·정산·침방 360x780', res: `${st.sect || '없음'} 첫 생, 서장 정산 ${st.prologue ? JSON.stringify(st.prologue).slice(0, 60) : '없음'} → ${ov}` });
  await p.ctx.close();
}

// 무공 해금·절기(WP-17~19): 혼 기록으로 연 무공이 한 생 판 레벨업 풀에 드는지, 정산이 도전 과제를 여는지,
// 해금 무공 일곱(뇌부 포함)을 절기로 15초씩 돌려 피해가 나고 값이 안 깨지는지
async function weaponRuns(browser, base) {
  const label = '무공 해금·절기';
  const p = await openPage(browser, base + '/?life=kunlun', label);
  await p.page.evaluate(() => localStorage.setItem('cheonha_meta2', JSON.stringify({ v: 2, bossKills: { hyeolheo: 1 }, unlocks: ['dash_300_one_run'], talismans: 9 })));
  await p.page.goto(base + '/?life=kunlun', { waitUntil: 'load' });
  const r = await p.page.evaluate(() => {
    const bad = [], dealt = {};
    startRun('full'); G.auto = true; running = false;
    if (G.weapons[0].id !== 'thunder_talisman') bad.push(`곤륜 시작 무공이 ${G.weapons[0].id}`);
    for (const id of ['taiji_sword', 'pear_spear']) if (!G.wpool.includes(id)) bad.push(`해금한 ${id} 가 풀에 없음`);
    for (const id of ['sonic_qin', 'chain_sickle']) if (G.wpool.includes(id)) bad.push(`안 연 ${id} 가 풀에 있음`);
    G.kills = 5000; G.talis = 1; const st = lifeSettle();
    for (const t of ['kills_5000_one_run', 'seal_talisman_10_total']) if (!st.newUnlocks.includes(t)) bad.push(`정산이 ${t} 를 안 엶`);
    for (const id of ['thunder_talisman', 'taiji_sword', 'chain_sickle', 'blood_claw', 'sonic_qin', 'pear_spear', 'falling_petals']) {
      startRun('full'); G.auto = true; running = false; G.t = 300; G.gm = 5;
      G.weapons = [{ id, lv: 8, cd: 0.4, evolved: true, dealt: 0, n: 0 }];
      for (let i = 0; i < 30 * 15; i++) {
        G.player.hp = G.player.maxHp; step(1 / 30);
        if (id === 'pear_spear' && i % 60 === 30) { G.player.dashCharges = 1; G.player.fx = 1; G.player.fy = 0; doDash(); }   // 백화난무창 경공 길 창격(QA-89)도 돌게
        if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
        if (i % 15 === 0) render();
        if (![G.player.x, G.player.y].every(Number.isFinite)) { bad.push(`${id} 값 깨짐`); break; }
      }
      dealt[id] = Math.round(G.weapons[0].dealt);
      if (!(dealt[id] > 0)) bad.push(`${id} 절기 피해 0`);
    }
    // QA-88 비전 매화삼롱: 음공·낙화검우·매화심법 Lv5 면 열리고, 음공 세 번째마다 낙화검우 꽃잎이 몸 둘레를 돈다(낙화검우 자체는 쿨을 길게 둬 안 쏨)
    startRun('full'); G.auto = true; running = false; G.t = 300; G.gm = 5;
    G.weapons = [{ id: 'sonic_qin', lv: 5, cd: 0.4, evolved: false, dealt: 0, n: 0 }, { id: 'falling_petals', lv: 5, cd: 999, evolved: false, dealt: 0, n: 0 }];
    G.passives = [{ id: 'maehwa', lv: 5 }];
    let storm = 0;
    for (let i = 0; i < 30 * 20; i++) {
      G.player.hp = G.player.maxHp; G.weapons[1].cd = 999; step(1 / 30);
      if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
      storm = Math.max(storm, G.projs.filter(q => q.whirl > 0).length);
    }
    if (!G.syn.secrets.has('maehwa_samnong')) bad.push('매화삼롱이 안 열림');
    else if (!storm) bad.push('매화삼롱 폭풍이 안 일어남');
    dealt.maehwa_samnong = Math.round(G.weapons[1].dealt);
    localStorage.removeItem('cheonha_meta2');
    return { bad, dealt };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: '무공 해금·절기 일곱 15초 + 매화삼롱 20초', res: Object.entries(r.dealt).map(([k, v]) => `${k} ${v}`).join(' · ') });
  await p.ctx.close();
}

// 비급 층(WP-44): 남궁 판에서 쌍검합벽 조건을 갖추면 잠긴 채 찢긴 비급 → 정산이 혼에 올림 → 장경각 복원 → 다음 생 켜짐. 침방 벽 지도(WP-45)도 그려 봄
async function manualRuns(browser, base) {
  const label = '비급 층·장경각';
  const p = await openPage(browser, base + '/?life=namgung', label);
  await p.page.evaluate(() => localStorage.setItem('cheonha_meta2', JSON.stringify({ v: 2, prologue: true, lives: 1, qi: 9000, stones: ['a', 'b'] })));
  await p.page.goto(base + '/?life=namgung', { waitUntil: 'load' });
  const r = await p.page.evaluate(() => {
    const bad = [], two = () => { for (const [id, lv] of [['samjae_sword', 4], ['changcheon_qi', 4]]) { const w = G.weapons.find(x => x.id === id); if (w) w.lv = lv; else G.weapons.push({ id, lv, cd: 0, evolved: false, dealt: 0, n: 0 }); } updateSynergy(); takeDoneoAll(); };
    startRun('full'); running = false; two();
    if (link('ssanggeom')) bad.push('복원 전 쌍검합벽이 켜짐');
    if (!G.syn.torn.has('ssanggeom')) bad.push('찢긴 비급 후보에 안 오름');
    const st = lifeSettle(); if (!st.newTorn.includes('ssanggeom')) bad.push('정산 newTorn 에 없음');
    const m = recordLife(st); if (!(m.torn || []).includes('ssanggeom')) bad.push('혼 기록 torn 에 없음');
    const lib = INN_F.find(x => x.id === 'library'), rep = lib.underRepair; lib.underRepair = false;
    openInn(); innRestore('ssanggeom'); lib.underRepair = rep;
    if (!(soulLoad().restored || []).includes('ssanggeom')) bad.push('장경각 복원이 안 됨');
    const cv = $('innmap'); if (!cv || !cv.getContext('2d').getImageData(cv.width / 2, cv.height / 2, 1, 1).data[3]) bad.push('침방 지도가 비었음');
    $('inn').hidden = true; overlay = null;
    startRun('full'); running = false; two();
    if (!link('ssanggeom')) bad.push('복원 뒤에도 쌍검합벽이 꺼짐');
    for (let i = 0; i < 30 * 5; i++) { step(1 / 30); if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); } if (i % 15 === 0) render(); }
    localStorage.removeItem('cheonha_meta2');
    return { bad };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: '비급 잠김 → 찢긴 비급 → 복원 → 켜짐', res: r.bad.length ? '문제' : '통과' });
  await p.ctx.close();
}

// 연환 셋(LK-02): 금강후·점혈창·혈독을 1장 판(혼 기록 없음 → 비급 층도 열림)에서 켜고 몇 초 돌려 실제로 일이 나는지
async function linkRuns(browser, base) {
  const label = '연환 금강후·점혈창·혈독';
  const p = await openPage(browser, base + '/', label);
  const r = await p.page.evaluate(() => {
    const bad = [], seen = { roar: 0, pressed: 0, spread: 0 };
    startRun('full'); running = false;
    G.weapons = [];
    for (const id of ['nahan_fist', 'sonic_qin', 'flash_finger', 'pear_spear', 'poison_mist', 'blood_claw']) G.weapons.push({ id, lv: 4, cd: 0, evolved: false, dealt: 0, n: 0 });
    updateSynergy();
    if (link('geumganghu')) bad.push('돈오 전에 금강후가 켜짐');
    if (!G.syn.doneo.some(d => d.id === 'geumganghu' && !d.grand)) bad.push('금강후 돈오 카드가 안 뜸');
    takeDoneoAll();   // 돈오(20장): 카드를 집어야 켜짐
    for (const id of ['geumganghu', 'jeomhyeol', 'hyeoldok']) if (!link(id)) bad.push(`${id} 가 안 켜짐`);
    // 대성: 두 무공이 doneoGrandLevel 이면 대성 돈오 → 효과 값 doneoGrandMultiplier 배
    for (const w of G.weapons) if (w.id === 'nahan_fist' || w.id === 'sonic_qin') w.lv = 8;
    updateSynergy();
    if (!G.syn.doneo.some(d => d.id === 'geumganghu' && d.grand)) bad.push('금강후 대성 카드가 안 뜸');
    const r0 = linkP('geumganghu', 'radiusBonus'); takeDoneoAll();
    if (Math.abs(linkP('geumganghu', 'radiusBonus') - r0 * B.levelUp.doneoGrandMultiplier) > 1e-9) bad.push('대성 뒤 금강후 값이 배율만큼 안 큼');
    const ae = addEffect; addEffect = (k, x, y, o) => { if (k === 'burst' && o && o.color === '#6B3A4C') seen.spread++; return ae(k, x, y, o); };
    // 적을 몸 둘레에 촘촘히 세워 둔다(시간이 짧아 스폰만으로는 모자람)
    G.player.hp = G.player.maxHp = 1e9;
    for (let i = 0; i < 20 * 10; i++) {
      if (i % 10 === 0) for (let k = 0; k < 12; k++) { const a = Math.random() * Math.PI * 2, d = 1 + Math.random() * 3; spawnEnemy('sigang', G.player.x + Math.cos(a) * d, G.player.y + Math.sin(a) * d); }
      step(1 / 20);
      if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
      if (G.t < (G.fistUntil || 0)) seen.roar++;
      if (G.enemies.some(e => (e.pressed || 0) > G.t)) seen.pressed++;
      if (i % 15 === 0) render();
    }
    addEffect = ae;
    if (!seen.roar) bad.push('나한권 때리는 동안(fistUntil)이 한 번도 안 섬');
    if (!seen.pressed) bad.push('섬광지가 혈도를 짚은 적이 없음');
    if (!seen.spread) bad.push('혈독 번짐이 한 번도 안 남');
    return { bad, seen };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: '연환 금강후·점혈창·혈독 10초', res: r.bad.length ? '문제' : `통과(금강후 ${r.seen.roar}·혈도 ${r.seen.pressed}·혈독 번짐 ${r.seen.spread})` });
  // QA-139 차력타력·견인타·취중매화: 태극검·쇄겸술·취선봉·낙화검우 Lv4, 먼 둘레에 시강을 세워 끌려온 적이 튕기고 꽃잎이 감기는지
  const r2 = await p.page.evaluate(() => {
    const bad = [];
    startRun('full'); running = false; G.weapons = [];
    for (const id of ['taiji_sword', 'chain_sickle', 'drunken_staff', 'falling_petals']) G.weapons.push({ id, lv: 4, cd: 0, evolved: false, dealt: 0, n: 0 });
    updateSynergy(); takeDoneoAll();
    for (const id of ['charyeok', 'gyeonin', 'chwijung']) if (!link(id)) bad.push(`${id} 가 안 켜짐`);
    G.player.hp = G.player.maxHp = 1e9; G.linkFired = {};
    G.weapons.find(w => w.id === 'drunken_staff').mastered = true;   // 대성 금빛 테두리(10장 '무공 성취')도 같이 — 취선봉 효과에만 gild
    let nan = false, gild = 0, wrongGild = 0;
    for (let i = 0; i < 20 * 15; i++) {
      if (i % 10 === 0) for (let k = 0; k < 10; k++) { const a = Math.random() * Math.PI * 2, d = 3 + Math.random() * 5; spawnEnemy('sigang', G.player.x + Math.cos(a) * d, G.player.y + Math.sin(a) * d); }
      for (const e of G.enemies) if (!e.qa139) { e.qa139 = 1; e.hp = e.maxHp = 1e5; }   // 사슬 한 방에 쓰러지면 끌려온 적이 안 남음
      step(1 / 20);
      if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
      if (G.enemies.some(e => !Number.isFinite(e.x) || !Number.isFinite(e.hp))) nan = true;
      gild += G.effects.filter(f => f.gild).length; wrongGild += G.projs.filter(q => q.gild && q.w && q.w.id === 'falling_petals' && !q.whirl).length;
      if (i % 15 === 0) render();
    }
    if (nan) bad.push('적 자리나 기혈이 NaN');
    if (!gild) bad.push('대성 취선봉 효과에 금빛 테두리가 없음');
    if (wrongGild) bad.push('대성 아닌 낙화검우 탄에 금빛 테두리');
    for (const id of ['charyeok', 'gyeonin', 'chwijung']) if (!G.linkFired[id]) bad.push(`${id} 가 한 번도 안 남`);
    return { bad, f: G.linkFired };
  });
  for (const b of r2.bad) problems.push(`연환 차력·견인·취중: ${b}`);
  rows.push({ what: '연환 차력타력·견인타·취중매화 15초', res: r2.bad.length ? '문제' : `통과(차력 ${r2.f.charyeok}·견인 ${r2.f.gyeonin}·취중 ${r2.f.chwijung})` });
  await p.ctx.close();
}

// 6단 한 수(QA-126·127): 병기 열마다 신병 + 대표 무공 절기면 한 수가 실제로 도는지, 명병이면 안 도는지(취선장은 적을 단단하게, 청린비는 적을 미리 중독시켜 둠)
async function sixthRuns(browser, base) {
  const label = '6단 한 수 열';
  const p = await openPage(browser, base + '/', label);
  const r = await p.page.evaluate(() => {
    const bad = [], seen = {};
    const cases = [['vajra_beads', 'nahan_fist'], ['mumyeong_iron_sword', 'samjae_sword'], ['plum_blossom_sword', 'falling_petals'], ['thunder_seal', 'thunder_talisman'], ['drunken_immortal_staff', 'drunken_staff'], ['black_tortoise_sword', 'taiji_sword'], ['water_parting_sickle', 'chain_sickle'], ['azure_scale_dagger', 'flying_dagger'], ['changcheon_blade', 'changcheon_qi'], ['blood_claw_gauntlet', 'blood_claw']];
    for (const [gid, wid] of cases) for (const on of [true, false]) {
      startRun('full'); running = false;
      G.weapons = [{ id: wid, lv: 8, cd: 0, evolved: true, dealt: 0, n: 0 }];
      G.gear = { id: gid, grade: on ? GEAR.grades.length - 1 : GEAR.grades.length - 2 };
      G.player.hp = G.player.maxHp = 1e9;
      let bells = 0, guard = 1, swords = 0, plums = 0, bolts = 0, drunk = 0, taiji = 0, flail = 0, bloom = 0, planted = 0, allies = 0;
      const he = hurtEnemy; hurtEnemy = (e, d, w, ...rest) => { if (w && G.sxBell && w === G.sxBell.w && G.t < G.sxBell.until) bells++; if (G.sxFlail && w === G.sxFlail.w) flail++; if (G.sxBloomCur > 0) bloom++; return he(e, d, w, ...rest); };
      let brands = 0, dues = 0; const sk = sixthOnKill; sixthOnKill = e => { if (e.brand) dues++; sk(e); }; const sb = sixthBrand; sixthBrand = w => { sb(w); brands += G.enemies.filter(e => e.brand).length; };
      const ae = addEffect; addEffect = (k, x, y, o) => { if (k === 'arc' && o && o.gold && G.sxSwordNext) swords++; if (k === 'burst' && o && o.color === '#E8A0B4') plums++; if (k === 'bolt' && o && o.color === '#FFD161') bolts++; if (k === 'ring' && o && o.color === '#C98A3A') drunk++; if (k === 'ring' && o && o.color === '#C9A227' && G.sxTaijiNext) taiji++; if (k === 'bolt' && o && o.color === '#9FC3E8') planted++; return ae(k, x, y, o); };
      for (let i = 0; i < 20 * 15; i++) {
        if (i % 10 === 0) for (let k = 0; k < 14; k++) { const a = Math.random() * Math.PI * 2, d = (wid === 'falling_petals' ? 5 : 1) + Math.random() * 5; const e = spawnEnemy('sigang', G.player.x + Math.cos(a) * d, G.player.y + Math.sin(a) * d); if (e && wid === 'flying_dagger') e.poison = 9; }
        if (wid === 'drunken_staff' && i % 10 === 0) for (const e of G.enemies) if (!e.tough) { e.tough = true; e.hp = e.maxHp = 1e7; }
        step(1 / 20);
        if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
        guard = Math.min(guard, sixthGuardMul()); allies = Math.max(allies, (G.thralls || []).filter(t => t.sixth).length);
        if (i % 30 === 0) render();
      }
      if (wid === 'thunder_talisman') {   // 낙인 벼락은 낙뢰가 낙인 적을 한꺼번에 쓸어 가면 잘 안 보여서 한 번은 손으로: 낙인 여섯 중 하나를 쓰러뜨리면 다음 틱에 벼락
        G.enemies.length = 0; for (let k = 0; k < 8; k++) spawnEnemy('sigang', G.player.x + 2 + k, G.player.y);
        for (const e of G.enemies) e.hp = e.maxHp = 1e9;
        rebuildGrid(); sixthBrand(G.weapons[0]); const br = G.enemies.filter(e => e.brand);
        if (on && br.length !== Math.min(8, GEAR_BY[gid].sixth.params.targets)) bad.push(`낙인이 ${br.length} 마리`);
        if (br.length) { killEnemy(br[0]); G.weapons[0].cd = 99; step(1 / 20); }
      }
      hurtEnemy = he; addEffect = ae; sixthBrand = sb; sixthOnKill = sk;
      const n = { nahan_fist: bells, samjae_sword: swords, falling_petals: plums, thunder_talisman: bolts, drunken_staff: drunk, taiji_sword: taiji, chain_sickle: flail, flying_dagger: bloom, changcheon_qi: planted, blood_claw: allies }[wid];
      if (on && !n) bad.push(`${gid} 신병인데 한 수가 한 번도 안 돎`);
      if (!on && n) bad.push(`${gid} 명병인데 한 수가 돎(${n})`);
      if (on && wid === 'nahan_fist' && guard > 0.71) bad.push(`금종 안 받는 피해가 ${guard}`);
      if (on && wid === 'blood_claw' && allies > GEAR_BY[gid].sixth.params.max) bad.push(`강시 아군이 ${allies}`);
      if (on) seen[gid] = n;
    }
    return { bad, seen };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: '6단 한 수 열 15초씩', res: r.bad.length ? '문제' : `통과(${Object.entries(r.seen).map(([k, v]) => k + ' ' + v).join('·')})` });
  await p.ctx.close();
}

// 합격 절기 모양(QA-133): 두 절기 Lv8 을 합친 뒤 15초 — 태극뇌정검은 창천검기가 안 쏘고 태극검 칼질에 낙뢰, 당문절명은 튕긴 자리 독안개, 취나한은 권경 여덟 줄 + 기절
async function fusionRuns(browser, base) {
  const label = '합격 절기 셋';
  const p = await openPage(browser, base + '/', label);
  const r = await p.page.evaluate(() => {
    const bad = [], seen = {};
    for (const f of FUSIONS) {
      startRun('full'); running = false;
      G.weapons = f.from.map(e => ({ id: EVO_W[e], lv: 8, cd: 0, evolved: true, dealt: 0, n: 0 }));
      G.fusions = [f.id]; G.player.hp = G.player.maxHp = 1e9;
      let follow = 0, bolts = 0, mists = 0, fists = 0, stuns = 0;
      const fw = fireWeapon; fireWeapon = w => { if (fusedFollower(w)) follow++; return fw(w); };
      const lg = lightning; lightning = (...a) => { bolts++; return lg(...a); };
      const bm = bounceMist; bounceMist = (...a) => { mists++; return bm(...a); };
      for (let i = 0; i < 20 * 15; i++) {
        if (i % 10 === 0) for (let k = 0; k < 14; k++) { const a = Math.random() * Math.PI * 2, d = 1 + Math.random() * 5; spawnEnemy('sigang', G.player.x + Math.cos(a) * d, G.player.y + Math.sin(a) * d); }
        step(1 / 20);
        fists = Math.max(fists, G.projs.filter(q => q.stunHit).length); stuns = Math.max(stuns, G.enemies.filter(e => e.stun > 0).length);
        if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); }
        if (i % 30 === 0) render();
      }
      fireWeapon = fw; lightning = lg; bounceMist = bm;
      if (follow) bad.push(`${f.id} 짝 무공이 쏨(${follow})`);
      const n = { taiji_thunder: bolts, tang_jeolmyeong: mists, chwi_nahan: fists }[f.id];
      if (!n) bad.push(`${f.id} 모양이 한 번도 안 돎`);
      if (f.id === 'chwi_nahan' && fists < f.params.directions) bad.push(`취나한 권경이 ${fists} 줄`);
      seen[f.id] = n;
    }
    return { bad, seen };
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: '합격 절기 셋 15초씩', res: r.bad.length ? '문제' : `통과(${Object.entries(r.seen).map(([k, v]) => k + ' ' + v).join('·')})` });
  await p.ctx.close();
}

// 문파의 위기(GU-11m): 개방 몸은 제 땅에서 개방 총타 위기를 겪고 60초 버텨 막는다, 소림 몸은 그 시각 멀리 있어 무너지고 혈운이 짙어진다
async function crisisRuns(browser, base) {
  for (const [sect, want] of [['gaebang', 'blocked'], ['shaolin', 'fallen']]) {
    const label = `문파의 위기 ${sect}`;
    const p = await openPage(browser, base + '/?life=' + sect, label);
    const r = await p.page.evaluate((want) => {
      const bad = [];
      try {
        startRun('full'); G.auto = false; running = false;
        const c = CRISES.find(x => x.e.id === 'gaebang_scatter');
        if (!c) return { bad: ['gaebang_scatter 사건이 데이터에 없음'], st: '' };
        G.player.maxHp = G.player.hp = 1e9;
        G.t = (c.e.atSeconds - 0.5) / G.timeScale;
        for (let i = 0; i < 30 * 65 && !['blocked', 'fallen'].includes((G.crisis || {})[c.e.id]); i++) { G.player.hp = G.player.maxHp; step(1 / 30); if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); } }
        const st = (G.crisis || {})[c.e.id];
        if (st !== want) bad.push(`${c.e.id} 이 ${want} 가 아니라 ${st}`);
        if (want === 'blocked' && !lifeSettle().rows.some(x => x[0].startsWith('처음 막은 문파의 위기'))) bad.push('정산에 막은 위기 줄 없음');
        if (want === 'fallen' && Math.abs(crisisDensity('songshan') - CRISIS.fallenEachDensity) > 1e-6) bad.push(`무너진 뒤 숭산 농도 덧이 ${crisisDensity('songshan')}`);
        return { bad, st };
      } catch (err) { return { bad: ['오류: ' + err.message], st: '' }; }
    }, want);
    for (const b of r.bad) problems.push(`${label}: ${b}`);
    flush(p, label);
    rows.push({ what: label, res: r.bad.length ? '문제' : `통과(${r.st})` });
    await p.ctx.close();
  }
}
// 일일 도전(MO-01): mode:daily 가 열린 혼이면 침방에 단추가 뜨고, 같은 날 같은 몸, 끝나면 혼이 시작 때 그대로(Core DailyChallenge.Sandbox)
async function dailyRun(browser, base) {
  const label = '일일 도전';
  const p = await openPage(browser, base + '/?life=shaolin', label);
  const r = await p.page.evaluate(() => {
    const bad = [];
    try {
      const m0 = innMeta(); m0.lives = 3; m0.qi = 1234; m0.unlocks = ['mode:daily']; soulSave(m0);
      openInn();
      if ($('indaily').hidden) bad.push('침방에 일일 도전 단추가 없음');
      const a = dailyBody(), b = dailyBody();
      if (a.sect !== b.sect || a.traits.join() !== b.traits.join() || a.female !== b.female) bad.push('같은 날 몸이 다름');
      const before = localStorage.getItem(SOUL_KEY);
      startDaily(); G.auto = false; running = false;
      if (!G.daily || G.body.id !== a.sect) bad.push(`일일 도전 몸이 아님(${G.body && G.body.id})`);
      G.player.maxHp = G.player.hp = 1e9;
      for (let i = 0; i < 30 * 40; i++) { G.player.hp = G.player.maxHp; step(1 / 30); if (overlay) { overlay = null; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); } }
      running = true; endRun(false);
      if (localStorage.getItem(SOUL_KEY) !== before) bad.push('끝난 뒤 혼이 시작 때와 다름');
      if (!(store.get('daily') || {})[dailyKey()]) bad.push('오늘 기록이 안 남음');
      return { bad, sect: a.sect };
    } catch (err) { return { bad: ['오류: ' + err.message], sect: '' }; }
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: label, res: r.bad.length ? '문제' : `통과(${r.sect})` });
  await p.ctx.close();
}
// 보스 연전(MO-02): 봉인 엔딩 뒤 열린 혼으로 현경 문턱까지 레벨업을 처음에 다 골라 시작(11-26 #69), 주인 일곱을 차례로, 다 넘으면 가장 빠른 시간만 남고 혼은 그대로
async function rushRun(browser, base) {
  const label = '보스 연전';
  const p = await openPage(browser, base + '/?life=shaolin', label);
  const r = await p.page.evaluate(() => {
    const bad = [];
    try {
      const m0 = innMeta(); m0.lives = 5; m0.unlocks = ['mode:boss_rush']; m0.endingsSeen = ['seal']; soulSave(m0);
      openInn();
      if ($('inrush').hidden) bad.push('침방에 보스 연전 단추가 없음');
      const before = localStorage.getItem(SOUL_KEY);
      toggleRush(); chooseLife(0); G.auto = false; running = false;
      if (!G.rush) bad.push('연전 판이 아님');
      if (G.realm.id !== BR.startRealm) bad.push(`시작 경지 ${G.realm.id}`);
      { const R = REALMS.find(x => x.id === BR.startRealm); if (G.level !== R.level || G.pendingLevels < R.level - 1) bad.push(`시작 Lv${G.level}, 고를 레벨업 ${G.pendingLevels}(현경 문턱 ${R.level})`); }
      // 주인 곁 1m 에 세워 둔다(2026-11-26): 자동 조종은 주인을 피해 다녀 근접 무공(나한권 1.8m)이 20초 내내 한 번도 안 닿는 판이 있었다.
      //   여기서 보려는 건 '연전 주인이 맞는다(무적이 아니다)'라서 자리는 고정. 기혈 9만을 깎는 속도는 결정 #69 몫
      G.player.maxHp = G.player.hp = 1e9; G.auto = false;
      for (let i = 0; i < 30 * 20; i++) { G.player.hp = G.player.maxHp; { const L = G.lordF; if (L) { G.player.x = L.x + 1; G.player.y = L.y; } } step(1 / 30); if (overlay) { overlay = null; G.pendingLevels = 0; ['levelup', 'brk', 'chest', 'find', 'evopick'].forEach(x => $(x).hidden = true); } }
      if (!G.lordF || !isFinite(G.lordF.hp) || !(G.lordF.hp < G.lordF.maxHp)) bad.push(`20초 싸워도 첫 주인 기혈이 그대로(${G.lordF && G.lordF.hp})`);
      G.auto = false;
      const order = rushOrder(), seen = [];
      for (let k = 0; k < order.length && running === false; k++) {
        for (let i = 0; i < 10 && !G.lordF; i++) step(1 / 30);
        const e = G.lordF; if (!e) { bad.push(`${k + 1}번째 주인이 안 섬`); break; }
        seen.push(e.lord);
        const def = BOSS_BY[e.lordBoss], base = def.phases ? def.phases.reduce((a, b) => a + b, 0) : def.health;
        if (Math.abs(e.maxHp - base * lordHpMult(BR.healthMinute)) > 1e-6) bad.push(`${def.id} 기혈 ${e.maxHp}`);
        const lv0 = G.pendingLevels; running = true; e.hp = 0; lordDown(e); e.dead = true;
        if (G.rush.i < order.length && G.pendingLevels - lv0 !== BR.levelUpsPerKill) bad.push(`${def.id} 뒤 레벨업 ${G.pendingLevels - lv0}`);
        if (G.rush.i < order.length) { running = false; G.pendingLevels = 0; G.enemies = G.enemies.filter(x => x !== e); }
      }
      if (seen.join() !== order.map(x => x.id).join()) bad.push(`차례가 다름 ${seen.join()}`);
      if (!G.rush.done) bad.push('다 넘지 못함');
      const after = soulLoad(), b0 = JSON.parse(before);
      if (!(after.bossRushBest >= 0)) bad.push('가장 빠른 시간이 혼에 안 남음');
      delete after.bossRushBest; if (JSON.stringify(after) !== JSON.stringify(b0)) bad.push('끝난 뒤 혼이 가장 빠른 시간 말고도 바뀜');
      { const extra = G.enemies.filter(x => !x.boss && !x.dead && !x.summon && !x.cloneOf); if (extra.length) bad.push('잡몹이 나옴 ' + [...new Set(extra.map(x => x.type + (x.xp === 0 ? '(xp0)' : '')))].join(',')); }
      return { bad, n: seen.length };
    } catch (err) { return { bad: ['오류: ' + err.message + ' ' + (err.stack || '').split('\n')[1]], n: 0 }; }
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: label, res: r.bad.length ? '문제' : `통과(주인 ${r.n})` });
  await p.ctx.close();
}
// 혈월의 밤 2막(GU-11h4): 현경·봉인석 모자람·30분이면 그림자 대신 무너진 문파 땅의 주인이 곁으로 모여든다
async function gatheringRun(browser, base) {
  const label = '모여드는 땅의 주인';
  const p = await openPage(browser, base + '/?life=shaolin', label);
  const r = await p.page.evaluate(() => {
    const bad = [];
    try {
      startRun('full'); G.auto = false; running = false;
      G.realm = REALMS.find(x => x.id === LR.finalRequires.realm); recomputeStats();
      G.crisis = { wudang_barrier: 'fallen', danggata_poison: 'fallen' };
      G.t = (LE.gatheringLords.fromMinute * 60 - 1) / G.timeScale; G.player.maxHp = G.player.hp = 1e9;
      for (let i = 0; i < 60; i++) { G.player.hp = G.player.maxHp; step(1 / 30); }
      if (G.shadow) bad.push('그림자가 나옴');
      const e = G.lordF;
      if (!e || e.lord !== 'wudangsan') bad.push(`먼저 무너진 무당산 주인이 안 옴(${e && e.lord})`);
      else if (Math.hypot(e.x - G.player.x, e.y - G.player.y) > viewDiag()) bad.push('모여든 주인이 곁에 없음');
      if ((G.gathered || []).length !== 1) bad.push(`30분에 모여든 수 ${(G.gathered || []).length}`);
      // 60분: 혈월이 지며 좌화 정산
      running = true; G.t = (LE.endMinute * 60 + 0.5) / G.timeScale; step(1 / 30);
      if (running || G.endWay !== 'zuohwa' || overlay !== 'result') bad.push(`60분에 생이 안 닫힘(running ${running}, ${G.endWay}, ${overlay})`);
      return { bad, who: e ? e.name : '' };
    } catch (err) { return { bad: ['오류: ' + err.message], who: '' }; }
  });
  for (const b of r.bad) problems.push(`${label}: ${b}`);
  flush(p, label);
  rows.push({ what: label, res: r.bad.length ? '문제' : `통과(${r.who})` });
  await p.ctx.close();
}

(async () => {
  const srv = await serve();
  const base = `http://127.0.0.1:${srv.address().port}`;
  const browser = await chromium.launch();
  const t0 = Date.now();
  try {
    if (ONLY.includes('prologue')) await prologueRuns(browser, base);
    if (ONLY.includes('songshan')) await songshanRuns(browser, base);
    if (ONLY.includes('life')) await lifeRuns(browser, base);
    if (ONLY.includes('m3')) await m3Runs(browser, base);
    if (ONLY.includes('lords')) await lordRuns(browser, base);
    if (ONLY.includes('final')) await finalRuns(browser, base);
    if (ONLY.includes('crisis')) { await crisisRuns(browser, base); await gatheringRun(browser, base); }
    if (ONLY.includes('daily')) { await dailyRun(browser, base); await rushRun(browser, base); }
    if (ONLY.includes('flow')) await flowRuns(browser, base);
    if (ONLY.includes('weapons')) await weaponRuns(browser, base);
    if (ONLY.includes('manuals')) await manualRuns(browser, base);
    if (ONLY.includes('links')) await linkRuns(browser, base);
    if (ONLY.includes('sixth')) await sixthRuns(browser, base);
    if (ONLY.includes('fusion')) await fusionRuns(browser, base);
  } catch (e) { problems.push('점검 스크립트 오류: ' + (e.stack || e.message).split('\n').slice(0, 3).join(' | ')); }
  await browser.close(); srv.close();
  say('| 판 | 결과 |'); say('|---|---|');
  for (const r of rows) say(`| ${r.what} | ${r.res} |`);
  say('');
  for (const p of problems) say('X  ' + p);
  say(`문제 ${problems.length} (${Math.round((Date.now() - t0) / 1000)}초)`);
  process.exit(problems.length ? 1 : 0);
})();

// Port of HUD.cs / MenuUI.cs layout (version 1).
import { C, rect, panel, outline, label, bar, line, btn, field, vignette, hexc, css } from './ui2d.js';

export const KITINFO = [
  { name: '트윈 앵커 기어', tag: '양손 와이어 · 가스 분사 · 쌍검 (속도 = 데미지)', acc: hexc('#2EC4B6'), mob: 5, pow: 4, tough: 2,
    ctl: ['Q / E (누르고 있기) : 왼쪽/오른쪽 앵커 발사, 와이어로 당겨짐', '앵커 연결 중 Space : 가스 분사 가속', 'Shift : 가스 대시 (회피 무적)'] },
  { name: '웹 슬링어 슈트', tag: '거미줄 스윙 · 벽 타기 · 격투 콤보', acc: hexc('#E8344E'), mob: 5, pow: 3, tough: 3,
    ctl: ['Q / E (누르고 있기) : 거미줄 스윙 — 놓으면 반동 점프', 'Space : 2단 점프 / 벽에서 벽점프', 'W로 벽에 붙으면 : 벽 타고 오르기'] },
  { name: '로켓 브레이커', tag: '제트팩 · 작살 · 대형 해머 (받는 피해 -20%)', acc: hexc('#FF9F1C'), mob: 3, pow: 5, tough: 5,
    ctl: ['Space (공중에서 누르고 있기) : 제트팩 비행', 'Q / E : 작살 — 벽이면 끌려가고, 적이면 끌어옴', 'Shift : 로켓 돌진 (부딪힌 적 날려버림)'] },
];

function wrapLabel(ctx, x, y, w, text, size, c, lh) {
  ctx.font = `${size}px "NanumGothic"`;
  const words = text.split(' '); let lineStr = '', yy = y;
  for (const wd of words) {
    const test = lineStr ? lineStr + ' ' + wd : wd;
    if (ctx.measureText(test).width > w && lineStr) { label(ctx, x, yy, w, size + 4, lineStr, size, false, c, 'UL'); lineStr = wd; yy += lh; }
    else lineStr = test;
  }
  if (lineStr) label(ctx, x, yy, w, size + 4, lineStr, size, false, c, 'UL');
}

export function drawMenu1(ctx, st) {
  const W = 1920, H = 1080;
  rect(ctx, 0, 0, W, H, [0.02, 0.03, 0.06, 0.45]);
  rect(ctx, 0, 0, 820, H, [0.02, 0.03, 0.06, 0.55]);
  const x = 70;
  label(ctx, x, 50, 800, 110, 'SKYLASH', 96, true, C.White, 'ML');
  rect(ctx, x + 4, 158, 150, 6, C.Accent);
  label(ctx, x, 172, 760, 34, '와이어 액션 PvP 아레나 — 날아다니며 베고, 걸고, 내려찍어라', 28, true, C.Muted, 'ML');
  label(ctx, x, 236, 200, 30, '닉네임', 18, false, C.Muted);
  field(ctx, x, 264, 360, 46, st.name);
  label(ctx, x, 330, 400, 30, '장비 선택', 18, false, C.Muted);
  const cw = 236, ch = 330, gap = 14;
  for (let i = 0; i < 3; i++) {
    const k = KITINFO[i], rx = x + i * (cw + gap), ry = 360, sel = st.kit === i;
    panel(ctx, rx, ry, cw, ch, sel ? [k.acc[0] * 0.35, k.acc[1] * 0.35, k.acc[2] * 0.35, 0.95] : [0.07, 0.08, 0.12, 0.85]);
    if (sel) outline(ctx, rx, ry, cw, ch, k.acc);
    rect(ctx, rx + 16, ry + 18, 40, 6, k.acc);
    label(ctx, rx + 16, ry + 30, cw - 24, 34, k.name, 28, true, C.White, 'ML');
    wrapLabel(ctx, rx + 16, ry + 70, cw - 28, k.tag, 15, C.Muted, 19);
    const stat = (yy, n, v) => { label(ctx, rx + 16, yy, 60, 24, n, 15, false, C.Muted, 'UL', false); for (let j = 0; j < 5; j++) rect(ctx, rx + 68 + j * 30, yy + 7, 24, 9, j < v ? k.acc : [1, 1, 1, 0.12]); };
    stat(ry + 128, '기동', k.mob); stat(ry + 156, '공격', k.pow); stat(ry + 184, '맷집', k.tough);
    let ly = ry + 218;
    for (const c of k.ctl) { wrapLabel(ctx, rx + 16, ly, cw - 26, c, 15, [0.85, 0.88, 0.93, 1], 18); ly += 36; }
  }
  const sy = 712;
  label(ctx, x, sy, 220, 28, '마우스 감도  1.00', 18, false, C.Muted);
  slider(ctx, x + 220, sy + 10, 260, 0.3);
  label(ctx, x, sy + 36, 220, 28, '볼륨  80%', 18, false, C.Muted);
  slider(ctx, x + 220, sy + 46, 260, 0.8);
  label(ctx, x + 520, sy + 4, 200, 28, '☐  상하 반전', 18, false, C.Muted);
  label(ctx, x, H - 64, 760, 30, "친구와 하기: 한 명이 '방 만들기' → 화면의 참가 코드를 친구에게 → 친구는 코드 입력 후 '참가'", 15, false, C.Muted);

  const px = W - 640, py = 90, pw = 570;
  panel(ctx, px, py, pw, 700, [0.05, 0.06, 0.1, 0.9]);
  let cx = px + 32, cy = py + 26; const iw = pw - 64;
  label(ctx, cx, cy, iw, 40, '온라인 대전', 40, true, C.White, 'ML'); cy += 58;
  btn(ctx, cx, cy, iw, 64, '방 만들기  (참가 코드 발급)', C.Accent, 26); cy += 82;
  label(ctx, cx, cy, iw, 26, '친구의 참가 코드', 18, false, C.Muted); cy += 28;
  field(ctx, cx, cy, iw - 170, 56, 'K7Q2XM'); btn(ctx, cx + iw - 158, cy, 158, 56, '참가', C.Accent2); cy += 80;
  btn(ctx, cx, cy, iw, 52, '혼자 연습 (봇 3명과 대전)', [0.25, 0.3, 0.42, 1]); cy += 70;
  btn(ctx, cx, cy, iw, 44, '▼ IP로 직접 연결 (같은 와이파이 / VPN)', [0.16, 0.18, 0.25, 1]);
  btn(ctx, W - 190, H - 70, 150, 44, '게임 종료', [0.3, 0.12, 0.15, 1]);
}
function slider(ctx, x, y, w, v) { rect(ctx, x, y + 6, w, 4, [0.4, 0.4, 0.45, 1]); panel(ctx, x + w * v - 8, y - 1, 16, 18, [0.85, 0.85, 0.9, 1], 4); }

export function drawHud1(ctx, st) {
  const W = 1920, H = 1080;
  // name tags + damage numbers first (behind panels)
  for (const t of st.tags || []) {
    label(ctx, t.x - 150, t.y - 40, 300, 26, t.name, 24, true, t.color, 'MC');
    bar(ctx, t.x - 60, t.y - 10, 120, 7, t.hp, [1, 0.3, 0.3, 1], [0, 0, 0, 0.5]);
  }
  for (const n of st.numbers || []) label(ctx, n.x - 100, n.y - 30, 200, 60, String(n.v), n.big ? 44 * 1.3 : 30, true, n.color, 'MC');
  if (st.hurt) vignette(ctx, W, H, [0.9, 0.05, 0.08], 0.5);

  // crosshair
  const cx = W / 2, cy = H / 2, spread = 6 + Math.min(st.speed * 0.2, 10), col = [1, 1, 1, 0.9];
  rect(ctx, cx - 2, cy - 2, 4, 4, col);
  rect(ctx, cx - spread - 10, cy - 1, 10, 2, col); rect(ctx, cx + spread, cy - 1, 10, 2, col);
  rect(ctx, cx - 1, cy + spread, 2, 10, col); rect(ctx, cx - 1, cy - spread - 10, 2, 10, col);
  if (st.hitMarker) {
    const s = st.hitMarker === 'kill' ? 22 : 17, mc = st.hitMarker === 'kill' ? [1, 0.3, 0.25, 1] : [1, 1, 1, 1];
    for (const [sx, sy] of [[-1, -1], [1, -1], [-1, 1], [1, 1]]) line(ctx, cx + sx * s, cy + sy * s, cx + sx * s * 0.35, cy + sy * s * 0.35, 3, mc);
  }
  if (st.combo) label(ctx, cx + 70, cy - 80, 300, 60, st.combo + ' HIT', 44 * 1.2, true, [1, 0.8, 0.25, 1], 'ML');
  let sp = Math.round(st.speed) + ' m/s';
  if (st.mult) sp += `   <color=#FFD166>데미지 x${st.mult.toFixed(1)}</color>`;
  label(ctx, cx + 40, cy + 26, 400, 30, sp, 18, false, [1, 1, 1, Math.min(1, (st.speed - 4) / 10)]);

  // bottom panel
  const bw = 560, x = W / 2 - bw / 2, y = H - 120, k = KITINFO[st.kit];
  panel(ctx, x - 16, y - 46, bw + 32, 130, C.Panel);
  label(ctx, x, y - 40, 360, 32, k.name, 28, true, k.acc, 'ML');
  label(ctx, x + bw - 200, y - 40, 200, 32, `${st.hp} / 100`, 28, true, C.White, 'ML');
  rect(ctx, x, y, bw, 24, [0, 0, 0, 0.6]);
  rect(ctx, x, y, bw * st.ghost / 100, 24, [1, 1, 1, 0.85]);
  const t = Math.max(0, Math.min(1, (st.hp - 20) / 60));
  const hpc = [C.Danger[0] + (0.298 - C.Danger[0]) * t, C.Danger[1] + (0.851 - C.Danger[1]) * t, C.Danger[2] + (0.392 - C.Danger[2]) * t, 1];
  rect(ctx, x, y, bw * st.hp / 100, 24, hpc);
  for (let i = 1; i < 10; i++) rect(ctx, x + bw * i / 10, y, 2, 24, [0, 0, 0, 0.35]);
  const resName = st.kit === 0 ? '가스' : st.kit === 2 ? '연료' : '웹 집';
  label(ctx, x, y + 30, 80, 24, resName, 18, false, C.Muted, 'UL', false);
  bar(ctx, x + 80, y + 37, bw - 80, 12, st.res, st.kit === 2 ? C.Accent : C.Accent2, [0, 0, 0, 0.55]);
  const chip = (cx2, w, text, cd) => { rect(ctx, cx2, y + 56, w, 22, [1, 1, 1, 0.08]); if (cd > 0) rect(ctx, cx2, y + 56, w * cd, 22, [0, 0, 0, 0.55]); label(ctx, cx2 + 6, y + 57, w, 22, text, 15, false, cd > 0 ? C.Muted : C.White, 'UL', false); };
  chip(x, 130, 'Shift 대시', st.cdDash || 0);
  chip(x + 140, 170, st.kit === 0 ? '우클릭 회전베기' : st.kit === 1 ? '우클릭 거미줄' : '우클릭 내려찍기', st.cdSpecial || 0);
  if (st.kit === 2) chip(x + 320, 130, 'Q/E 작살', 0);

  // top
  panel(ctx, W / 2 - 260, 14, 520, 64, C.Panel);
  label(ctx, W / 2 - 260, 18, 520, 30, `내 킬 ${st.kills} / 15   ·   데스 ${st.deaths}`, 24, true, C.White, 'MC');
  label(ctx, W / 2 - 260, 48, 520, 26, st.lead, 24, true, C.Muted, 'MC', false);
  panel(ctx, 14, 14, 620, 62, C.Panel);
  label(ctx, 28, 20, 600, 28, '참가 코드  <b><color=#FFD166>K7Q2XM</color></b>   (C: 복사)', 18, false, C.White, 'UL', false);
  label(ctx, 28, 46, 600, 26, '플레이어 3명   ·   핑 38ms', 15, false, C.Muted, 'UL', false);
  // feed
  let fy = 96;
  for (const f of st.feed || []) {
    panel(ctx, W - 470, fy, 456, 34, [0.05, 0.06, 0.09, 0.7]);
    label(ctx, W - 458, fy + 5, 440, 26, f, 18, false, C.White, 'UL', false);
    fy += 40;
  }
  if (st.hint) label(ctx, W / 2 - 400, H - 255, 800, 30, 'F1 : 조작법   ·   Tab : 점수판   ·   1/2/3 : 장비 변경   ·   Esc : 메뉴', 24, true, [1, 1, 1, 0.75], 'MC');
}

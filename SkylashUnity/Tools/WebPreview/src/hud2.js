// Port of the redesigned HUD.cs / MenuUI.cs (v2).
import { C, rect, panel, outline, label, bar, line, btn, field, vignette, hexc, css, FONT } from './ui2d.js';

export const KITINFO2 = [
  { name: '트윈 앵커 기어', tag: '양손 와이어 · 가스 분사 · 쌍검 (속도 = 데미지)', acc: hexc('#2EC4B6'), mob: 5, pow: 4, tough: 2,
    ctl: ['Q / E (누르고 있기) : 왼쪽/오른쪽 앵커 발사, 와이어로 당겨짐', '앵커 연결 중 Space : 가스 분사 가속', 'Shift : 가스 대시 (회피 무적)', '좌클릭 : 쌍검 3연격 — 빠를수록 데미지 증가', '우클릭 : 회전 베기 (가스 소모, 고속 돌진 공격)', '가스는 땅에 있으면 빠르게 충전'] },
  { name: '웹 슬링어 슈트', tag: '거미줄 스윙 · 벽 타기 · 격투 콤보', acc: hexc('#9B7BFF'), mob: 5, pow: 3, tough: 3,
    ctl: ['Q / E (누르고 있기) : 거미줄 스윙 — 놓으면 반동 점프', 'Space : 2단 점프 / 벽에서 벽점프', 'W로 벽에 붙으면 : 벽 타고 오르기', 'Shift : 웹 집(순간 돌진, 회피 무적)', '좌클릭 : 잽-스트레이트-킥 콤보', '우클릭 : 거미줄 사격 — 맞으면 끌어오고 둔화'] },
  { name: '로켓 브레이커', tag: '제트팩 · 작살 · 대형 해머 (받는 피해 -20%)', acc: hexc('#FFBF1F'), mob: 3, pow: 5, tough: 5,
    ctl: ['Space (공중에서 누르고 있기) : 제트팩 비행', 'Q / E : 작살 — 벽이면 끌려가고, 적이면 끌어옴', 'Shift : 로켓 돌진 (부딪힌 적 날려버림)', '좌클릭 : 해머 2연타', '우클릭 (공중) : 내려찍기 — 높을수록 강함', '우클릭 (지상, 누르고 떼기) : 차지 어퍼컷'] },
];
const Muted = [0.68, 0.72, 0.8, 1];
const dark = a => [0.04, 0.05, 0.08, a];

function outlined(ctx, x, y, w, h, text, size, bold, c, align = 'MC', th = 2) {
  for (let i = 0; i < 8; i++) { const a = i * Math.PI / 4; label(ctx, x + Math.cos(a) * th, y + Math.sin(a) * th, w, h, text, size, bold, [0.05, 0.04, 0.06, (c[3] ?? 1) * 0.9], align, false); }
  label(ctx, x, y, w, h, text, size, bold, c, align, false);
}
function fade(ctx, x, y, w, h, c, fromLeft) {
  const g = ctx.createLinearGradient(x, 0, x + w, 0);
  const a0 = css(c, c[3]), a1 = css(c, 0);
  // SmoothStep(1, 0, t) alpha ramp
  for (let i = 0; i <= 8; i++) { const t = i / 8; const s = 1 - (t * t * (3 - 2 * t)); g.addColorStop(fromLeft ? t : 1 - t, css(c, c[3] * s)); }
  ctx.fillStyle = g; ctx.fillRect(x, y, w, h);
}
export function kitGlyph(ctx, x, y, s, kit, c) {
  const P = (a, b) => [x + a * s, y + b * s];
  const L = (a, b, w) => line(ctx, ...a, ...b, w, c);
  if (kit === 0) { L(P(0.22, 0.8), P(0.78, 0.2), s * 0.07); L(P(0.22, 0.2), P(0.78, 0.8), s * 0.07); L(P(0.16, 0.66), P(0.36, 0.86), s * 0.06); L(P(0.64, 0.86), P(0.84, 0.66), s * 0.06); }
  else if (kit === 1) {
    for (let i = 0; i < 3; i++) { const a = i * Math.PI / 3, dx = Math.cos(a) * 0.36, dy = Math.sin(a) * 0.36; L(P(0.5 - dx, 0.5 - dy), P(0.5 + dx, 0.5 + dy), s * 0.045); }
    for (let r = 1; r <= 2; r++) for (let i = 0; i < 6; i++) { const a0 = i * Math.PI / 3, a1 = (i + 1) * Math.PI / 3, rr = 0.15 * r; L(P(0.5 + Math.cos(a0) * rr, 0.5 + Math.sin(a0) * rr), P(0.5 + Math.cos(a1) * rr, 0.5 + Math.sin(a1) * rr), s * 0.035); }
  } else { L(P(0.5, 0.86), P(0.5, 0.36), s * 0.08); rect(ctx, x + s * 0.2, y + s * 0.14, s * 0.6, s * 0.24, c); rect(ctx, x + s * 0.44, y + s * 0.18, s * 0.12, s * 0.16, [c[0] * 0.5, c[1] * 0.5, c[2] * 0.5, 1]); }
}

export function drawMenu2(ctx, st) {
  const W = 1920, H = 1080;
  fade(ctx, 0, 0, 900, H, [0.02, 0.03, 0.06, 0.82], true);
  fade(ctx, W - 820, 0, 820, H, [0.02, 0.03, 0.06, 0.82], false);
  rect(ctx, 0, H - 6, W, 6, C.Accent);
  const x = 60;
  label(ctx, x - 4, 34, 820, 120, 'SKYLASH', 112, true, C.White, 'ML');
  line(ctx, x + 2, 150, x + 210, 150, 7, C.Accent); line(ctx, x + 222, 150, x + 262, 150, 7, C.Accent2);
  label(ctx, x, 162, 760, 34, '와이어 액션 PvP 아레나', 28, true, [1, 1, 1, 0.92], 'ML');
  label(ctx, x, 198, 760, 28, '날아다니며 베고, 걸고, 내려찍어라 — 최대 8인 온라인 대전', 18, false, Muted, 'UL', false);
  label(ctx, x, 246, 200, 24, '닉네임', 15, false, Muted, 'UL', false);
  field(ctx, x, 270, 400, 48, st.name);
  label(ctx, x, 338, 400, 24, '장비 선택  (1 / 2 / 3)', 15, false, Muted, 'UL', false);
  const ry = 362, rw = 620, rh = 92;
  for (let i = 0; i < 3; i++) {
    const k = KITINFO2[i], r = [x, ry + i * (rh + 10), rw, rh], sel = st.kit === i;
    panel(ctx, ...r, sel ? [k.acc[0] * 0.3, k.acc[1] * 0.3, k.acc[2] * 0.3, 0.95] : [0.06, 0.07, 0.11, 0.8]);
    if (sel) outline(ctx, ...r, k.acc);
    rect(ctx, r[0], r[1] + 12, 5, rh - 24, k.acc);
    kitGlyph(ctx, r[0] + 22, r[1] + 16, 60, i, sel ? [1, 1, 1, 1] : k.acc);
    label(ctx, r[0] + 100, r[1] + 12, 330, 34, k.name, 28, true, sel ? C.White : [0.9, 0.92, 0.96, 1], 'ML');
    label(ctx, r[0] + 100, r[1] + 52, 330, 26, k.tag, 15, false, Muted, 'UL', false);
    const stat = (yy, n, v) => { label(ctx, r[0] + 444, yy - 3, 50, 22, n, 15, false, Muted, 'UL', false); for (let j = 0; j < 5; j++) rect(ctx, r[0] + 488 + j * 26, yy + 5, 21, 8, j < v ? k.acc : [1, 1, 1, 0.12]); };
    stat(r[1] + 14, '기동', k.mob); stat(r[1] + 38, '공격', k.pow); stat(r[1] + 62, '맷집', k.tough);
  }
  const cur = KITINFO2[st.kit], cy0 = ry + 3 * (rh + 10) + 6;
  panel(ctx, x, cy0, rw, 226, [0.05, 0.06, 0.1, 0.85]);
  label(ctx, x + 20, cy0 + 12, 400, 28, '조작법', 18, false, cur.acc, 'UL', false);
  label(ctx, x + 120, cy0 + 14, 480, 26, 'WASD 이동 · Space 점프 · 좌클릭 콤보', 15, false, Muted, 'UL', false);
  cur.ctl.forEach((c, i) => label(ctx, x + 20, cy0 + 46 + i * 29, rw - 36, 28, '· ' + c, 18, false, [0.9, 0.92, 0.96, 1], 'UL', false));
  outlined(ctx, W / 2 - 400, H - 150, 800, 56, cur.name, 64, true, C.White, 'MC', 3);
  rect(ctx, W / 2 - 60, H - 90, 120, 5, cur.acc);
  outlined(ctx, W / 2 - 400, H - 80, 800, 30, cur.tag, 24, true, [1, 1, 1, 0.9], 'MC');
  const pw = 560, px = W - pw - 60, py = 70, ph = 780;
  panel(ctx, px, py, pw, ph, [0.05, 0.06, 0.1, 0.9]); rect(ctx, px + 4, py, pw - 8, 5, C.Accent);
  const cx = px + 32, iw = pw - 64; let cy = py + 26;
  label(ctx, cx, cy, iw, 44, '온라인 대전', 40, true, C.White, 'ML'); cy += 62;
  btn(ctx, cx, cy, iw, 70, '방 만들기  ·  참가 코드 발급', C.Accent, 26); cy += 90;
  label(ctx, cx, cy, iw, 24, '친구의 참가 코드로 들어가기', 15, false, Muted, 'UL', false); cy += 26;
  field(ctx, cx, cy, iw - 170, 58, 'K7Q2XM'); btn(ctx, cx + iw - 158, cy, 158, 58, '참가', C.Accent2); cy += 82;
  btn(ctx, cx, cy, iw, 54, '혼자 연습  (봇 3명과 대전)', [0.22, 0.27, 0.38, 1]); cy += 70;
  btn(ctx, cx, cy, iw, 44, '▼  IP로 직접 연결  (같은 와이파이 / VPN)', [0.13, 0.15, 0.21, 1]);
  const sy = py + ph - 132;
  rect(ctx, cx, sy - 12, iw, 1, [1, 1, 1, 0.1]);
  label(ctx, cx, sy, 200, 26, '마우스 감도  1.00', 15, false, Muted, 'UL', false); slider(ctx, cx + 190, sy + 8, iw - 190, 0.3);
  label(ctx, cx, sy + 34, 200, 26, '볼륨  80%', 15, false, Muted, 'UL', false); slider(ctx, cx + 190, sy + 42, iw - 190, 0.8);
  label(ctx, cx, sy + 70, 260, 28, '☐  마우스 상하 반전', 18, false, Muted, 'UL', false);
  label(ctx, x, H - 52, 760, 26, "친구와 하기: 한 명이 '방 만들기' → 참가 코드를 친구에게 → 친구는 코드 입력 후 '참가'", 15, false, Muted, 'UL', false);
  btn(ctx, W - 210, H - 70, 150, 44, '게임 종료', [0.32, 0.12, 0.16, 1]);
}
function slider(ctx, x, y, w, v) { rect(ctx, x, y + 6, w, 4, [0.4, 0.4, 0.45, 1]); panel(ctx, x + w * v - 8, y - 1, 16, 18, [0.85, 0.85, 0.9, 1], 4); }

export function drawHud2(ctx, st) {
  const W = 1920, H = 1080, k = KITINFO2[st.kit];
  for (const t of st.tags || []) {
    outlined(ctx, t.x - 150, t.y - 44, 300, 26, t.name, 24, true, t.color, 'MC', 1.5);
    rect(ctx, t.x - 56, t.y - 15, 112, 8, [0, 0, 0, 0.6]); rect(ctx, t.x - 55, t.y - 14, 110 * t.hp, 6, [1, 0.32, 0.3, 1]);
  }
  for (const n of st.numbers || []) outlined(ctx, n.x - 100, n.y - 30, 200, 60, String(n.v), (n.big ? 46 : 32) * 1.25, true, n.color, 'MC', n.big ? 3 : 2);
  // crosshair
  const cx = W / 2, cy = H / 2, sp = 7 + Math.min(st.speed * 0.2, 10);
  for (let pass = 0; pass < 2; pass++) {
    const kc = pass === 0 ? [0, 0, 0, 0.45] : [1, 1, 1, 0.92], g = pass === 0 ? 1 : 0;
    rect(ctx, cx - 2 - g, cy - 2 - g, 4 + 2 * g, 4 + 2 * g, kc);
    rect(ctx, cx - sp - 11 - g, cy - 1 - g, 11 + 2 * g, 2 + 2 * g, kc); rect(ctx, cx + sp - g, cy - 1 - g, 11 + 2 * g, 2 + 2 * g, kc); rect(ctx, cx - 1 - g, cy + sp - g, 2 + 2 * g, 11 + 2 * g, kc);
  }
  if (st.hitMarker) { const s = st.heavy ? 19 * 1.1 : 14, mc = [1, 1, 1, 1]; for (const [sx, sy] of [[-1, -1], [1, -1], [-1, 1], [1, 1]]) { line(ctx, cx + sx * s, cy + sy * s, cx + sx * s * 0.38, cy + sy * s * 0.38, 5, [0, 0, 0, 0.4]); line(ctx, cx + sx * s, cy + sy * s, cx + sx * s * 0.38, cy + sy * s * 0.38, 3, mc); } }
  if (st.impact) { let seed = 7; const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647; for (let i = 0; i < 26; i++) { const a = rnd() * Math.PI * 2, r0 = 300 + rnd() * 120; line(ctx, cx + Math.cos(a) * r0 * 1.6, cy + Math.sin(a) * r0, cx + Math.cos(a) * 1300, cy + Math.sin(a) * 800, 2 + rnd() * 5, [1, 1, 1, 0.5]); } }
  if (st.combo) { outlined(ctx, cx + 80, cy - 104, 360, 70, st.combo + ' HIT', 60, true, [1, 0.82, 0.28, 1], 'ML', 3); outlined(ctx, cx + 84, cy - 44, 200, 24, 'COMBO', 18, false, [1, 1, 1, 0.85], 'ML'); rect(ctx, cx + 84, cy - 18, 80, 3, [1, 0.82, 0.28, 1]); }
  if (st.speed > 4) { outlined(ctx, cx + 36, cy + 22, 200, 30, Math.round(st.speed) + ' m/s', 18, false, [1, 1, 1, 1], 'ML'); if (st.mult) outlined(ctx, cx + 36, cy + 46, 260, 30, '데미지 x' + st.mult.toFixed(1), 18, false, [1, 0.82, 0.4, 1], 'ML'); }
  // bottom-left
  const x = 40, y = H - 156;
  panel(ctx, x - 12, y - 14, 620, 142, dark(0.62));
  panel(ctx, x, y, 96, 96, [k.acc[0] * 0.32, k.acc[1] * 0.32, k.acc[2] * 0.32, 0.95]); outline(ctx, x, y, 96, 96, k.acc);
  kitGlyph(ctx, x + 14, y + 14, 68, st.kit, k.acc);
  const bx = x + 116, bw = 470;
  label(ctx, bx, y - 4, 320, 34, k.name, 28, true, k.acc, 'ML');
  label(ctx, bx + bw - 170, y - 14, 110, 50, String(st.hp), 40, true, C.White, 'ML');
  label(ctx, bx + bw - 66, y + 2, 80, 30, '/ 100', 18, false, Muted, 'UL');
  const hy = y + 40, segs = 10, gap = 3, sw = (bw - gap * 9) / segs;
  const t = Math.max(0, Math.min(1, (st.hp - 20) / 60));
  const hpc = [C.Danger[0] + (0.357 - C.Danger[0]) * t, C.Danger[1] + (0.89 - C.Danger[1]) * t, C.Danger[2] + (0.49 - C.Danger[2]) * t, 1];
  for (let i = 0; i < segs; i++) { const sx = bx + i * (sw + gap), mn = 10 * i; const f = Math.max(0, Math.min(1, (st.hp - mn) / 10)), gh = Math.max(0, Math.min(1, (st.ghost - mn) / 10));
    rect(ctx, sx, hy, sw, 22, [0, 0, 0, 0.55]); if (gh > 0) rect(ctx, sx, hy, sw * gh, 22, [1, 0.95, 0.85, 0.9]); if (f > 0) { rect(ctx, sx, hy, sw * f, 22, hpc); rect(ctx, sx, hy, sw * f, 5, [1, 1, 1, 0.25]); } }
  label(ctx, bx, hy + 30, 70, 24, st.kit === 0 ? '가스' : st.kit === 2 ? '연료' : '웹 집', 18, false, Muted, 'UL', false);
  rect(ctx, bx + 66, hy + 38, bw - 66, 10, [0, 0, 0, 0.55]); rect(ctx, bx + 66, hy + 38, (bw - 66) * st.res, 10, st.kit === 2 ? C.Accent : C.Accent2);
  // abilities
  const slots = st.kit === 0 ? [['Shift', '가스 대시', 0], ['우클릭', '회전 베기', st.cdSpecial || 0], ['Q / E', '앵커', 0]] : st.kit === 1 ? [['Shift', '웹 집', st.cdDash || 0], ['우클릭', '거미줄 사격', st.cdSpecial || 0], ['Q / E', '스윙', 0]] : [['Shift', '로켓 돌진', st.cdDash || 0], ['우클릭', '내려찍기', st.cdSpecial || 0], ['Q / E', '작살', 0]];
  const size = 92, sg = 14, sx0 = W - 40 - 3 * size - 2 * sg;
  slots.forEach((s, i) => { const rx = sx0 + i * (size + sg), ry = H - 40 - size, ready = s[2] <= 0.01;
    panel(ctx, rx, ry, size, size, dark(0.72));
    if (!ready) { const f = Math.min(1, s[2] / 2); rect(ctx, rx + 3, ry + 3 + (size - 6) * (1 - f), size - 6, (size - 6) * f, [0, 0, 0, 0.55]); outlined(ctx, rx, ry + 18, size, 40, s[2].toFixed(1), 24, true, C.White, 'MC'); }
    else outline(ctx, rx, ry, size, size, [k.acc[0], k.acc[1], k.acc[2], 0.9]);
    label(ctx, rx + 8, ry + 4, size, 20, s[0], 15, false, ready ? k.acc : Muted, 'UL', false);
    label(ctx, rx, ry + size - 32, size, 26, s[1], 20, true, ready ? C.White : Muted, 'MC', true); });
  // top score
  panel(ctx, W / 2 - 170, 16, 340, 84, dark(0.66));
  label(ctx, W / 2 - 170, 18, 340, 50, `${st.kills}<color=#9AA3B5>  /  15 킬</color>`, 42, true, C.White, 'MC');
  rect(ctx, W / 2 - 150, 70, 300, 5, [1, 1, 1, 0.12]); rect(ctx, W / 2 - 150, 70, 300 * st.kills / 15, 5, C.Accent);
  label(ctx, W / 2 - 170, 76, 340, 22, st.lead, 15, false, Muted, 'UC', false);
  panel(ctx, 20, 18, 470, 56, dark(0.62));
  label(ctx, 34, 23, 450, 26, '참가 코드 <b><color=#FFD166>K7Q2XM</color></b>  <color=#9AA3B5>(C 복사)</color>', 18, false, C.White, 'UL', false);
  label(ctx, 34, 48, 450, 22, '플레이어 3명 · 핑 38ms', 15, false, Muted, 'UL', false);
  let fy = 18;
  for (const f of st.feed || []) { panel(ctx, W - 450, fy, 430, 34, dark(0.66)); rect(ctx, W - 450, fy + 6, 4, 22, f.c); label(ctx, W - 436, fy + 6, 420, 26, f.t, 18, false, C.White, 'UL', false); fy += 40; }
}

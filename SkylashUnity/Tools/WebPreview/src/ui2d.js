// IMGUI look-alike drawing on a 1920x1080 canvas (port of UIStyle helpers).
export const FONT = '"NanumGothic", "Malgun Gothic", sans-serif';
export function css(c, a) { const r = Math.round(c[0] * 255), g = Math.round(c[1] * 255), b = Math.round(c[2] * 255); return `rgba(${r},${g},${b},${a === undefined ? (c[3] === undefined ? 1 : c[3]) : a})`; }
export function hexc(h, a = 1) { const n = parseInt(h.slice(1), 16); return [(n >> 16 & 255) / 255, (n >> 8 & 255) / 255, (n & 255) / 255, a]; }
export const C = {
  Accent: hexc('#FF7A2F'), Accent2: hexc('#2EC4B6'), Panel: [0.06, 0.07, 0.1, 0.82], Text: [0.95, 0.96, 0.98, 1],
  Muted: [0.68, 0.72, 0.8, 1], Danger: hexc('#FF4D5E'), White: [1, 1, 1, 1],
};
export function rect(ctx, x, y, w, h, c) { ctx.fillStyle = css(c); ctx.fillRect(x, y, w, h); }
export function panel(ctx, x, y, w, h, c, r = 10) { ctx.fillStyle = css(c); ctx.beginPath(); ctx.roundRect(x, y, w, h, r); ctx.fill(); }
export function outline(ctx, x, y, w, h, c, r = 10) { ctx.strokeStyle = css(c); ctx.lineWidth = 2.5; ctx.beginPath(); ctx.roundRect(x + 1.25, y + 1.25, w - 2.5, h - 2.5, r); ctx.stroke(); }
/** label with Unity TextAnchor-ish alignment: align = 'UL' | 'ML' | 'MC' | 'UC' */
export function label(ctx, x, y, w, h, text, size, bold, c, align = 'UL', shadow = true) {
  ctx.font = `${bold ? 'bold ' : ''}${size}px ${FONT}`;
  ctx.textBaseline = align[0] === 'M' ? 'middle' : 'top';
  const tw = measureRich(ctx, text);
  let tx = x, ty = align[0] === 'M' ? y + h / 2 : y + 2;
  if (align[1] === 'C') tx = x + (w - tw) / 2;
  if (shadow) drawRich(ctx, text, tx + 2, ty + 2, [0, 0, 0, (c[3] === undefined ? 1 : c[3]) * 0.7], size, bold, true);
  drawRich(ctx, text, tx, ty, c, size, bold, false);
}
function segments(text) {
  const out = []; let re = /<color=#([0-9A-Fa-f]{6})>(.*?)<\/color>|<b>(.*?)<\/b>/g, last = 0, m;
  while ((m = re.exec(text))) { if (m.index > last) out.push({ t: text.slice(last, m.index) }); if (m[1]) out.push({ t: m[2].replace(/<\/?b>/g, ''), col: m[1] }); else out.push({ t: m[3].replace(/<color=#[0-9A-Fa-f]{6}>|<\/color>/g, ''), bold: true, col: (m[3].match(/#([0-9A-Fa-f]{6})/) || [])[1] }); last = re.lastIndex; }
  if (last < text.length) out.push({ t: text.slice(last) });
  return out;
}
function measureRich(ctx, text) { return segments(text).reduce((s, g) => s + ctx.measureText(g.t).width, 0); }
function drawRich(ctx, text, x, y, c, size, bold, isShadow) {
  for (const g of segments(text)) {
    ctx.font = `${bold || g.bold ? 'bold ' : ''}${size}px ${FONT}`;
    ctx.fillStyle = isShadow || !g.col ? css(c) : css(hexc('#' + g.col), c[3]);
    ctx.fillText(g.t, x, y); x += ctx.measureText(g.t).width;
  }
}
export function bar(ctx, x, y, w, h, v, fill, back) { rect(ctx, x, y, w, h, back); rect(ctx, x, y, w * Math.max(0, Math.min(1, v)), h, fill); }
export function line(ctx, ax, ay, bx, by, w, c) { ctx.strokeStyle = css(c); ctx.lineWidth = w; ctx.beginPath(); ctx.moveTo(ax, ay); ctx.lineTo(bx, by); ctx.stroke(); }
export function btn(ctx, x, y, w, h, text, tint, size = 22) {
  panel(ctx, x, y, w, h, tint);
  label(ctx, x, y, w, h, text, size, true, C.Text, 'MC', false);
}
export function field(ctx, x, y, w, h, text, size = 24) {
  panel(ctx, x, y, w, h, [0.12, 0.14, 0.2, 1]);
  label(ctx, x + 14, y, w - 28, h, text, size, false, [1, 1, 1, 1], 'ML', false);
}
export function vignette(ctx, W, H, c, a) {
  const g = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.3, W / 2, H / 2, Math.hypot(W, H) / 2);
  g.addColorStop(0, css(c, 0)); g.addColorStop(1, css(c, a));
  ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
}

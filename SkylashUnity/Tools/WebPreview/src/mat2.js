// Port of MaterialLib v2: surface textures + cached tinted world materials.
import { THREE, hex, rgb, pixelTex } from './u.js';
import { DotNetRandom } from './rng.js';

export const SURF = { FacadeA: 0, FacadeB: 1, FacadeC: 2, Concrete: 3, Asphalt: 4, Grass: 5, Rock: 6, Plain: 7 };
export const TILE = [6, 6, 6, 4, 8, 6, 5, 4];
const GLOSS = [0.18, 0.55, 0.18, 0.12, 0.08, 0.02, 0.05, 0.12];
const clamp01 = v => Math.max(0, Math.min(1, v));

function facadePunched() {
  const r = new DotNetRandom(101);
  return pixelTex(128, 128, (x, y) => {
    const lx = x % 64, ly = y % 64;
    let v = 0.9 + r.NextDouble() * 0.05;
    if (ly < 5) v = 0.74;
    const win = lx >= 13 && lx < 51 && ly >= 17 && ly < 53;
    const frame = lx >= 11 && lx < 53 && ly >= 15 && ly < 55;
    if (frame && !win) v = 0.97;
    if (win) { const g = (ly - 17) / 36; v = 0.2 + g * 0.16; if (lx >= 31 && lx < 33) v = 0.78; if (lx - 13 + (52 - ly) < 10) v += 0.12; }
    if (ly >= 12 && ly < 15 && lx >= 9 && lx < 55) v = 1;
    return [v, v, v, 1];
  });
}
function facadeGlass() {
  const r = new DotNetRandom(202);
  return pixelTex(128, 128, (x, y) => {
    const lx = x % 32, ly = y % 64;
    const pane = ((Math.floor(x / 32) * 7 + Math.floor(y / 64) * 3) % 5) * 0.025;
    let v = 0.36 + (ly / 64) * 0.22 + pane + r.NextDouble() * 0.015;
    if (ly < 12) v = 0.24; if (ly === 12 || ly === 11) v = 0.85; if (lx < 2) v = 0.82;
    return [v, v, v, 1];
  });
}
function facadeRibbon() {
  const r = new DotNetRandom(303);
  return pixelTex(128, 128, (x, y) => {
    const ly = y % 64; let v = 0.9 + r.NextDouble() * 0.05;
    if (ly >= 26 && ly < 56) { v = 0.22 + (ly - 26) / 30 * 0.18; if (x % 21 < 2) v = 0.7; }
    if (ly >= 22 && ly < 26) v = 0.98; if (ly < 4) v = 0.78;
    return [v, v, v, 1];
  });
}
function noiseTex(size, seed, baseV, amp, panels) {
  const r = new DotNetRandom(seed); const g = 8; const coarse = [];
  for (let i = 0; i < g * g; i++) coarse.push(r.NextDouble());
  return pixelTex(size, size, (x, y) => {
    const fx = x / size * g, fy = y / size * g, x0 = Math.floor(fx), y0 = Math.floor(fy), tx = fx - x0, ty = fy - y0;
    const a = coarse[(y0 % g) * g + (x0 % g)], b = coarse[(y0 % g) * g + ((x0 + 1) % g)], c = coarse[((y0 + 1) % g) * g + (x0 % g)], d = coarse[((y0 + 1) % g) * g + ((x0 + 1) % g)];
    const n = (a + (b - a) * tx) * (1 - ty) + (c + (d - c) * tx) * ty;
    let v = baseV + (n - 0.5) * amp + (r.NextDouble() - 0.5) * amp * 0.5;
    if (panels && (x % 32 === 0 || y % 32 === 0)) v *= 0.82;
    v = clamp01(v); return [v, v, v, 1];
  });
}
function rockTex() {
  const r = new DotNetRandom(17);
  return pixelTex(64, 64, (x, y) => {
    let v = 0.82 + 0.12 * Math.sin(y * 0.55 + Math.sin(x * 0.2) * 1.5) + (r.NextDouble() - 0.5) * 0.12;
    if ((y + Math.floor(x / 9)) % 13 === 0) v *= 0.7;
    v = clamp01(v); return [v, v, v, 1];
  });
}

let TEX = null;
const cache = new Map();
export function initMats() {
  if (TEX) return;
  TEX = [facadePunched(), facadeGlass(), facadeRibbon(), noiseTex(64, 3, 0.86, 0.1, true), noiseTex(128, 5, 0.8, 0.18, false), noiseTex(64, 13, 0.78, 0.22, false), rockTex(), null];
}
export function world(s, color) {
  initMats();
  const key = s + ':' + color.getHexString();
  if (!cache.has(key)) cache.set(key, new THREE.MeshStandardMaterial({ color, map: TEX[s], roughness: 1 - GLOSS[s], metalness: 0 }));
  return cache.get(key);
}
export function glow(color, intensity = 2.4) {
  const key = 'g:' + color.getHexString() + intensity;
  if (!cache.has(key)) cache.set(key, new THREE.MeshStandardMaterial({ color, roughness: 0.6, emissive: color.clone().multiplyScalar(Math.pow(intensity, 2.2)) }));
  return cache.get(key);
}
/** Unity Color * k on gamma values */
export function shade(c, k) { const s = c.clone().convertLinearToSRGB(); return rgb(s.r * k, s.g * k, s.b * k); }

// Port of ArenaBuilder.cs (version 1, as committed) — same seed, same RNG call order.
import { THREE, hex, part, boxGeo, stdMat, glowMat, pixelTex, uEuler, toV, toQ, V } from './u.js';
import { DotNetRandom } from './rng.js';

export function makeTextures1() {
  const r7 = new DotNetRandom(7);
  const building = pixelTex(128, 128, (x, y) => {
    let v = 0.92 + r7.NextDouble() * 0.05;
    const lx = x % 64, ly = y % 64;
    if (lx < 2 || ly < 2) v *= 0.78;
    if (lx > 14 && lx < 50 && ly > 20 && ly < 52) { v = 0.42; if (lx > 30 && lx < 33) v = 0.6; if (ly > 48) v = 0.75; }
    return [v, v, v, 1];
  });
  const r11 = new DotNetRandom(11);
  const ground = pixelTex(128, 128, (x, y) => {
    let v = 0.86 + r11.NextDouble() * 0.08;
    if (x < 3 || y < 3) v = 0.62; else if (x % 64 < 1 || y % 64 < 1) v *= 0.9;
    return [v, v, v, 1];
  });
  return { building, ground };
}

export function buildArena1(scene) {
  const T = makeTextures1();
  const root = new THREE.Group(); scene.add(root);
  const colliders = [];
  const R = (rng, a, b) => a + rng.NextDouble() * (b - a);
  const Half = 150;
  const matCache = new Map();
  function mat(color, kind) {
    const key = color.getHexString() + kind;
    if (!matCache.has(key)) {
      const map = kind === 'ground' ? T.ground : T.building;
      matCache.set(key, stdMat(color, kind === 'ground' ? 0.05 : 0.15, { map }));
    }
    return matCache.get(key);
  }
  function Block(name, c, s, color, kind = 'b', rotY = 0) {
    const m = new THREE.Mesh(boxGeo(s.x, s.y, s.z), mat(color, kind));
    m.position.copy(toV(c)); m.quaternion.copy(toQ(uEuler(0, rotY, 0)));
    m.castShadow = m.receiveShadow = true; m.name = name;
    root.add(m); colliders.push(m); return m;
  }
  function Glow(c, s, color, rotY = 0) {
    const m = new THREE.Mesh(boxGeo(s.x, s.y, s.z, 1), glowMat(color, 2.2));
    m.position.copy(toV(c)); m.quaternion.copy(toQ(uEuler(0, rotY, 0)));
    root.add(m); return m;
  }
  const stone = ['#CDBB9E', '#8C99A8', '#B8775A', '#E6DCC9', '#6F8F8E', '#A8A0B8', '#D2A679'].map(hex);
  const A1 = hex('#FF8A3D'), A2 = hex('#38D6C4');
  const rng = new DotNetRandom(20261128);

  Block('Ground', V(0, -1, 0), V(Half * 2 + 40, 2, Half * 2 + 40), hex('#7E9483'), 'ground');
  const wall = hex('#9AA3AE');
  Block('WallN', V(0, 45, Half), V(Half * 2 + 4, 90, 4), wall);
  Block('WallS', V(0, 45, -Half), V(Half * 2 + 4, 90, 4), wall);
  Block('WallE', V(Half, 45, 0), V(4, 90, Half * 2), wall);
  Block('WallW', V(-Half, 45, 0), V(4, 90, Half * 2), wall);
  for (let i = -6; i <= 6; i++) {
    const e = i % 2 === 0;
    Glow(V(i * 22, 30, Half - 2.2), V(1.2, 50, 0.3), e ? A1 : A2);
    Glow(V(i * 22, 30, -Half + 2.2), V(1.2, 50, 0.3), e ? A2 : A1);
    Glow(V(Half - 2.2, 30, i * 22), V(0.3, 50, 1.2), e ? A1 : A2);
    Glow(V(-Half + 2.2, 30, i * 22), V(0.3, 50, 1.2), e ? A2 : A1);
  }
  Block('Spire', V(0, 65, 0), V(10, 130, 10), hex('#E9E1D2'));
  for (let i = 0; i < 4; i++) {
    const a = i * 90; const d = new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, a, 0));
    const sw = (i % 2 === 1);
    Block('Buttress', V(d.x * 9, 18, d.z * 9), sw ? V(8, 36, 3) : V(3, 36, 8), hex('#CFC6B4'));
  }
  for (let i = 0; i < 8; i++) {
    const a = i * 45; const d = new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, a, 0));
    Block('Ring', V(d.x * 17, 48, d.z * 17), V(14, 1.4, 6), hex('#4C5B6B'), 'b', a);
    Glow(V(d.x * 20.2, 47.2, d.z * 20.2), V(10, 0.3, 0.3), A2, a);
  }
  Glow(V(0, 131, 0), V(3, 3, 3), A1);

  const cell = 28; const heights = new Map(); const foot = new Map(); const order = [];
  for (let ix = 0; ix < 10; ix++) for (let iz = 0; iz < 10; iz++) {
    const c = V((ix - 4.5) * cell, 0, (iz - 4.5) * cell);
    const d = Math.hypot(c.x, c.z);
    if (d < 30) continue;
    if (rng.NextDouble() < 0.12) continue;
    const fx = R(rng, 9, 16), fz = R(rng, 9, 16);
    let h = R(rng, 16, 52) + Math.min(1, Math.max(0, 1 - d / 190)) * 28;
    const col = stone[rng.Next(stone.length)];
    Block('Tower', V(c.x, h / 2, c.z), V(fx, h, fz), col);
    Block('Roof', V(c.x, h + 0.4, c.z), V(fx + 1.2, 0.8, fz + 1.2), col.clone().lerp(new THREE.Color(0, 0, 0), 0.35));
    if (rng.NextDouble() < 0.5) Glow(V(c.x, h + 0.95, c.z), V(fx + 1.25, 0.18, 0.18), rng.NextDouble() < 0.5 ? A1 : A2);
    if (rng.NextDouble() < 0.45) {
      const ah = R(rng, 4, 10);
      const ax = R(rng, -fx * 0.3, fx * 0.3), az = R(rng, -fz * 0.3, fz * 0.3);
      Block('Antenna', V(c.x + ax, h + ah / 2, c.z + az), V(0.6, ah, 0.6), hex('#555B66'));
    }
    if (h > 45 && rng.NextDouble() < 0.6) {
      const h2 = R(rng, 8, 18);
      Block('Setback', V(c.x, h + 0.8 + h2 / 2, c.z), V(fx * 0.6, h2, fz * 0.6), col.clone().lerp(new THREE.Color(1, 1, 1), 0.15));
      h += h2;
    }
    const key = ix + ',' + iz; heights.set(key, h); foot.set(key, [fx, fz]); order.push([ix, iz]);
  }
  for (const [ix, iz] of order) {
    tryBridge(ix, iz, ix + 1, iz); tryBridge(ix, iz, ix, iz + 1);
  }
  function tryBridge(ax, az, bx, bz) {
    const hb = heights.get(bx + ',' + bz); if (hb === undefined) return;
    if (rng.NextDouble() > 0.28) return;
    const ha = heights.get(ax + ',' + az);
    const y = Math.min(ha, hb) * R(rng, 0.45, 0.8);
    const mid = V(((ax + bx) / 2 - 4.5) * cell, y, ((az + bz) / 2 - 4.5) * cell);
    const alongX = az === bz;
    Block('Bridge', mid, alongX ? V(cell, 0.8, 3.2) : V(3.2, 0.8, cell), hex('#5B6670'));
    const ro = alongX ? V(0, 0.7, 1.5) : V(1.5, 0.7, 0);
    const rs = alongX ? V(cell * 0.8, 0.12, 0.12) : V(0.12, 0.12, cell * 0.8);
    Glow(V(mid.x + ro.x, mid.y + ro.y, mid.z + ro.z), rs, A1);
    Glow(V(mid.x - ro.x, mid.y + ro.y, mid.z - ro.z), rs, A1);
  }
  for (let i = 0; i < 16; i++) {
    const a = i / 16 * 360 + R(rng, -8, 8);
    const r = R(rng, 38, 120);
    const d = new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, a, 0)).multiplyScalar(r);
    d.y = R(rng, 34, 72);
    const sx = R(rng, 8, 13), sz = R(rng, 8, 13);
    Block('Float', d, V(sx, 1.6, sz), hex('#5A6E86'));
    Glow(V(d.x, d.y - 1, d.z), V(3, 0.4, 3), A2);
  }
  for (let i = 0; i < 60; i++) {
    const gx = rng.Next(-5, 6), gz = rng.Next(-5, 6);
    const ox = (rng.NextDouble() < 0.5 ? -1 : 1) * R(rng, 3.5, 7);
    const oz = (rng.NextDouble() < 0.5 ? -1 : 1) * R(rng, 3.5, 7);
    const p = V(gx * cell + ox, 0, gz * cell + oz);
    if (p.length() < 14) continue;
    if (rng.NextDouble() < 0.6) {
      const s = R(rng, 1.6, 3.2);
      const rot = (() => { return 0; })();
      const m = Block('Crate', V(p.x, s / 2, p.z), V(s, s, s), hex('#B08455'));
      m.quaternion.copy(toQ(uEuler(0, R(rng, 0, 90), 0)));
    } else {
      const alongX = rng.NextDouble() < 0.5;
      Block('LowWall', V(p.x, 0.9, p.z), alongX ? V(7, 1.8, 1) : V(1, 1.8, 7), hex('#A9A9A2'));
    }
  }
  for (let gx = -5; gx <= 5; gx++) for (let gz = -5; gz <= 5; gz++) {
    if ((gx + gz) % 2 !== 0) continue;
    const p = V(gx * cell + 5, 0, gz * cell + 5);
    if (Math.abs(p.x) > Half - 6 || Math.abs(p.z) > Half - 6 || p.length() < 12) continue;
    Block('Lamp', V(p.x, 3, p.z), V(0.3, 6, 0.3), hex('#3E444D'));
    Glow(V(p.x, 6.2, p.z), V(0.7, 0.5, 0.7), hex('#FFE2A8'));
  }
  return { root, colliders };
}

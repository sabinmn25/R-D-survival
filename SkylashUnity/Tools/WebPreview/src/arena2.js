// Port of ArenaBuilder.cs v2 — same seed and RNG call order as the C#.
import { THREE, hex, rgb, boxGeo, toV, toQ, uEuler, V, GEO } from './u.js';
import { DotNetRandom } from './rng.js';
import { SURF, TILE, world, glow, shade } from './mat2.js';

export const AccentCyan = hex('#3DF2E0'), AccentAmber = hex('#FFB547');
const Cell = 28, Half = 150;
const PAL = [['#E3C9A3', '#D69C76', '#EADFCB', '#C9A27E', '#B8775A'], ['#9CB8D6', '#A9C7C9', '#B4B9D8', '#8FA9C4'], ['#F0E6D6', '#D9D2C5', '#E8C9B0', '#CFD8D6']].map(p => p.map(hex));
const C = { Sidewalk: hex('#D6CEC1'), Asphalt: hex('#6A6462'), Plaza: hex('#E2D8C6'), Trim: hex('#5E5A5C'), Grass: hex('#7FAE5C'), Leaf: hex('#6E9F4E'), Leaf2: hex('#93B85A'), Bark: hex('#7A5A43'), Rock: hex('#9E8E80'), Soil: hex('#8A6A50'), Wall: hex('#7D8697'), Far: hex('#9EA3B5') };

export function buildArena2(scene) {
  const root = new THREE.Group(); scene.add(root);
  const colliders = [];
  const rng = new DotNetRandom(20261128);
  const R = (a, b) => a + rng.NextDouble() * (b - a);
  const Chance = p => rng.NextDouble() < p;
  const geoCache = new Map();
  function bg(s, tile) { const k = s.x.toFixed(2) + ',' + s.y.toFixed(2) + ',' + s.z.toFixed(2) + ',' + tile; if (!geoCache.has(k)) geoCache.set(k, boxGeo(s.x, s.y, s.z, tile)); return geoCache.get(k); }
  function Box(name, c, s, surf, color, yaw = 0, collider = true) {
    const m = new THREE.Mesh(bg(s, TILE[surf]), world(surf, color));
    m.position.copy(toV(c)); m.quaternion.copy(toQ(uEuler(0, yaw, 0)));
    m.castShadow = name !== 'Far'; m.receiveShadow = true; m.name = name;
    root.add(m); if (collider) colliders.push(m); return m;
  }
  function Cyl(name, c, sc, surf, color) {
    const m = new THREE.Mesh(GEO.cylinder, world(surf, color)); m.position.copy(toV(c)); m.scale.copy(sc); m.castShadow = m.receiveShadow = true; root.add(m); colliders.push(m); return m;
  }
  function Blob(c, sc, color) { const m = new THREE.Mesh(GEO.sphere, world(SURF.Grass, color)); m.position.copy(toV(c)); m.scale.copy(sc); m.castShadow = m.receiveShadow = true; root.add(m); return m; }
  function Glow(c, s, color, yaw = 0) {
    const m = new THREE.Mesh(bg(s, 1), glow(color, 2.4)); m.position.copy(toV(c)); m.quaternion.copy(toQ(uEuler(0, yaw, 0))); root.add(m); return m;
  }
  const fwd = a => new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, a, 0));
  const add = (...vs) => vs.reduce((a, b) => a.clone().add(b));
  const up = y => V(0, y, 0);
  const Rot = (s, q) => (q & 1) ? V(s.z, s.y, s.x) : s;

  // ground
  Box('Ground', V(0, -1, 0), V(1400, 2, 1400), SURF.Asphalt, C.Asphalt);
  Box('Plaza', V(0, 0.09, 0), V(62, 0.18, 62), SURF.Concrete, C.Plaza);
  Box('Plaza45', V(0, 0.09, 0), V(62, 0.18, 62), SURF.Concrete, C.Plaza, 45);
  for (let i = 0; i < 16; i++) {
    const a = i * 22.5, d = fwd(a);
    Glow(add(d.clone().multiplyScalar(25), up(0.2)), V(9.4, 0.06, 0.35), i % 2 === 0 ? AccentCyan : AccentAmber, a);
    Box('Bench', add(d.clone().multiplyScalar(29), up(0.45)), V(4, 0.5, 1), SURF.Concrete, shade(C.Plaza, 0.8), a);
  }
  // walls
  const h = 90;
  Box('WallN', V(0, h / 2, Half), V(Half * 2 + 4, h, 4), SURF.Concrete, C.Wall);
  Box('WallS', V(0, h / 2, -Half), V(Half * 2 + 4, h, 4), SURF.Concrete, C.Wall);
  Box('WallE', V(Half, h / 2, 0), V(4, h, Half * 2), SURF.Concrete, C.Wall);
  Box('WallW', V(-Half, h / 2, 0), V(4, h, Half * 2), SURF.Concrete, C.Wall);
  for (let side = 0; side < 4; side++) {
    const q = uEuler(0, side * 90, 0);
    const inward = V(0, 0, -1).applyQuaternion(q), along = V(1, 0, 0).applyQuaternion(q), wc = V(0, 0, 1).applyQuaternion(q).multiplyScalar(Half);
    Box('WallCap', add(wc, up(h + 1), inward.clone().multiplyScalar(1)), Rot(V(Half * 2 + 6, 2, 6), side), SURF.Concrete, shade(C.Wall, 0.8));
    for (let i = -6; i <= 6; i++) {
      const p = add(wc, along.clone().multiplyScalar(i * 22), inward.clone().multiplyScalar(3.2));
      Box('Rib', add(p, up(h / 2)), Rot(V(3, h, 2.4), side), SURF.Concrete, shade(C.Wall, 0.9));
      Glow(add(p, inward.clone().multiplyScalar(1.25), up(40)), Rot(V(0.5, 62, 0.12), side), i % 2 === 0 ? AccentCyan : AccentAmber);
    }
  }
  // spire
  const stone = hex('#EFE6D6');
  Box('SpireBase', V(0, 3, 0), V(18, 6, 18), SURF.Concrete, shade(stone, 0.85));
  Box('Spire1', V(0, 26, 0), V(12, 40, 12), SURF.FacadeC, stone);
  Box('Spire2', V(0, 66, 0), V(9, 40, 9), SURF.FacadeB, hex('#B7CCE0'));
  Box('Spire3', V(0, 101, 0), V(6.5, 30, 6.5), SURF.FacadeC, stone);
  Box('Crown', V(0, 122, 0), V(4, 12, 4), SURF.Concrete, shade(stone, 0.9));
  const Frame = (c, size, col) => { const hh = size / 2; Glow(add(c, V(0, 0, hh)), V(size + 0.3, 0.35, 0.3), col); Glow(add(c, V(0, 0, -hh)), V(size + 0.3, 0.35, 0.3), col); Glow(add(c, V(hh, 0, 0)), V(0.3, 0.35, size + 0.3), col); Glow(add(c, V(-hh, 0, 0)), V(0.3, 0.35, size + 0.3), col); };
  Frame(V(0, 46.2, 0), 12.6, AccentCyan); Frame(V(0, 86.2, 0), 9.6, AccentAmber); Frame(V(0, 116.2, 0), 7.1, AccentCyan);
  Glow(V(0, 129, 0), V(2.2, 2.2, 2.2), AccentAmber, 45);
  for (let i = 0; i < 8; i++) {
    const a = i * 45, d = fwd(a);
    Box('Ring', add(d.clone().multiplyScalar(17), up(48)), V(14, 1.4, 6), SURF.Concrete, hex('#6B7585'), a);
    Glow(add(d.clone().multiplyScalar(20.1), up(47.25)), V(11, 0.3, 0.25), AccentCyan, a);
    Box('RingRail', add(d.clone().multiplyScalar(19.9), up(49.1)), V(11.5, 0.12, 0.12), SURF.Plain, C.Trim, a);
  }
  for (let i = 0; i < 4; i++) { const a = i * 90 + 45, d = fwd(a); Box('RingStrut', add(d.clone().multiplyScalar(9), up(47.6)), V(1, 0.8, 7), SURF.Concrete, hex('#6B7585'), a); }
  { const beam = new THREE.Mesh(GEO.cube, new THREE.MeshBasicMaterial({ color: AccentCyan, transparent: true, opacity: 0.22, depthWrite: false, fog: true })); beam.position.copy(toV(V(0, 280, 0))); beam.scale.set(1.2, 300, 1.2); root.add(beam); }

  // city
  const heights = new Map(); const order = [];
  function Roof(at, fx, fz, roof, trim) {
    Box('Roof', add(at, up(0.2)), V(fx + 0.3, 0.4, fz + 0.3), SURF.Concrete, roof);
    const t = 0.4, ph = 1.1;
    Box('Parapet', add(at, V(0, 0.4 + ph / 2, fz / 2)), V(fx + 0.3, ph, t), SURF.Concrete, trim);
    Box('Parapet', add(at, V(0, 0.4 + ph / 2, -fz / 2)), V(fx + 0.3, ph, t), SURF.Concrete, trim);
    Box('Parapet', add(at, V(fx / 2, 0.4 + ph / 2, 0)), V(t, ph, fz - 0.5), SURF.Concrete, trim);
    Box('Parapet', add(at, V(-fx / 2, 0.4 + ph / 2, 0)), V(t, ph, fz - 0.5), SURF.Concrete, trim);
    const n = rng.Next(1, 4);
    for (let i = 0; i < n; i++) {
      const type = rng.Next(3);
      const px = R(-fx * 0.28, fx * 0.28), pz = R(-fz * 0.28, fz * 0.28);
      const p = add(at, V(px, 0.4, pz));
      if (type === 0) { const w = R(1.6, 3), dd = R(1.6, 3); Box('AC', add(p, up(0.6)), V(w, 1.2, dd), SURF.Plain, hex('#B9BEC4')); Box('ACFan', add(p, up(1.25)), V(w * 0.6, 0.1, dd * 0.6), SURF.Plain, hex('#4A4F57')); }
      else if (type === 1) { Box('TankLegs', add(p, up(0.9)), V(2.2, 1.8, 2.2), SURF.Plain, hex('#4A3B33')); Cyl('Tank', add(p, up(3.1)), V(2.8, 1.3, 2.8), SURF.Plain, hex('#9C6B4E')); Cyl('TankCap', add(p, up(4.5)), V(2.9, 0.12, 2.9), SURF.Plain, hex('#5E4436')); }
      else { Box('Housing', add(p, up(1.3)), V(3, 2.6, 3), SURF.Concrete, shade(roof, 1.25)); Box('HousingDoor', add(p, V(0, 1.0, 1.51)), V(1, 2, 0.05), SURF.Plain, hex('#3C3F46')); }
    }
  }
  function Tree(at, sc) {
    Box('Trunk', add(at, up(1.3 * sc)), V(0.45 * sc, 2.6 * sc, 0.45 * sc), SURF.Plain, C.Bark);
    Blob(add(at, up(3.4 * sc)), V(3.2 * sc, 3.2 * sc, 3.2 * sc), C.Leaf);
    Blob(add(at, V(0.6 * sc, 4.3 * sc, -0.4 * sc)), V(2.2 * sc, 2.2 * sc, 2.2 * sc), C.Leaf2);
  }
  for (let ix = 0; ix < 10; ix++) for (let iz = 0; iz < 10; iz++) {
    const c = V((ix - 4.5) * Cell, 0, (iz - 4.5) * Cell);
    const d = Math.hypot(c.x, c.z);
    if (d < 30) continue;
    Box('Sidewalk', add(c, up(0.11)), V(19, 0.22, 19), SURF.Concrete, C.Sidewalk);
    if (Chance(0.12)) {
      Box('Park', add(c, up(0.3)), V(16, 0.2, 16), SURF.Grass, C.Grass);
      for (let k = 0; k < 4; k++) { const tx = R(-5.5, 5.5), tz = R(-5.5, 5.5); Tree(add(c, V(tx, 0.4, tz)), R(0.85, 1.25)); }
      continue;
    }
    const fx = R(10, 15), fz = R(10, 15);
    let hh = R(18, 48) + Math.max(0, Math.min(1, 1 - d / 190)) * 30;
    const style = rng.Next(3);
    const pal = PAL[style]; const col = pal[rng.Next(pal.length)];
    const dark = shade(col, 0.62), roof = shade(col, 0.72), ledge = shade(col, 0.82);
    const b = add(c, up(0.22));
    Box('Plinth', add(b, up(2)), V(fx + 1, 4, fz + 1), SURF.Concrete, dark);
    Box('Tower', add(b, up(4 + (hh - 4) / 2)), V(fx, hh - 4, fz), style, col);
    for (let y = 12; y < hh - 3; y += 12) Box('Cornice', add(b, up(y)), V(fx + 0.5, 0.4, fz + 0.5), SURF.Concrete, ledge);
    Roof(add(b, up(hh)), fx, fz, roof, dark);
    if (Chance(0.28)) {
      const g = Chance(0.5) ? AccentCyan : AccentAmber;
      for (let k = 0; k < 4; k++) { const sx = (k & 1) === 0 ? -1 : 1, sz = (k & 2) === 0 ? -1 : 1; Glow(add(b, V(sx * (fx / 2 + 0.06), 4 + (hh - 6) / 2, sz * (fz / 2 + 0.06))), V(0.22, hh - 6, 0.22), g); }
    }
    let top = hh;
    if (hh > 44 && Chance(0.6)) {
      const h2 = R(10, 22), sx2 = fx * 0.62, sz2 = fz * 0.62;
      Box('Setback', add(b, up(hh + 0.4 + h2 / 2)), V(sx2, h2, sz2), style, shade(col, 1.05));
      Roof(add(b, up(hh + 0.4 + h2)), sx2, sz2, roof, dark);
      top = hh + 0.4 + h2;
    }
    if (Chance(0.35)) {
      const mh = R(6, 14); const mx = R(-fx * 0.25, fx * 0.25); const my = top + 1 + mh / 2; const mz = R(-fz * 0.25, fz * 0.25);
      const m = add(b, V(mx, my, mz));
      Box('Mast', m, V(0.3, mh, 0.3), SURF.Plain, C.Trim);
      Glow(add(m, up(mh / 2 + 0.25)), V(0.5, 0.5, 0.5), hex('#FF5A4A'));
    }
    if (Chance(0.5)) { const k = rng.Next(4); const sx = (k & 1) === 0 ? -1 : 1, sz = (k & 2) === 0 ? -1 : 1; Tree(add(c, V(sx * 8.4, 0.22, sz * 8.4)), R(0.8, 1.1)); }
    heights.set(ix + ',' + iz, hh); order.push([ix, iz]);
  }
  // bridges
  for (const [ix, iz] of order) { tryBridge(ix, iz, ix + 1, iz); tryBridge(ix, iz, ix, iz + 1); }
  function tryBridge(ax, az, bx, bz) {
    const hb = heights.get(bx + ',' + bz); if (hb === undefined) return;
    if (!Chance(0.28)) return;
    const ha = heights.get(ax + ',' + az);
    const y = Math.min(ha, hb) * R(0.45, 0.8);
    const mid = V(((ax + bx) / 2 - 4.5) * Cell, y, ((az + bz) / 2 - 4.5) * Cell);
    const alongX = az === bz, len = Cell - 8;
    Box('Bridge', mid, alongX ? V(len, 0.7, 3.4) : V(3.4, 0.7, len), SURF.Concrete, hex('#8C8F96'));
    Box('BridgeBeam', add(mid, up(-0.6)), alongX ? V(len, 0.5, 1.2) : V(1.2, 0.5, len), SURF.Plain, C.Trim);
    const side = alongX ? V(0, 0, 1.6) : V(1.6, 0, 0), rail = alongX ? V(len, 0.1, 0.1) : V(0.1, 0.1, len);
    Box('Rail', add(mid, side, up(1.05)), rail, SURF.Plain, C.Trim);
    Box('Rail', add(mid, side.clone().negate(), up(1.05)), rail, SURF.Plain, C.Trim);
    Glow(add(mid, side, up(0.4)), rail, AccentAmber);
    Glow(add(mid, side.clone().negate(), up(0.4)), rail, AccentAmber);
  }
  // islands
  for (let i = 0; i < 16; i++) {
    const a = i / 16 * 360 + R(-8, 8), r = R(40, 122);
    const p = fwd(a).multiplyScalar(r); p.y = R(36, 74);
    const sx = R(9, 14), sz = R(9, 14);
    Box('IslandTop', p, V(sx, 0.8, sz), SURF.Grass, C.Grass);
    Box('IslandSoil', add(p, up(-1.0)), V(sx * 0.94, 1.2, sz * 0.94), SURF.Rock, C.Soil);
    Box('IslandRock', add(p, up(-2.9)), V(sx * 0.7, 2.6, sz * 0.7), SURF.Rock, C.Rock, R(0, 40));
    Box('IslandRock', add(p, up(-5.2)), V(sx * 0.42, 2.4, sz * 0.42), SURF.Rock, shade(C.Rock, 0.85), R(0, 90));
    Glow(add(p, up(-7.2)), V(1.4, 1.4, 1.4), AccentCyan, 45);
    if (Chance(0.6)) { const tx = R(-sx * 0.25, sx * 0.25), tz = R(-sz * 0.25, sz * 0.25); Tree(add(p, V(tx, 0.4, tz)), R(0.9, 1.3)); }
  }
  // street props
  for (let i = 0; i < 60; i++) {
    const gx = rng.Next(-5, 6), gz = rng.Next(-5, 6);
    const ox = (Chance(0.5) ? -1 : 1) * R(3.5, 7);
    const oz = (Chance(0.5) ? -1 : 1) * R(3.5, 7);
    const p = V(gx * Cell + ox, 0, gz * Cell + oz);
    if (p.length() < 34) continue;
    if (Chance(0.6)) { const s = R(1.4, 2.6); Box('Crate', add(p, up(s / 2)), V(s, s, s), SURF.Plain, hex('#B98A5A'), R(0, 90)); }
    else { const ax = Chance(0.5); Box('Barrier', add(p, up(0.55)), ax ? V(5, 1.1, 0.8) : V(0.8, 1.1, 5), SURF.Concrete, hex('#D7D1C6')); Box('BarrierStripe', add(p, up(0.85)), ax ? V(5.02, 0.18, 0.82) : V(0.82, 0.18, 5.02), SURF.Plain, hex('#E86A3A')); }
  }
  for (let gx = -5; gx <= 4; gx++) for (let gz = -5; gz <= 4; gz++) {
    if (((gx + gz) & 1) !== 0) continue;
    const c = V((gx + 0.5) * Cell, 0.22, (gz + 0.5) * Cell);
    if (c.length() < 34) continue;
    const p = add(c, V(-8.9, 0, 8.9));
    Box('LampPost', add(p, up(3.2)), V(0.22, 6.4, 0.22), SURF.Plain, hex('#3B3F47'));
    Box('LampArm', add(p, V(0.8, 6.3, 0)), V(1.8, 0.16, 0.16), SURF.Plain, hex('#3B3F47'));
    Glow(add(p, V(1.5, 6.15, 0)), V(0.7, 0.18, 0.4), hex('#FFE3A6'));
  }
  // paint
  { const pos = [], idx = [];
    const quad = (cx, cz, sx, sz) => { const s = pos.length / 3; for (const [a, b] of [[-sx, -sz], [-sx, sz], [sx, sz], [sx, -sz]]) pos.push(cx + a, 0.02, -(cz + b)); idx.push(s, s + 1, s + 2, s, s + 2, s + 3); };
    for (let k = -4; k <= 4; k++) { const line = k * Cell; for (let t = -140; t <= 140; t += 7) { const near = Math.abs(t - Math.round(t / Cell) * Cell); if (near < 6) continue; if (Math.abs(line) < 34 && Math.abs(t) < 34) continue; quad(line, t, 0.12, 1.5); quad(t, line, 1.5, 0.12); } }
    const g = new THREE.BufferGeometry(); g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); g.setIndex(idx); g.computeVertexNormals();
    const m = new THREE.Mesh(g, world(SURF.Plain, hex('#E9E2D2'))); m.material = m.material.clone(); m.material.side = THREE.DoubleSide; m.receiveShadow = true; root.add(m); }
  // skyline
  { const r2 = new DotNetRandom(99);
    for (let i = 0; i < 90; i++) {
      const a = r2.NextDouble() * 360, r = 300 + r2.NextDouble() * 400, w = 14 + r2.NextDouble() * 30, d = 14 + r2.NextDouble() * 30;
      const hh = 40 + r2.NextDouble() * (r > 480 ? 220 : 140);
      const p = fwd(a).multiplyScalar(r);
      Box('Far', add(p, up(hh / 2 - 2)), V(w, hh, d), i % 3, C.Far, a, false);
    } }
  return { root, colliders };
}

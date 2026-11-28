import { THREE } from './u.js';

function radial(size, fn) {
  const cv = document.createElement('canvas'); cv.width = cv.height = size;
  const ctx = cv.getContext('2d'); const img = ctx.createImageData(size, size);
  for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
    const dx = (x + 0.5) / size * 2 - 1, dy = (y + 0.5) / size * 2 - 1, r = Math.hypot(dx, dy);
    const a = fn(r, dx, dy); const i = (y * size + x) * 4;
    img.data[i] = img.data[i + 1] = img.data[i + 2] = 255; img.data[i + 3] = Math.max(0, Math.min(1, a)) * 255;
  }
  ctx.putImageData(img, 0, 0);
  const t = new THREE.CanvasTexture(cv); t.colorSpace = THREE.SRGBColorSpace; return t;
}
export const TEX = {
  soft: radial(64, r => Math.pow(Math.max(0, 1 - r), 1.6)),
  ring: radial(128, r => Math.max(0, 1 - Math.abs(r - 0.82) / 0.12) * (r < 1 ? 1 : 0)),
  streak: radial(64, (r, dx, dy) => { const fx = 1 - Math.abs(dx); const fy = Math.cos(dy * Math.PI / 2); return fx * fx * fy * (Math.abs(dx) < 0.3 ? 1 : 0.4); }),
};

export function sprite(scene, tex, posThree, size, color, alpha, opts = {}) {
  const m = new THREE.SpriteMaterial({ map: tex, color, transparent: true, opacity: alpha, depthWrite: false, blending: opts.additive ? THREE.AdditiveBlending : THREE.NormalBlending, fog: opts.fog !== false });
  const s = new THREE.Sprite(m); s.position.copy(posThree);
  s.scale.set(size * (opts.stretch || 1), size, 1);
  if (opts.rotation) m.rotation = opts.rotation;
  s.renderOrder = opts.order || 5;
  scene.add(s); return s;
}

/** stretched spark oriented along its screen-space velocity */
export function spark(scene, cam, pos, vel, color, size, len) {
  const a = pos.clone().project(cam), b = pos.clone().add(vel.clone().multiplyScalar(0.05)).project(cam);
  const ang = Math.atan2((b.y - a.y) * 1080, (b.x - a.x) * 1920);
  const s = sprite(scene, TEX.streak, pos.clone().add(vel.clone().multiplyScalar(0.02)), size, color, 1, { stretch: len, rotation: ang, additive: false });
  return s;
}

export function rope(scene, a, b, color, width, emissive = 0) {
  const d = b.clone().sub(a), len = d.length();
  const g = new THREE.CylinderGeometry(width / 2, width / 2, len, 6, 1, true);
  const m = new THREE.Mesh(g, new THREE.MeshStandardMaterial({ color, roughness: 0.5, emissive: color.clone().multiplyScalar(emissive) }));
  m.position.copy(a).addScaledVector(d, 0.5);
  m.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), d.clone().normalize());
  m.castShadow = true; scene.add(m); return m;
}

/** fading ribbon through points (newest first) */
export function ribbon(scene, cam, pts, color, width, alpha) {
  const pos = [], col = [], idx = [];
  const camPos = cam.position;
  for (let i = 0; i < pts.length; i++) {
    const p = pts[i], next = pts[Math.min(i + 1, pts.length - 1)], prev = pts[Math.max(i - 1, 0)];
    const t = prev.clone().sub(next).normalize();
    const side = t.clone().cross(camPos.clone().sub(p).normalize()).normalize();
    const w = width * (1 - i / (pts.length - 1));
    pos.push(...p.clone().addScaledVector(side, w / 2).toArray(), ...p.clone().addScaledVector(side, -w / 2).toArray());
    const a = alpha * (1 - i / (pts.length - 1));
    col.push(color.r, color.g, color.b, a, color.r, color.g, color.b, a);
    if (i < pts.length - 1) { const s = i * 2; idx.push(s, s + 1, s + 2, s + 1, s + 3, s + 2); }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
  g.setAttribute('color', new THREE.Float32BufferAttribute(col, 4));
  g.setIndex(idx);
  const m = new THREE.Mesh(g, new THREE.MeshBasicMaterial({ vertexColors: true, transparent: true, depthWrite: false, side: THREE.DoubleSide }));
  m.renderOrder = 4; scene.add(m); return m;
}

/** emit a hit like FX.Hit: sparks + shards + flash + ring */
export function hitBurst(scene, cam, p, dir, victimColor, power, rnd) {
  dir = dir.clone().normalize();
  const n = Math.round(14 * power);
  for (let i = 0; i < n; i++) {
    const v = dir.clone().add(randUnit(rnd).multiplyScalar(0.9)).normalize().multiplyScalar((9 + rnd() * 17) * Math.sqrt(power));
    const t = v.clone().multiplyScalar(0.015 + rnd() * 0.05);
    const c = new THREE.Color(1, 0.95, 0.7).lerp(new THREE.Color(1, 0.6, 0.15), rnd());
    spark(scene, cam, p.clone().add(t), v, c, (0.07 + rnd() * 0.09) * Math.sqrt(power), 4 + rnd() * 3);
  }
  for (let i = 0; i < Math.round(7 * power); i++) {
    const v = dir.clone().multiplyScalar(0.7).add(randUnit(rnd)).normalize().multiplyScalar(0.2 + rnd() * 0.5);
    sprite(scene, TEX.soft, p.clone().add(v), 0.12 + rnd() * 0.13, victimColor.clone().lerp(new THREE.Color(1, 1, 1), 0.25), 1);
  }
  sprite(scene, TEX.soft, p, 1.4 + power * 0.9, new THREE.Color(1, 1, 1), 0.95, { order: 6 });
  sprite(scene, TEX.ring, p, (2.2 + power * 1.6) * 0.6, new THREE.Color(1, 0.92, 0.75), 0.9, { order: 6 });
}
export function randUnit(rnd) { const t = rnd() * Math.PI * 2, z = rnd() * 2 - 1, r = Math.sqrt(1 - z * z); return new THREE.Vector3(r * Math.cos(t), r * Math.sin(t), z).multiplyScalar(Math.cbrt(rnd())); }
export function mulberry(seed) { return () => { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }

export const TEX2 = {
  star: radial(128, (r, dx, dy) => { const ax = Math.abs(dx), ay = Math.abs(dy); let a = Math.max(Math.max(0, 1 - ay * 14) * (1 - ax), Math.max(0, 1 - ax * 14) * (1 - ay)); return Math.max(a, Math.pow(Math.max(0, 1 - Math.hypot(ax, ay) * 2.2), 2)); }),
};
/** v2 hit: additive sparks/flash, smaller ring, impact star on heavy hits */
export function hitBurst2(scene, cam, p, dir, victimColor, power, rnd) {
  dir = dir.clone().normalize();
  const n = Math.round(14 * power);
  for (let i = 0; i < n; i++) {
    const v = dir.clone().add(randUnit(rnd).multiplyScalar(0.9)).normalize().multiplyScalar((9 + rnd() * 17) * Math.sqrt(power));
    const t = v.clone().multiplyScalar(0.015 + rnd() * 0.05);
    const c = new THREE.Color(1, 0.95, 0.7).lerp(new THREE.Color(1, 0.6, 0.15), rnd());
    const a = p.clone().add(t).project(cam), b = p.clone().add(t).add(v.clone().multiplyScalar(0.05)).project(cam);
    const ang = Math.atan2((b.y - a.y) * 1080, (b.x - a.x) * 1920);
    sprite(scene, TEX.streak, p.clone().add(t), (0.07 + rnd() * 0.09) * Math.sqrt(power), c, 1, { stretch: 4 + rnd() * 3, rotation: ang, additive: true });
  }
  for (let i = 0; i < Math.round(7 * power); i++) {
    const v = dir.clone().multiplyScalar(0.7).add(randUnit(rnd)).normalize().multiplyScalar(0.2 + rnd() * 0.6);
    sprite(scene, TEX.soft, p.clone().add(v), 0.12 + rnd() * 0.13, victimColor.clone().lerp(new THREE.Color(1, 1, 1), 0.25), 1);
  }
  sprite(scene, TEX.soft, p, 0.8 + power * 0.5, new THREE.Color(1, 0.95, 0.85), 0.9, { order: 6, additive: true });
  sprite(scene, TEX.ring, p, 1.1 + power * 0.9, new THREE.Color(1, 0.9, 0.7), 0.85, { order: 6, additive: true });
  if (power >= 1.3) sprite(scene, TEX2.star, p, 1.6 + power * 1.1, new THREE.Color(1, 0.97, 0.9), 1, { order: 7, additive: true, rotation: 0.3 });
}

// Unity-space helpers: build everything in Unity's left-handed coordinates and convert once (z mirrored).
import * as THREE from 'three';
export { THREE };
const D2R = Math.PI / 180;

export function hex(h) { const c = new THREE.Color(); c.set(h); return c; } // sRGB hex -> linear working color
export function rgb(r, g, b) { return new THREE.Color().setRGB(r, g, b, THREE.SRGBColorSpace); }
export function lerpColor(a, b, t) { return a.clone().lerp(b, t); } // NOTE: Unity lerps gamma values; close enough
export function lerpGamma(a, b, t) {
  const A = a.clone().convertLinearToSRGB(), B = b.clone().convertLinearToSRGB();
  return rgb(A.r + (B.r - A.r) * t, A.g + (B.g - A.g) * t, A.b + (B.b - A.b) * t);
}

// Unity Quaternion.Euler(x,y,z) = Ry * Rx * Rz (degrees), in Unity space
export function uEuler(x, y, z) {
  const qx = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(1, 0, 0), x * D2R);
  const qy = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), y * D2R);
  const qz = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 0, 1), z * D2R);
  return qy.multiply(qx).multiply(qz);
}
export function uAxis(axis, deg) { return new THREE.Quaternion().setFromAxisAngle(axis.clone().normalize(), deg * D2R); }
export const toQ = q => new THREE.Quaternion(-q.x, -q.y, q.z, q.w);
export const toV = v => new THREE.Vector3(v.x, v.y, -v.z);
export const V = (x, y, z) => new THREE.Vector3(x, y, z);
export function uRot(q, v) { return v.clone().applyQuaternion(q); } // rotate a Unity-space vector

/** Unity-like transform node. setLocal uses Unity-space values. */
export function node(parent, name) {
  const o = new THREE.Object3D(); o.name = name || '';
  if (parent) parent.add(o);
  return o;
}
export function setLocal(o, pos, q, scale) {
  if (pos) o.position.copy(toV(pos));
  if (q) o.quaternion.copy(toQ(q));
  if (scale) o.scale.copy(scale);
}

// Unity built-in primitive meshes (same dimensions)
export const GEO = {
  cube: new THREE.BoxGeometry(1, 1, 1),
  sphere: new THREE.SphereGeometry(0.5, 24, 16),
  capsule: new THREE.CapsuleGeometry(0.5, 1, 8, 16),
  cylinder: new THREE.CylinderGeometry(0.5, 0.5, 2, 24),
};

// Unity Standard material approximation (smoothness -> roughness)
export function stdMat(color, gloss = 0.35, opts = {}) {
  return new THREE.MeshStandardMaterial({ color, roughness: 1 - gloss, metalness: opts.metal || 0, map: opts.map || null, emissive: opts.emissive || new THREE.Color(0, 0, 0), emissiveIntensity: 1 });
}
export function glowMat(color, intensity) {
  return new THREE.MeshStandardMaterial({ color, roughness: 0.6, emissive: color.clone().multiplyScalar(intensity), emissiveIntensity: 1 });
}

export function part(parent, name, geo, mat, pos, scale, euler) {
  const m = new THREE.Mesh(geo, mat); m.name = name;
  m.castShadow = true; m.receiveShadow = true;
  parent.add(m);
  setLocal(m, pos, euler ? uEuler(euler[0], euler[1], euler[2]) : new THREE.Quaternion(), scale);
  return m;
}
export function pivot(parent, name, pos) { const o = node(parent, name); setLocal(o, pos, new THREE.Quaternion(), null); return o; }

/** Box with UVs in meters/tile (port of MaterialLib.Box). Built in Unity space then mirrored. */
export function boxGeo(sx, sy, sz, tile = 4) {
  const h = [sx / 2, sy / 2, sz / 2];
  const pos = [], nor = [], uv = [], idx = [];
  function face(n, u, v, uLen, vLen) {
    const s = pos.length / 3;
    const c = [n[0] * h[0], n[1] * h[1], n[2] * h[2]];
    const du = u.map(x => x * uLen / 2), dv = v.map(x => x * vLen / 2);
    const P = [[-1, -1], [1, -1], [1, 1], [-1, 1]];
    for (const [a, b] of P) {
      const p = [c[0] + a * du[0] + b * dv[0], c[1] + a * du[1] + b * dv[1], c[2] + a * du[2] + b * dv[2]];
      pos.push(p[0], p[1], -p[2]); nor.push(n[0], n[1], -n[2]);
    }
    uv.push(0, 0, uLen / tile, 0, uLen / tile, vLen / tile, 0, vLen / tile);
    // mirrored from Unity (left-handed, clockwise) into three.js (right-handed, counter-clockwise)
    idx.push(s, s + 1, s + 2, s, s + 2, s + 3);
  }
  face([0, 0, 1], [-1, 0, 0], [0, 1, 0], sx, sy);
  face([0, 0, -1], [1, 0, 0], [0, 1, 0], sx, sy);
  face([1, 0, 0], [0, 0, 1], [0, 1, 0], sz, sy);
  face([-1, 0, 0], [0, 0, -1], [0, 1, 0], sz, sy);
  face([0, 1, 0], [1, 0, 0], [0, 0, 1], sx, sz);
  face([0, -1, 0], [1, 0, 0], [0, 0, -1], sx, sz);
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
  g.setAttribute('normal', new THREE.Float32BufferAttribute(nor, 3));
  g.setAttribute('uv', new THREE.Float32BufferAttribute(uv, 2));
  g.setIndex(idx);
  return g;
}

/** Canvas texture from a Unity-style SetPixel(x,y) function (y = 0 is the bottom row). */
export function pixelTex(w, h, fn, repeat = true) {
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  const ctx = cv.getContext('2d'); const img = ctx.createImageData(w, h);
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const [r, g, b, a] = fn(x, y);
    const i = ((h - 1 - y) * w + x) * 4;
    img.data[i] = r * 255; img.data[i + 1] = g * 255; img.data[i + 2] = b * 255; img.data[i + 3] = (a === undefined ? 1 : a) * 255;
  }
  ctx.putImageData(img, 0, 0);
  const t = new THREE.CanvasTexture(cv);
  t.colorSpace = THREE.SRGBColorSpace;
  if (repeat) { t.wrapS = t.wrapT = THREE.RepeatWrapping; }
  t.anisotropy = 8;
  return t;
}

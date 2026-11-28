// Port of SkyDome.cs + SkylashGame.SetupLighting (v2)
import { THREE, rgb, uEuler, toV, V } from './u.js';

// gamma-space colors (like Unity's Color literals)
const g = (r, gg, b) => ({ r, g: gg, b });
export const SKY = {
  Zenith: g(0.25, 0.42, 0.74), UpperSky: g(0.52, 0.66, 0.86), Horizon: g(1.0, 0.8, 0.62), Below: g(0.62, 0.56, 0.56),
  SunGlow: g(1.0, 0.62, 0.3), Fog: g(0.9, 0.78, 0.7),
};
export const LIGHT = {
  sunEuler: [30, -138, 0], sunColor: g(1, 0.84, 0.66), sunIntensity: 1.45,
  ambSky: g(0.58, 0.65, 0.8), ambEq: g(0.7, 0.6, 0.55), ambGround: g(0.4, 0.34, 0.32),
  fogStart: 60, fogEnd: 700,
};
const lerpG = (a, b, t) => g(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t);
const toLin = c => rgb(Math.max(0, c.r), Math.max(0, c.g), Math.max(0, c.b));

export function sunDirU() { return new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(...LIGHT.sunEuler)); }

export function evaluateSky(dU, sunU) {
  const d = dU.clone().normalize(); const h = d.y; let c;
  if (h >= 0) { const t = Math.pow(h, 0.45); c = t < 0.35 ? lerpG(SKY.Horizon, SKY.UpperSky, t / 0.35) : lerpG(SKY.UpperSky, SKY.Zenith, (t - 0.35) / 0.65); }
  else c = lerpG(SKY.Horizon, SKY.Below, Math.min(1, -h * 5));
  const s = Math.max(0, d.dot(sunU.clone().negate()));
  const k = Math.pow(s, 5) * 0.38 + Math.pow(s, 48) * 0.55;
  c = g(c.r + SKY.SunGlow.r * k, c.g + SKY.SunGlow.g * k, c.b + SKY.SunGlow.b * k);
  c = lerpG(c, g(1, 0.7, 0.5), Math.pow(s, 3) * Math.max(0, Math.min(1, 1 - Math.abs(h) * 4)) * 0.35);
  return c;
}

export function setupEnv2(scene) {
  const sunU = sunDirU();
  scene.fog = new THREE.Fog(toLin(SKY.Fog), LIGHT.fogStart, LIGHT.fogEnd);
  scene.background = toLin(SKY.Horizon);
  // sky dome with vertex colors (Unity space -> mirrored)
  const lon = 96, lat = 48, R = 1200; const pos = [], col = [], idx = [];
  for (let y = 0; y <= lat; y++) { const phi = -Math.PI / 2 + Math.PI * y / lat;
    for (let x = 0; x <= lon; x++) { const th = x / lon * Math.PI * 2; const d = V(Math.cos(phi) * Math.cos(th), Math.sin(phi), Math.cos(phi) * Math.sin(th));
      pos.push(d.x * R, d.y * R, -d.z * R); const c = toLin(evaluateSky(d, sunU)); col.push(c.r, c.g, c.b); } }
  for (let y = 0; y < lat; y++) for (let x = 0; x < lon; x++) { const a = y * (lon + 1) + x, b = a + 1, c = a + lon + 1, d = c + 1; idx.push(a, c, b, b, c, d); }
  const geo = new THREE.BufferGeometry(); geo.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3)); geo.setAttribute('color', new THREE.Float32BufferAttribute(col, 3)); geo.setIndex(idx);
  const dome = new THREE.Mesh(geo, new THREE.MeshBasicMaterial({ vertexColors: true, side: THREE.DoubleSide, depthWrite: false, fog: false }));
  dome.renderOrder = -10; dome.frustumCulled = false; dome.userData.isSky = true; scene.add(dome);
  // sun disc
  const sunTex = (() => { const cv = document.createElement('canvas'); cv.width = cv.height = 64; const x = cv.getContext('2d'); const gr = x.createRadialGradient(32, 32, 0, 32, 32, 32); gr.addColorStop(0, 'rgba(255,255,255,1)'); gr.addColorStop(0.35, 'rgba(255,255,255,0.55)'); gr.addColorStop(1, 'rgba(255,255,255,0)'); x.fillStyle = gr; x.fillRect(0, 0, 64, 64); const t = new THREE.CanvasTexture(cv); t.colorSpace = THREE.SRGBColorSpace; return t; })();
  const sun = new THREE.Sprite(new THREE.SpriteMaterial({ map: sunTex, color: rgb(1, 0.93, 0.8), depthWrite: false, fog: false }));
  sun.scale.set(110, 110, 1); sun.renderOrder = -9; sun.userData.isSky = true; sun.userData.offset = toV(sunU.clone().negate().multiplyScalar(1100)); scene.add(sun);

  // trilight ambient as SH light probe
  const sh = new THREE.SphericalHarmonics3(); const basis = new Array(9).fill(0).map(() => 0); const coeff = []; for (let i = 0; i < 9; i++) coeff.push(new THREE.Vector3());
  const N = 4000; const amb = (d) => { const L = d.y >= 0 ? lerpG(LIGHT.ambEq, LIGHT.ambSky, d.y) : lerpG(LIGHT.ambEq, LIGHT.ambGround, -d.y); return toLin(L); };
  for (let i = 0; i < N; i++) { const z = 1 - 2 * (i + 0.5) / N, r = Math.sqrt(1 - z * z), ph = i * 2.399963; const d = new THREE.Vector3(r * Math.cos(ph), z, r * Math.sin(ph)); const b = []; THREE.SphericalHarmonics3.getBasisAt(d, b); const L = amb(d); for (let k = 0; k < 9; k++) coeff[k].add(new THREE.Vector3(L.r, L.g, L.b).multiplyScalar(b[k] * 4 * Math.PI / N)); }
  sh.set(coeff);
  scene.add(new THREE.LightProbe(sh, 1));

  const q = uEuler(...LIGHT.sunEuler);
  const light = new THREE.DirectionalLight(toLin(LIGHT.sunColor), LIGHT.sunIntensity * Math.PI);
  light.castShadow = true; light.shadow.mapSize.set(4096, 4096); light.shadow.bias = -0.0003; light.shadow.normalBias = 0.05;
  light.userData.dir = toV(sunU).normalize();
  scene.add(light); scene.add(light.target);
  return light;
}

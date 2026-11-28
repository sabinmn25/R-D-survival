// Port of PlayerVisual.cs (version 1): procedural rig + pose system.
import { THREE, hex, rgb, lerpGamma, part, pivot, node, setLocal, uEuler, toQ, toV, V, GEO, stdMat, glowMat } from './u.js';

export const PLAYER_COLORS = ['#2EC4B6', '#E8344E', '#FFBF1F', '#7B5CFF', '#4CD964', '#FF6FB5', '#3A86FF', '#FF7A2F'];
export const KIT = { TwinAnchor: 0, WebSlinger: 1, RocketBreaker: 2 };

export function buildCharacter1(kit, colorIndex) {
  const main = hex(PLAYER_COLORS[colorIndex % 8]);
  const dark = lerpGamma(main, rgb(0.08, 0.09, 0.12), 0.78);
  const light = lerpGamma(main, rgb(1, 1, 1), 0.55);
  const steel = rgb(0.78, 0.82, 0.88);
  const mMain = stdMat(main, 0.45), mDark = stdMat(dark, 0.3), mLight = stdMat(light, 0.35), mSteel = stdMat(steel, 0.85);
  const mGlow = glowMat(lerpGamma(main, rgb(1, 1, 1), 0.35), 2.5), mWhiteGlow = glowMat(rgb(1, 1, 1), 1.6);
  const heavy = kit === 2, web = kit === 1;
  const limbMat = web ? mMain : mDark, torsoMat = heavy ? mDark : mMain;
  const { cube, sphere, capsule, cylinder } = GEO;

  const root = new THREE.Group();
  const R = { root };
  R.model = pivot(root, 'Model', V(0, 0, 0));
  R.pelvis = pivot(R.model, 'Pelvis', V(0, 0.95, 0));
  part(R.pelvis, 'Hips', cube, mDark, V(0, 0, 0), V(0.34, 0.2, 0.22));
  R.torso = pivot(R.pelvis, 'Torso', V(0, 0.08, 0));
  const bulk = heavy ? 1.18 : 1;
  part(R.torso, 'Chest', capsule, torsoMat, V(0, 0.3, 0), V(0.42 * bulk, 0.33, 0.28 * bulk));
  part(R.torso, 'Plate', cube, heavy ? mMain : mLight, V(0, 0.4, 0.13 * bulk), V(0.3 * bulk, 0.2, 0.06));
  R.head = pivot(R.torso, 'Head', V(0, 0.62, 0));
  part(R.head, 'Skull', sphere, web ? mMain : mLight, V(0, 0.13, 0), V(0.34, 0.36, 0.34));
  if (web) {
    part(R.head, 'EyeL', cube, mWhiteGlow, V(-0.075, 0.15, 0.15), V(0.1, 0.06, 0.04), [0, 0, -15]);
    part(R.head, 'EyeR', cube, mWhiteGlow, V(0.075, 0.15, 0.15), V(0.1, 0.06, 0.04), [0, 0, 15]);
    part(R.torso, 'Emblem', cube, mDark, V(0, 0.42, 0.15), V(0.12, 0.12, 0.04), [0, 0, 45]);
  } else part(R.head, 'Visor', cube, mGlow, V(0, 0.15, 0.15), V(0.27, 0.08, 0.06));

  function arm(left) {
    const s = left ? -1 : 1;
    const sh = pivot(R.torso, 'Sh', V(0.27 * s, 0.55, 0));
    part(sh, 'Upper', capsule, limbMat, V(0, -0.16, 0), V(0.13, 0.17, 0.13));
    const el = pivot(sh, 'El', V(0, -0.32, 0));
    part(el, 'Fore', capsule, web ? mDark : mMain, V(0, -0.14, 0), V(0.12, 0.15, 0.12));
    const hand = pivot(el, 'Hand', V(0, -0.31, 0));
    part(hand, 'Fist', sphere, web ? mDark : mMain, V(0, 0, 0), V(0.13, 0.13, 0.13));
    if (left) { R.shL = sh; R.elL = el; R.handL = hand; } else { R.shR = sh; R.elR = el; R.handR = hand; }
  }
  function leg(left) {
    const s = left ? -1 : 1;
    const hip = pivot(R.pelvis, 'Hip', V(0.11 * s, -0.07, 0));
    part(hip, 'Thigh', capsule, web ? mMain : mDark, V(0, -0.21, 0), V(0.16, 0.22, 0.16));
    const kn = pivot(hip, 'Knee', V(0, -0.43, 0));
    part(kn, 'Shin', capsule, web ? mMain : mDark, V(0, -0.2, 0), V(0.14, 0.21, 0.14));
    part(kn, 'Foot', cube, web ? mDark : mLight, V(0, -0.41, 0.05), V(0.13, 0.09, 0.27));
    if (left) { R.hipL = hip; R.knL = kn; } else { R.hipR = hip; R.knR = kn; }
  }
  arm(true); arm(false); leg(true); leg(false);

  if (kit === 0) {
    R.gearL = part(R.pelvis, 'CanL', cylinder, mSteel, V(-0.27, -0.02, -0.02), V(0.12, 0.24, 0.12), [90, 0, 0]);
    R.gearR = part(R.pelvis, 'CanR', cylinder, mSteel, V(0.27, -0.02, -0.02), V(0.12, 0.24, 0.12), [90, 0, 0]);
    part(R.pelvis, 'Unit', cube, mDark, V(0, 0.02, -0.15), V(0.3, 0.16, 0.12));
    part(R.torso, 'Strap', cube, mDark, V(0, 0.28, 0.145), V(0.06, 0.4, 0.02), [0, 0, 30]);
    for (const h of [R.handL, R.handR]) {
      const g = pivot(h, 'Grip', V(0, 0, 0)); setLocal(g, null, uEuler(-60, 0, 0));
      part(g, 'Blade', cube, mSteel, V(0, -0.5, 0), V(0.05, 0.95, 0.025));
    }
  } else if (kit === 1) {
    part(R.elL, 'ShooterL', cylinder, mSteel, V(0, -0.24, 0), V(0.14, 0.04, 0.14));
    part(R.elR, 'ShooterR', cylinder, mSteel, V(0, -0.24, 0), V(0.14, 0.04, 0.14));
    R.gearL = R.handL; R.gearR = R.handR;
  } else {
    part(R.torso, 'Pack', cube, mSteel, V(0, 0.32, -0.22), V(0.4, 0.46, 0.2));
    R.gearL = part(R.torso, 'NozL', cylinder, mDark, V(-0.12, 0.06, -0.25), V(0.13, 0.08, 0.13));
    R.gearR = part(R.torso, 'NozR', cylinder, mDark, V(0.12, 0.06, -0.25), V(0.13, 0.08, 0.13));
    part(R.shL, 'PadL', cube, mMain, V(0, 0.02, 0), V(0.24, 0.12, 0.24));
    part(R.shR, 'PadR', cube, mMain, V(0, 0.02, 0), V(0.24, 0.12, 0.24));
    const g = pivot(R.handR, 'Grip', V(0, 0, 0)); setLocal(g, null, uEuler(-70, 0, 0));
    part(g, 'Handle', cylinder, mDark, V(0, -0.45, 0), V(0.07, 0.55, 0.07));
    part(g, 'Head', cube, mSteel, V(0, -0.95, 0), V(0.62, 0.34, 0.34));
    part(g, 'Band', cube, mGlow, V(0, -0.95, 0), V(0.18, 0.36, 0.36));
  }
  R.kit = kit; R.main = main; R.light = light;
  return R;
}

// ---- pose system (port of Pose / ApplyPose / AttackPoses)
export function basePose(state) {
  const p = { ShL: [0, 0, 0], ShR: [0, 0, 0], ElL: 0, ElR: 0, HipL: 0, HipR: 0, KnL: 0, KnR: 0, Twist: 0, Pitch: 0, Crouch: 0 };
  const t = state.t || 0;
  if (state.mode === 'run') {
    const amp = Math.min(1, state.speed / 9) * 48, s = Math.sin(state.phase);
    p.HipL = s * amp; p.HipR = -s * amp;
    p.KnL = Math.max(0, Math.sin(state.phase + 1.4)) * amp * 1.5 + 5;
    p.KnR = Math.max(0, Math.sin(state.phase + 1.4 + Math.PI)) * amp * 1.5 + 5;
    p.ShL = [-s * amp * 0.9, 0, -8]; p.ShR = [s * amp * 0.9, 0, 8];
    p.ElL = p.ElR = -25 - amp * 0.6; p.Twist = s * amp * 0.25;
  } else if (state.mode === 'idle') {
    p.ShL = [0, 0, -8]; p.ShR = [0, 0, 8]; p.ElL = p.ElR = -25; p.KnL = p.KnR = 5;
  } else if (state.mode === 'air') {
    const fall = Math.max(-1, Math.min(1, -(state.vy || 0) / 20));
    p.HipL = -30; p.HipR = -10 + fall * 15; p.KnL = 55; p.KnR = 30;
    p.ShL = [-30, 0, -45 - fall * 20]; p.ShR = [-30, 0, 45 + fall * 20]; p.ElL = p.ElR = -30;
    if (state.flight && state.kit === 0) { p.ShL = [40, 0, -55]; p.ShR = [40, 0, 55]; p.ElL = p.ElR = -10; p.HipL = p.HipR = 15; p.KnL = p.KnR = 25; }
    if (state.jet && state.kit === 2) { p.HipL = 10; p.HipR = 5; p.KnL = 20; p.KnR = 30; p.ShL = [20, 0, -35]; p.ShR = [20, 0, 35]; }
  }
  return p;
}
const lerp = (a, b, t) => a + (b - a) * t;
export function lerpPose(a, b, t) {
  const o = {};
  for (const k in a) o[k] = Array.isArray(a[k]) ? a[k].map((v, i) => lerp(v, b[k][i], t)) : lerp(a[k], b[k], t);
  return o;
}
export function attackPoses(style, base) {
  const w = JSON.parse(JSON.stringify(base)), s = JSON.parse(JSON.stringify(base));
  switch (style) {
    case 'SlashRight': w.ShR = [-150, 0, 50]; w.ElR = -40; w.Twist = 35; s.ShR = [-55, 0, -45]; s.ElR = -5; s.Twist = -40; w.ShL = s.ShL = [20, 0, -40]; break;
    case 'SlashDouble': w.ShL = [-170, 0, -35]; w.ShR = [-170, 0, 35]; w.ElL = w.ElR = -50; w.Pitch = -15; s.ShL = [-35, 0, 25]; s.ShR = [-35, 0, -25]; s.ElL = s.ElR = 0; s.Pitch = 30; break;
    case 'Kick': w.HipR = -40; w.KnR = 100; s.HipR = -105; s.KnR = 0; s.Pitch = -22; s.Twist = 15; w.ShL = s.ShL = [-30, 0, -60]; w.ShR = s.ShR = [-10, 0, 60]; break;
    case 'Cross': w.ShR = [-60, 0, 0]; w.ElR = -110; s.ShR = [-92, 0, -8]; s.ElR = 0; s.Twist = 30; w.ShL = s.ShL = [-50, 0, -10]; w.ElL = s.ElL = -110; break;
    case 'HammerSide': w.ShR = [-90, 0, 120]; w.ElR = -20; w.Twist = 65; s.ShR = [-90, 0, -45]; s.ElR = 0; s.Twist = -55; w.ShL = s.ShL = [-40, 0, -30]; break;
    case 'HammerOver': w.ShL = [-200, 0, -15]; w.ShR = [-200, 0, 15]; w.ElL = w.ElR = -40; w.Pitch = -25; s.ShL = [-45, 0, 10]; s.ShR = [-45, 0, -10]; s.ElL = s.ElR = 0; s.Pitch = 35; s.Crouch = 0.12; break;
    case 'Uppercut': w.ShR = [25, 0, 25]; w.ElR = -60; w.Twist = 30; w.Crouch = 0.2; s.ShR = [-190, 0, 0]; s.ElR = 0; s.Twist = -25; s.Crouch = -0.05; s.Pitch = -15; break;
  }
  return [w, s];
}
export function applyPose(R, p, lean) {
  setLocal(R.pelvis, V(0, 0.95 - p.Crouch, 0), new THREE.Quaternion());
  setLocal(R.torso, null, uEuler(p.Pitch * 0.4, p.Twist, 0));
  setLocal(R.head, null, uEuler(-p.Pitch * 0.3, -p.Twist * 0.5, 0));
  setLocal(R.shL, null, uEuler(...p.ShL)); setLocal(R.shR, null, uEuler(...p.ShR));
  setLocal(R.elL, null, uEuler(p.ElL, 0, 0)); setLocal(R.elR, null, uEuler(p.ElR, 0, 0));
  setLocal(R.hipL, null, uEuler(p.HipL, 0, 0)); setLocal(R.hipR, null, uEuler(p.HipR, 0, 0));
  setLocal(R.knL, null, uEuler(p.KnL, 0, 0)); setLocal(R.knR, null, uEuler(p.KnR, 0, 0));
  if (lean) setLocal(R.model, null, uEuler(lean[0], lean[2] || 0, lean[1]));
}
/** Point an arm at a world (three-space) target, like PlayerVisual.AimArm. */
export function aimArm(sh, el, targetThree) {
  sh.updateWorldMatrix(true, false);
  const shPos = new THREE.Vector3().setFromMatrixPosition(sh.matrixWorld);
  const dir = targetThree.clone().sub(shPos).normalize();
  const parentQ = new THREE.Quaternion(); sh.parent.getWorldQuaternion(parentQ);
  const armDown = new THREE.Vector3(0, -1, 0).applyQuaternion(parentQ);
  const q = new THREE.Quaternion().setFromUnitVectors(armDown, dir).multiply(parentQ);
  sh.quaternion.copy(parentQ.clone().invert().multiply(q));
  el.quaternion.identity();
}
/** Place a character at a Unity-space position with Unity yaw. */
export function place(R, pos, yaw) { setLocal(R.root, pos, uEuler(0, yaw, 0)); }

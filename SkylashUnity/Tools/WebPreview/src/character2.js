// Port of CharacterRig.cs (v2).
import { THREE, hex, rgb, lerpGamma, part, pivot, setLocal, uEuler, V, GEO, stdMat } from './u.js';
import { applyPose as applyPose1 } from './character1.js';

export const PLAYER_COLORS = ['#2EC4B6', '#E8344E', '#FFBF1F', '#7B5CFF', '#4CD964', '#FF6FB5', '#3A86FF', '#FF7A2F'];
const glowM = (c, k) => new THREE.MeshStandardMaterial({ color: c, roughness: 0.5, emissive: c.clone().multiplyScalar(Math.pow(k, 2.2)) });
const mulG = (c, k) => { const s = c.clone().convertLinearToSRGB(); return rgb(s.r * k, s.g * k, s.b * k); };

export function buildCharacter2(kit, colorIndex) {
  const anchor = kit === 0, web = kit === 1, heavy = kit === 2;
  const main = hex(PLAYER_COLORS[colorIndex % 8]);
  const mainDark = mulG(main, 0.7);
  const light = lerpGamma(main, rgb(1, 1, 1), 0.55);
  const Steel = rgb(0.74, 0.78, 0.84), DarkSteel = hex('#3A3F4A'), Leather = hex('#4E3A2E'), Khaki = hex('#D9CCB2'), SuitDark = hex('#1C1D26'), Helmet = hex('#2E323C');
  const mMain = stdMat(main, 0.45), mMainDark = stdMat(mainDark, 0.4), mSteel = stdMat(Steel, 0.8), mDarkSteel = stdMat(DarkSteel, 0.55), mLeather = stdMat(Leather, 0.25), mKhaki = stdMat(Khaki, 0.15), mSuit = stdMat(SuitDark, 0.5), mHelmet = stdMat(Helmet, 0.6);
  const mGlow = glowM(lerpGamma(main, rgb(1, 1, 1), 0.45), 2.6), mWhite = glowM(rgb(1, 1, 1), 1.8), mAmber = glowM(hex('#FFB547'), 2.6);
  const chest = heavy ? mDarkSteel : mMain, belly = anchor ? mMainDark : web ? mSuit : mDarkSteel, upperArm = web ? mSuit : heavy ? mDarkSteel : mMain;
  const foreArm = mMain, glove = web ? mMain : heavy ? mMain : mLeather, thigh = anchor ? mKhaki : web ? mSuit : mDarkSteel, shin = anchor ? mKhaki : web ? mMain : mDarkSteel, boot = anchor ? mLeather : web ? mMain : mDarkSteel;
  const bulk = heavy ? 1.22 : web ? 0.94 : 1;
  const { cube, sphere: sph, capsule: cap, cylinder: cyl } = GEO;
  const P = (par, n, g, m, pos, sc, e) => part(par, n, g, m, pos, sc, e);
  const R = { kit, main, light };
  const root = new THREE.Group(); R.root = root;
  R.model = pivot(root, 'Model', V(0, 0, 0));
  R.pelvis = pivot(R.model, 'Pelvis', V(0, 0.95, 0));
  P(R.pelvis, 'Hips', cap, belly, V(0, 0.02, 0), V(0.34 * bulk, 0.13, 0.24 * bulk));
  P(R.pelvis, 'Belt', cyl, anchor ? mLeather : heavy ? mSteel : mSuit, V(0, 0.07, 0), V(0.38 * bulk, 0.035, 0.28 * bulk));
  R.torso = pivot(R.pelvis, 'Torso', V(0, 0.08, 0));
  P(R.torso, 'Abdomen', cap, belly, V(0, 0.14, 0), V(0.33 * bulk, 0.16, 0.24 * bulk));
  P(R.torso, 'Chest', cap, chest, V(0, 0.38, 0.01), V(0.47 * bulk, 0.25, 0.3 * bulk));
  P(R.torso, 'Neck', cyl, web ? mMain : mHelmet, V(0, 0.57, 0), V(0.12, 0.05, 0.12));
  R.head = pivot(R.torso, 'Head', V(0, 0.63, 0));
  for (let s = 0; s < 2; s++) {
    const left = s === 0, x = left ? -1 : 1, hk = heavy ? 1.15 : 1;
    const sh = pivot(R.torso, 'Sh', V(0.26 * x * bulk, 0.5, 0));
    P(sh, 'Delt', sph, heavy ? mMain : chest, V(0, -0.02, 0), V(0.17 * bulk, 0.17 * bulk, 0.17 * bulk));
    P(sh, 'Upper', cap, upperArm, V(0, -0.15, 0), V(0.12 * hk, 0.15 * hk, 0.12 * hk));
    const el = pivot(sh, 'El', V(0, -0.3, 0));
    P(el, 'Fore', cap, foreArm, V(0, -0.13, 0), V(0.11 * hk, 0.14 * hk, 0.11 * hk));
    const hand = pivot(el, 'Hand', V(0, -0.29, 0));
    const gk = heavy ? 1.3 : 1;
    P(hand, 'Glove', cube, glove, V(0, 0, 0), V(0.1 * gk, 0.11 * gk, 0.11 * gk));
    if (heavy) P(el, 'Gauntlet', cube, mMain, V(0, -0.17, 0), V(0.17, 0.2, 0.17));
    if (web) { P(el, 'Shooter', cyl, mSteel, V(0, -0.24, 0), V(0.13, 0.035, 0.13)); P(el, 'ShooterGlow', cyl, mWhite, V(0, -0.27, 0), V(0.135, 0.008, 0.135)); }
    if (left) { R.shL = sh; R.elL = el; R.handL = hand; } else { R.shR = sh; R.elR = el; R.handR = hand; }
  }
  for (let s = 0; s < 2; s++) {
    const left = s === 0, x = left ? -1 : 1, hk = heavy ? 1.12 : 1, bk = heavy ? 1.15 : 1;
    const hip = pivot(R.pelvis, 'Hip', V(0.11 * x * bulk, -0.06, 0));
    P(hip, 'Thigh', cap, thigh, V(0, -0.21, 0), V(0.15 * hk, 0.22 * hk, 0.15 * hk));
    const kn = pivot(hip, 'Knee', V(0, -0.43, 0));
    P(kn, 'Shin', cap, shin, V(0, -0.19, 0), V(0.13 * hk, 0.2 * hk, 0.13 * hk));
    P(kn, 'Boot', cube, boot, V(0, -0.37, 0.04), V(0.14 * bk, 0.15 * bk, 0.28 * bk));
    if (anchor) P(hip, 'ThighStrap', cyl, mLeather, V(0, -0.2, 0), V(0.17, 0.02, 0.17));
    if (heavy) P(kn, 'KneePad', cube, mMain, V(0, 0.02, 0.07), V(0.14, 0.13, 0.08));
    if (left) { R.hipL = hip; R.knL = kn; } else { R.hipR = hip; R.knR = kn; }
  }
  if (anchor) {
    P(R.head, 'Helmet', sph, mHelmet, V(0, 0.13, 0), V(0.3, 0.33, 0.31));
    P(R.head, 'Goggles', cube, mGlow, V(0, 0.15, 0.13), V(0.25, 0.07, 0.08));
    P(R.head, 'Mask', cube, mMainDark, V(0, 0.05, 0.12), V(0.2, 0.08, 0.07));
    P(R.torso, 'StrapL', cube, mLeather, V(-0.05, 0.33, 0.155), V(0.045, 0.42, 0.02), [0, 0, 28]);
    P(R.torso, 'StrapR', cube, mLeather, V(0.05, 0.33, 0.155), V(0.045, 0.42, 0.02), [0, 0, -28]);
    P(R.torso, 'Buckle', cube, mSteel, V(0, 0.33, 0.165), V(0.07, 0.07, 0.02));
    P(R.torso, 'ScarfRing', cyl, mMainDark, V(0, 0.56, 0), V(0.2, 0.05, 0.2));
    R.scarf = pivot(R.torso, 'Scarf', V(0, 0.56, -0.09));
    P(R.scarf, 'ScarfTail', cube, mMainDark, V(0.03, -0.16, -0.02), V(0.09, 0.3, 0.02));
    R.tails = pivot(R.pelvis, 'Tails', V(0, 0.08, -0.12));
    P(R.tails, 'TailL', cube, mMain, V(-0.09, -0.17, 0), V(0.15, 0.34, 0.025), [0, 0, -6]);
    P(R.tails, 'TailR', cube, mMain, V(0.09, -0.17, 0), V(0.15, 0.34, 0.025), [0, 0, 6]);
    for (let s = 0; s < 2; s++) {
      const x = s === 0 ? -1 : 1;
      P(R.pelvis, 'GearUnit', cube, mDarkSteel, V(0.25 * x, 0, 0.02), V(0.09, 0.15, 0.2));
      P(R.pelvis, 'Canister', cyl, mSteel, V(0.24 * x, 0.08, -0.2), V(0.09, 0.17, 0.09), [90, 0, 0]);
      P(R.pelvis, 'Magazine', cube, mSteel, V(0.3 * x, -0.17, -0.06), V(0.07, 0.13, 0.46), [12, 0, 0]);
      const g = pivot(R.pelvis, 'AnchorOut', V(0.26 * x, 0, 0.13)); if (s === 0) R.gearL = g; else R.gearR = g;
    }
    for (const h of [R.handL, R.handR]) {
      const grip = pivot(h, 'Grip', V(0, 0, 0)); setLocal(grip, null, uEuler(-60, 0, 0));
      P(grip, 'Hilt', cube, mLeather, V(0, -0.04, 0), V(0.045, 0.14, 0.045));
      P(grip, 'Guard', cube, mSteel, V(0, -0.12, 0), V(0.1, 0.025, 0.05));
      P(grip, 'Blade', cube, mSteel, V(0, -0.58, 0), V(0.055, 0.9, 0.014));
      P(grip, 'Edge', cube, mGlow, V(0.03, -0.58, 0), V(0.012, 0.86, 0.018));
      const tip = pivot(grip, 'Tip', V(0, -1.0, 0)); if (h === R.handL) R.tipL = tip; else R.tipR = tip;
    }
  } else if (web) {
    P(R.head, 'Mask', sph, mMain, V(0, 0.13, 0), V(0.29, 0.33, 0.3));
    for (let s = 0; s < 2; s++) {
      const x = s === 0 ? -1 : 1;
      P(R.head, 'EyeRim', cube, mSuit, V(0.065 * x, 0.15, 0.13), V(0.13, 0.05, 0.04), [0, -14 * x, 14 * x]);
      P(R.head, 'Eye', cube, mWhite, V(0.065 * x, 0.15, 0.139), V(0.11, 0.022, 0.035), [0, -14 * x, 14 * x]);
      P(R.torso, 'Chevron', cube, mWhite, V(0.05 * x, 0.43, 0.16), V(0.15, 0.028, 0.02), [0, 0, 32 * x]);
      P(R.torso, 'SidePanel', cube, mSuit, V(0.2 * x, 0.33, 0), V(0.06, 0.32, 0.22));
    }
    P(R.torso, 'Spine', cube, mSuit, V(0, 0.34, -0.14), V(0.06, 0.4, 0.03));
    R.gearL = R.handL; R.gearR = R.handR; R.tipL = R.handL; R.tipR = R.handR;
  } else {
    P(R.head, 'Helm', sph, mDarkSteel, V(0, 0.13, 0), V(0.34, 0.35, 0.34));
    P(R.head, 'VisorH', cube, mGlow, V(0, 0.16, 0.15), V(0.24, 0.05, 0.06));
    P(R.head, 'VisorV', cube, mGlow, V(0, 0.1, 0.162), V(0.05, 0.1, 0.04));
    P(R.head, 'Crest', cube, mMain, V(0, 0.31, -0.02), V(0.05, 0.1, 0.3));
    P(R.torso, 'ChestPlate', cube, mMain, V(0, 0.4, 0.15), V(0.4, 0.24, 0.09));
    P(R.torso, 'AbPlate', cube, mSteel, V(0, 0.15, 0.12), V(0.28, 0.08, 0.06));
    P(R.torso, 'AbPlate2', cube, mSteel, V(0, 0.05, 0.11), V(0.26, 0.07, 0.06));
    P(R.shL, 'Pauldron', sph, mMain, V(-0.02, 0.05, 0), V(0.32, 0.22, 0.32));
    P(R.shR, 'Pauldron', sph, mMain, V(0.02, 0.05, 0), V(0.32, 0.22, 0.32));
    P(R.torso, 'PackHousing', cube, mDarkSteel, V(0, 0.36, -0.21), V(0.36, 0.38, 0.14));
    for (let s = 0; s < 2; s++) {
      const x = s === 0 ? -1 : 1;
      P(R.torso, 'Tank', cyl, mSteel, V(0.12 * x, 0.36, -0.3), V(0.15, 0.2, 0.15));
      const noz = P(R.torso, 'Nozzle', cyl, mDarkSteel, V(0.12 * x, 0.1, -0.3), V(0.13, 0.06, 0.13));
      P(R.torso, 'NozzleGlow', cyl, mAmber, V(0.12 * x, 0.04, -0.3), V(0.11, 0.012, 0.11));
      if (s === 0) R.gearL = noz; else R.gearR = noz;
    }
    const grip = pivot(R.handR, 'Grip', V(0, 0, 0)); setLocal(grip, null, uEuler(-70, 0, 0));
    P(grip, 'Handle', cyl, mDarkSteel, V(0, -0.42, 0), V(0.06, 0.52, 0.06));
    P(grip, 'Wrap', cyl, stdMat(Leather, 0.2), V(0, -0.08, 0), V(0.075, 0.12, 0.075));
    P(grip, 'HeadCore', cyl, mSteel, V(0, -0.92, 0), V(0.34, 0.36, 0.34), [0, 0, 90]);
    P(grip, 'HeadBand', cyl, mGlow, V(0, -0.92, 0), V(0.36, 0.07, 0.36), [0, 0, 90]);
    P(grip, 'HeadCapL', cyl, mDarkSteel, V(-0.37, -0.92, 0), V(0.38, 0.03, 0.38), [0, 0, 90]);
    P(grip, 'HeadCapR', cyl, mDarkSteel, V(0.37, -0.92, 0), V(0.38, 0.03, 0.38), [0, 0, 90]);
    R.tipR = pivot(grip, 'Tip', V(0, -0.92, 0)); R.tipL = R.handL;
  }
  return R;
}

export function stance(kit, breath) {
  const p = { ShL: [-12, 0, -12], ShR: [-12, 0, 12], ElL: -35, ElR: -35, HipL: -6, HipR: 4, KnL: 10, KnR: 6, Twist: 0, Pitch: 0, Crouch: 0.03 + breath * 0.01 };
  if (kit === 0) { p.ShL = [-20, 0, -24]; p.ShR = [-20, 0, 24]; p.ElL = p.ElR = -30; }
  else if (kit === 1) { p.ShL = [-35, 0, -14]; p.ShR = [-30, 0, 14]; p.ElL = p.ElR = -80; p.HipL = -14; p.HipR = 10; p.KnL = 24; p.KnR = 18; p.Crouch = 0.07; p.Pitch = 6; }
  else { p.ShR = [-22, 0, 16]; p.ElR = -78; p.ShL = [-10, 0, -20]; p.ElL = -25; p.HipL = -8; p.HipR = 8; p.KnL = 12; p.KnR = 10; }
  p.ShL[2] -= breath * 2; p.ShR[2] += breath * 2;
  return p;
}
export function applyPose2(R, p, lean) { applyPose1(R, p, lean); }
export function applyCloth(R, stream, flutter) {
  if (R.tails) setLocal(R.tails, null, uEuler(8 + (70 - 8) * stream + flutter * 6, 0, 0));
  if (R.scarf) setLocal(R.scarf, null, uEuler(10 + (85 - 10) * stream + flutter * 10, flutter * 8, 0));
}

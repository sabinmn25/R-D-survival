// Scenes rendered with the version-2 (redesigned) look.
import { THREE, rgb, hex, toV, toQ, uEuler, V } from './u.js';
import { focusShadow, rigCamera, lookCamera } from './env.js';
import { setupEnv2 } from './env2.js';
import { buildArena2 } from './arena2.js';
import { mulberry, hitBurst2, rope, sprite, ribbon, TEX } from './fx.js';
import { drawHud2, drawMenu2 } from './hud2.js';
import { basePose, attackPoses, lerpPose, aimArm } from './character1.js';
import { buildCharacter2, stance, applyPose2, applyCloth } from './character2.js';
import { place } from './character1.js';

export function build(name, ui) {
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(72, 1920 / 1080, 0.08, 1500);
  const sun = setupEnv2(scene);
  const arena = buildArena2(scene);
  if (name === 'aerial') { lookCamera(camera, V(-150, 170, -235), V(0, 20, 0), 50); focusShadow(sun, toV(V(0, 0, 0)), 230); }
  else if (name === 'street') { lookCamera(camera, V(28, 2.2, -84), V(28, 18, 0), 75); focusShadow(sun, toV(V(28, 0, -50)), 70); }
  else if (name === 'roof') { lookCamera(camera, V(-60, 75, -70), V(20, 45, 30), 70); focusShadow(sun, toV(V(-10, 40, -10)), 90); }
  else if (name === 'dbg') { lookCamera(camera, V(-10, 25, -95), V(14, 20, -70), 60); focusShadow(sun, toV(V(14, 0, -70)), 60); }
  else if (name === 'showbg') { lookCamera(camera, V(1.3, 50.0, -12.6), V(0, 49.6, -17), 40); focusShadow(sun, toV(V(0, 48, -17)), 25); }
  if (name === 'lineup') {
    const cols = [0, 3, 2];
    for (let i = 0; i < 3; i++) { const c = buildCharacter2(i, cols[i]); scene.add(c.root); place(c, V((i - 1) * 1.7, 48.7, -17), 180); applyPose2(c, stance(i, 0), [0, 0]); applyCloth(c, 0.15, 0); }
    lookCamera(camera, V(0, 50.0, -22.4), V(0, 49.65, -17), 36); focusShadow(sun, toV(V(0, 48, -17)), 12);
  }
  if (name === 'lineupback') {
    for (let i = 0; i < 3; i++) { const c = buildCharacter2(i, i); scene.add(c.root); place(c, V((i - 1) * 1.7, 48.7, -17), 0); applyPose2(c, stance(i, 0), [0, 0]); applyCloth(c, 0.15, 0); }
    lookCamera(camera, V(0, 50.0, -22.4), V(0, 49.65, -17), 36); focusShadow(sun, toV(V(0, 48, -17)), 12);
  }
  const rnd = mulberry(5);
  const worldOf = o => { o.updateWorldMatrix(true, false); return new THREE.Vector3().setFromMatrixPosition(o.matrixWorld); };
  const project = p => { const v = p.clone().project(camera); return { x: (v.x + 1) / 2 * 1920, y: (1 - v.y) / 2 * 1080 }; };
  const rayU = (o, d, max = 200) => { const rc = new THREE.Raycaster(toV(o), toV(d).normalize(), 0, max); const h = rc.intersectObjects(arena.colliders, false)[0]; return h ? h.point : null; };
  if (name === 'menu') {
    const c = buildCharacter2(0, 0); scene.add(c.root);
    const P = V(0, 48.7, -17), C = V(1.3, 50.0, -12.6);
    const yaw = Math.atan2(C.x - P.x, C.z - P.z) * 180 / Math.PI + 8;
    place(c, P, yaw); applyPose2(c, stance(0, 0.3), [0, 0]); applyCloth(c, 0.2, 0.1);
    lookCamera(camera, C, V(0, 49.75, -17), 40); focusShadow(sun, toV(P), 14);
    scene.userData.draw = () => drawMenu2(ui, { name: 'Sabin', kit: 0 });
  }
  if (name === 'swing') {
    const P = V(28, 27, -46), yaw = 0, speed = 38;
    const me = buildCharacter2(0, 0); scene.add(me.root); place(me, P, yaw);
    applyPose2(me, basePose({ mode: 'air', flight: true, kit: 0, vy: -4 }), [26, -12]); applyCloth(me, 1, 0.4);
    scene.updateMatrixWorld(true);
    rigCamera(camera, V(P.x, P.y + 1.65, P.z), yaw - 8, 6, 5.9, 72 + 28 * 0.6);
    const aL = rayU(V(P.x, P.y + 1, P.z), V(-0.75, 0.5, 0.75)), aR = rayU(V(P.x, P.y + 1, P.z), V(0.75, 0.55, 0.9));
    if (aL) rope(scene, worldOf(me.gearL), aL, rgb(0.2, 0.22, 0.26), 0.04);
    if (aR) rope(scene, worldOf(me.gearR), aR, rgb(0.2, 0.22, 0.26), 0.04);
    // (Unity hides your own speed trail; remote players still show theirs)
    for (let i = 0; i < 12; i++) sprite(scene, TEX.soft, toV(V(P.x + (i % 2 ? 0.3 : -0.3) + (rnd() - 0.5) * 0.5, P.y + 1.0 + rnd() * 0.4, P.z - 0.5 - i * 0.32)), 0.4 + i * 0.09, rgb(0.97, 0.98, 1), 0.55 * (1 - i / 12));
    const E = V(20, 34, -8);
    const en = buildCharacter2(1, 3); scene.add(en.root); place(en, E, 150);
    applyPose2(en, basePose({ mode: 'air', kit: 1, vy: 4 }), [12, 18]);
    scene.updateMatrixWorld(true);
    const wA = rayU(V(E.x, E.y + 1.5, E.z), V(-0.35, 1, 0.25));
    if (wA) { aimArm(en.shR, en.elR, wA); scene.updateMatrixWorld(true); rope(scene, worldOf(en.handR), wA, rgb(0.97, 0.97, 1), 0.05, 0.3); }
    focusShadow(sun, toV(P), 70);
    const tag = project(worldOf(en.head).add(new THREE.Vector3(0, 0.6, 0)));
    scene.userData.draw = () => drawHud2(ui, { kit: 0, hp: 82, ghost: 82, res: 0.64, speed, mult: 1 + Math.min(2, (speed - 8) / 22), kills: 4, lead: '1위  Mina · 6킬',
      feed: [{ t: '<b><color=#2EC4B6>Sabin</color></b>  <color=#9AA3B5>─회전베기→</color>  <color=#FFBF1F>BOT-2</color>', c: [0.18, 0.77, 0.71, 1] }, { t: '<b><color=#9B7BFF>Mina</color></b>  <color=#9AA3B5>─거미줄→</color>  <color=#4CD964>Jun</color>', c: [0.61, 0.48, 1, 1] }],
      tags: [{ x: tag.x, y: tag.y, name: 'Mina', color: [0.61, 0.48, 1, 1], hp: 0.7 }], cdSpecial: 0 });
  }
  if (name === 'combat') {
    const P = V(56, 0.02, 40), yaw = 190;
    const me = buildCharacter2(2, 2); scene.add(me.root); place(me, P, yaw);
    const [w, s] = attackPoses('HammerOver', stance(2, 0));
    applyPose2(me, lerpPose(w, s, 0.92), [14, 0]);
    const fwd = new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, yaw, 0));
    const E = P.clone().add(fwd.clone().multiplyScalar(2.2));
    const en = buildCharacter2(1, 3); scene.add(en.root); place(en, V(E.x, 0.35, E.z), yaw + 180);
    const fl = basePose({ mode: 'air', kit: 1, vy: 6 }); fl.Pitch -= 30; fl.ShL[2] -= 34; fl.ShR[2] += 34;
    applyPose2(en, fl, [-24, 8]);
    en.root.traverse(o => { if (o.isMesh) { o.material = o.material.clone(); o.material.emissive = new THREE.Color(1, 1, 1).multiplyScalar(0.85); } });
    rigCamera(camera, V(P.x, P.y + 1.65, P.z), yaw - 22, 4, 4.6, 74);
    scene.updateMatrixWorld(true);
    const hitP = toV(V(E.x - fwd.x * 0.3, 1.3, E.z - fwd.z * 0.3));
    hitBurst2(scene, camera, hitP, toV(V(fwd.x, 0.6, fwd.z)), hex('#7B5CFF'), 1.8, rnd);
    const num = project(hitP.clone().add(new THREE.Vector3(0, 1.0, 0)));
    const tag = project(worldOf(en.head).add(new THREE.Vector3(0, 0.6, 0)));
    focusShadow(sun, toV(P), 30);
    scene.userData.draw = () => drawHud2(ui, { kit: 2, hp: 64, ghost: 71, res: 0.9, speed: 3, kills: 7, lead: '현재 1위!', combo: 3, hitMarker: true, heavy: true, impact: true,
      numbers: [{ x: num.x, y: num.y, v: 23, big: true, color: [1, 0.82, 0.25, 1] }], cdSpecial: 0.6, cdDash: 1.2,
      feed: [{ t: '<b><color=#FFBF1F>Sabin</color></b>  <color=#9AA3B5>─내려찍기→</color>  <color=#4CD964>BOT-1</color>', c: [1, 0.75, 0.12, 1] }],
      tags: [{ x: tag.x, y: tag.y, name: 'Mina', color: [0.61, 0.48, 1, 1], hp: 0.31 }] });
  }
  return { scene, camera };
}

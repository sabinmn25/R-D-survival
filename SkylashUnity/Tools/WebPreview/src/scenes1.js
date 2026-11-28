// Scenes rendered with the version-1 (currently committed) design.
import { THREE, rgb, hex, toV, toQ, uEuler, V } from './u.js';
import { makeSky, makeSun, focusShadow, rigCamera, lookCamera } from './env.js';
import { buildArena1 } from './arena1.js';
import { buildCharacter1, basePose, attackPoses, lerpPose, applyPose, aimArm, place, PLAYER_COLORS } from './character1.js';
import { hitBurst, rope, sprite, ribbon, TEX, mulberry } from './fx.js';
import { drawHud1, drawMenu1 } from './hud1.js';

export function setupEnv1(scene) {
  scene.fog = new THREE.Fog(rgb(0.66, 0.76, 0.88), 120, 520);
  scene.add(new THREE.HemisphereLight(rgb(0.55, 0.66, 0.82), rgb(0.28, 0.26, 0.24), Math.PI));
  const sun = makeSun(scene, [48, -35, 0], rgb(1, 0.94, 0.84), 1.25);
  makeSky(scene, { zenith: rgb(0.3, 0.48, 0.8), horizon: rgb(0.78, 0.84, 0.9), ground: rgb(0.42, 0.42, 0.44), sunDir: sun.userData.dir.clone().negate(), sunColor: rgb(1, 0.9, 0.7), sunSize: 0.9993 });
  return sun;
}

export function raycastU(arena, originU, dirU, max = 200) {
  const rc = new THREE.Raycaster(toV(originU), toV(dirU).normalize(), 0, max);
  const hit = rc.intersectObjects(arena.colliders, false)[0];
  return hit ? { pointThree: hit.point, pointU: new THREE.Vector3(hit.point.x, hit.point.y, -hit.point.z), dist: hit.distance } : null;
}
export function worldOf(o) { o.updateWorldMatrix(true, false); return new THREE.Vector3().setFromMatrixPosition(o.matrixWorld); }
export function project(cam, pThree) { const p = pThree.clone().project(cam); return { x: (p.x + 1) / 2 * 1920, y: (1 - p.y) / 2 * 1080, z: p.z }; }

export function build(name, ui) {
  const scene = new THREE.Scene();
  const camera = new THREE.PerspectiveCamera(72, 1920 / 1080, 0.08, 1500);
  const sun = setupEnv1(scene);
  const arena = buildArena1(scene);
  const rnd = mulberry(5);

  if (name === 'aerial') {
    lookCamera(camera, V(-150, 210, -235), V(0, 10, 0), 50);
    focusShadow(sun, toV(V(0, 0, 0)), 220);
  } else if (name === 'top') {
    lookCamera(camera, V(0.01, 420, 0), V(0, 0, 0), 45);
    focusShadow(sun, toV(V(0, 0, 0)), 220);
  } else if (name === 'menu') {
    const a = 40 * Math.PI / 180;
    const pos = new THREE.Vector3(0, 0, -125).applyQuaternion(uEuler(0, 40, 0)).add(V(0, 62, 0));
    lookCamera(camera, pos, V(0, 38, 0), 60);
    focusShadow(sun, toV(V(0, 20, 0)), 200);
    scene.userData.draw = () => drawMenu1(ui, { name: 'Sabin', kit: 0 });
  } else if (name === 'swing') {
    // Twin Anchor flying down a street between towers, two anchors in the facades
    const P = V(28, 26, -40), yaw = 0, speed = 36;
    const me = buildCharacter1(0, 0); scene.add(me.root); place(me, P, yaw);
    const pose = basePose({ mode: 'air', flight: true, kit: 0, vy: -4 });
    applyPose(me, pose, [24, -10]);
    const aL = raycastU(arena, V(P.x, P.y + 1, P.z), V(-0.7, 0.55, 0.8)), aR = raycastU(arena, V(P.x, P.y + 1, P.z), V(0.7, 0.6, 0.9));
    if (aL) rope(scene, worldOf(me.gearL), aL.pointThree, rgb(0.25, 0.27, 0.3), 0.035);
    if (aR) rope(scene, worldOf(me.gearR), aR.pointThree, rgb(0.25, 0.27, 0.3), 0.035);
    const cam = rigCamera(camera, V(P.x, P.y + 1.65, P.z), yaw + 4, 8, 5.9, 72 + 25 * 0.6);
    // speed trail behind the body + gas puffs
    const trail = []; for (let i = 0; i < 12; i++) trail.push(toV(V(P.x - i * 0.05, P.y + 1.2 + i * 0.12, P.z - i * 1.1)));
    ribbon(scene, camera, trail, rgb(0.6, 0.9, 0.88), 0.5, 0.45);
    for (let i = 0; i < 10; i++) sprite(scene, TEX.soft, toV(V(P.x + (i % 2 ? 0.3 : -0.3) + (rnd() - 0.5) * 0.5, P.y + 0.95 + rnd() * 0.4, P.z - 0.4 - i * 0.35)), 0.4 + i * 0.08, rgb(0.95, 0.97, 1), 0.5 * (1 - i / 10));
    // an enemy web slinger swinging ahead
    const E = V(22, 33, -6);
    const en = buildCharacter1(1, 1); scene.add(en.root); place(en, E, 160);
    applyPose(en, basePose({ mode: 'air', kit: 1, vy: 3 }), [10, 15]);
    const wA = raycastU(arena, V(E.x, E.y + 1.5, E.z), V(-0.4, 1, 0.2));
    if (wA) { rope(scene, worldOf(en.handR), wA.pointThree, rgb(0.96, 0.97, 1), 0.05); aimArm(en.shR, en.elR, wA.pointThree); }
    focusShadow(sun, toV(P), 60);
    scene.updateMatrixWorld(true);
    const tag = project(camera, worldOf(en.head).add(new THREE.Vector3(0, 0.55, 0)));
    scene.userData.draw = () => drawHud1(ui, { kit: 0, hp: 82, ghost: 82, res: 0.64, speed, mult: 1 + Math.min(2, (speed - 8) / 22), kills: 4, deaths: 2, lead: '선두 Mina (6)',
      feed: ['<color=#2EC4B6>Sabin</color>  ─회전베기→  <color=#FFBF1F>BOT-2</color>', '<color=#E8344E>Mina</color>  ─거미줄→  <color=#7B5CFF>Jun</color>'],
      tags: [{ x: tag.x, y: tag.y, name: 'Mina', color: [0.91, 0.2, 0.31, 1], hp: 0.7 }], hint: false });
  } else if (name === 'combat') {
    // Rocket Breaker overhead hammer connecting on a web slinger in the street
    const P = V(56, 0.05, 30), yaw = 20;
    const me = buildCharacter1(2, 2); scene.add(me.root); place(me, P, yaw);
    const [w, s] = attackPoses('HammerOver', basePose({ mode: 'idle' }));
    applyPose(me, lerpPose(w, s, 0.92), [12, 0]);
    const fwd = new THREE.Vector3(0, 0, 1).applyQuaternion(uEuler(0, yaw, 0));
    const E = P.clone().add(fwd.clone().multiplyScalar(2.3));
    const en = buildCharacter1(1, 1); scene.add(en.root); place(en, V(E.x, 0.25, E.z), yaw + 180);
    const flinch = basePose({ mode: 'air', kit: 1, vy: 6 }); flinch.Pitch -= 28; flinch.ShL[2] -= 30; flinch.ShR[2] += 30;
    applyPose(en, flinch, [-22, 6]);
    en.root.traverse(o => { if (o.isMesh) { o.material = o.material.clone(); o.material.emissive = new THREE.Color(0.9, 0.9, 0.9); } });
    const hitP = toV(V(E.x - fwd.x * 0.35, 1.25, E.z - fwd.z * 0.35));
    const camYaw = yaw + 28;
    rigCamera(camera, V(P.x, P.y + 1.65, P.z), camYaw, 6, 4.4, 74);
    hitBurst(scene, camera, hitP, toV(V(fwd.x, 0.6, fwd.z)), hex(PLAYER_COLORS[1]), 1.8, rnd);
    scene.updateMatrixWorld(true);
    // re-emit with the final camera for correct spark orientation
    const num = project(camera, hitP.clone().add(new THREE.Vector3(0, 0.9, 0)));
    const tag = project(camera, worldOf(en.head).add(new THREE.Vector3(0, 0.55, 0)));
    focusShadow(sun, toV(P), 30);
    scene.userData.draw = () => drawHud1(ui, { kit: 2, hp: 64, ghost: 71, res: 0.9, speed: 3, kills: 7, deaths: 3, lead: '선두 Sabin (7)', combo: 3, hitMarker: 'hit',
      numbers: [{ x: num.x, y: num.y, v: 23, big: true, color: [1, 0.8, 0.2, 1] }], cdSpecial: 0.4,
      feed: ['<color=#FFBF1F>Sabin</color>  ─내려찍기→  <color=#4CD964>BOT-1</color>'],
      tags: [{ x: tag.x, y: tag.y, name: 'Mina', color: [0.91, 0.2, 0.31, 1], hp: 0.31 }] });
  } else if (name === 'lineup') {
    const base = V(0, 48.7, -17);
    for (let i = 0; i < 3; i++) {
      const c = buildCharacter1(i, i === 0 ? 0 : i === 1 ? 1 : 2); scene.add(c.root);
      place(c, V(base.x + (i - 1) * 1.6, base.y, base.z), 180);
      applyPose(c, basePose({ mode: 'idle' }), [0, 0]);
    }
    lookCamera(camera, V(0, 50.1, -22.2), V(0, 49.7, -17), 38);
    focusShadow(sun, toV(base), 20);
  }
  return { scene, camera };
}

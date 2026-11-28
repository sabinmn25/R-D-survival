import { THREE } from './u.js';
import { makeRenderer } from './env.js';

const params = new URLSearchParams(location.search);
const sceneName = params.get('scene') || 'aerial';
const ver = params.get('v') || '1';
const renderer = makeRenderer(document.getElementById('gl'));
const ui = document.getElementById('ui').getContext('2d');

async function run() {
  await document.fonts.load('bold 20px NanumGothic');
  await document.fonts.load('20px NanumGothic');
  const mod = ver === '2' ? await import('./scenes2.js') : await import('./scenes1.js');
  const { scene, camera } = mod.build(sceneName, ui);
  scene.traverse(o => { if (o.userData.isSky) { o.position.copy(camera.position); if (o.userData.offset) o.position.add(o.userData.offset); } });
  scene.updateMatrixWorld(true);
  renderer.render(scene, camera);
  if (scene.userData.draw) scene.userData.draw();
  window.__done = true;
}
run().catch(e => { window.__error = String(e && e.stack || e); console.error(e); });

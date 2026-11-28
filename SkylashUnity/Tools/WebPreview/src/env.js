import { THREE, rgb, uEuler, toQ, toV, V } from './u.js';

export function makeRenderer(canvas) {
  const r = new THREE.WebGLRenderer({ canvas, antialias: true, preserveDrawingBuffer: true });
  r.setPixelRatio(1); r.setSize(1920, 1080, false);
  r.outputColorSpace = THREE.SRGBColorSpace;
  r.toneMapping = THREE.NoToneMapping;
  r.shadowMap.enabled = true; r.shadowMap.type = THREE.PCFSoftShadowMap;
  return r;
}

/** sky dome approximating Unity's procedural skybox */
export function makeSky(scene, o) {
  const mat = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false, fog: false,
    uniforms: { zen: { value: o.zenith }, hor: { value: o.horizon }, gnd: { value: o.ground }, sunDir: { value: o.sunDir }, sunCol: { value: o.sunColor }, sunSize: { value: o.sunSize || 0.9985 }, glow: { value: o.glow || 0.35 } },
    vertexShader: `varying vec3 vDir; void main(){ vDir = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }`,
    fragmentShader: `uniform vec3 zen, hor, gnd, sunDir, sunCol; uniform float sunSize, glow; varying vec3 vDir;
      void main(){ vec3 d = normalize(vDir); float h = d.y;
        vec3 c = h > 0.0 ? mix(hor, zen, pow(clamp(h,0.0,1.0), 0.55)) : mix(hor, gnd, clamp(-h*4.0,0.0,1.0));
        float s = max(dot(d, normalize(sunDir)), 0.0);
        c += sunCol * (pow(s, 8.0) * glow + pow(s, 64.0) * 0.6);
        if (s > sunSize) c = mix(c, vec3(1.0,0.97,0.9) * 2.0, 0.9);
        gl_FragColor = vec4(c, 1.0);
        #include <colorspace_fragment>
      }`,
  });
  const m = new THREE.Mesh(new THREE.SphereGeometry(1400, 48, 24), mat);
  m.frustumCulled = false; m.renderOrder = -10; m.userData.isSky = true;
  scene.add(m);
  return m;
}

/** sun from a Unity Euler rotation; light points along its forward */
export function makeSun(scene, euler, color, intensity) {
  const q = uEuler(euler[0], euler[1], euler[2]);
  const fwd = new THREE.Vector3(0, 0, 1).applyQuaternion(q); // Unity space
  const dirThree = toV(fwd).normalize();
  const light = new THREE.DirectionalLight(color, intensity * Math.PI);
  light.castShadow = true;
  light.shadow.mapSize.set(4096, 4096);
  light.shadow.bias = -0.0004; light.shadow.normalBias = 0.04;
  scene.add(light); scene.add(light.target);
  light.userData.dir = dirThree;
  return light;
}
export function focusShadow(light, centerThree, size) {
  const d = light.userData.dir;
  light.position.copy(centerThree).addScaledVector(d, -300);
  light.target.position.copy(centerThree);
  const c = light.shadow.camera; c.left = -size; c.right = size; c.top = size; c.bottom = -size; c.near = 1; c.far = 700; c.updateProjectionMatrix();
}

/** Unity CameraRig follow placement */
export function rigCamera(cam, pivotU, yaw, pitch, dist, fov, shoulder = 0.6) {
  const q = uEuler(pitch, yaw, 0);
  const off = new THREE.Vector3(shoulder, 0.15, -dist).applyQuaternion(q);
  const p = pivotU.clone().add(off);
  cam.position.copy(toV(p)); cam.quaternion.copy(toQ(q)); cam.fov = fov; cam.updateProjectionMatrix(); cam.updateMatrixWorld(true);
  return { pos: p, q };
}
export function lookCamera(cam, posU, targetU, fov) {
  cam.position.copy(toV(posU)); cam.lookAt(toV(targetU)); cam.fov = fov; cam.updateProjectionMatrix(); cam.updateMatrixWorld(true);
}

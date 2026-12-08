// Studio AR navigator: scan the wall QR code, align the studio model, follow 3D arrows.
// Room frame "L": metres, Y up. Studio OBJ (cm, Z up) maps as (x, y, z)cm -> (x/100, z/100, -y/100).
import * as THREE from 'three';
import { OBJLoader } from './lib/OBJLoader.js';

// ---------- Studio geometry (from studio.obj) ----------
// Interior: x -3.90..-0.10, z -5.40..-0.10, floor y = 0, walls 2.5 m high.
const WALLS = {
  // leftCorner = floor point of the inner face at the left end when you FACE the wall.
  door:      { name: 'Door wall',               left: [-3.90, 0, -5.40], right: [ 1, 0, 0], normal: [ 0, 0,  1], length: 3.80 },
  oppDoor:   { name: 'Wall facing the door',    left: [-0.10, 0, -0.10], right: [-1, 0, 0], normal: [ 0, 0, -1], length: 3.80 },
  window:    { name: 'Window wall',             left: [-0.10, 0, -5.40], right: [ 0, 0, 1], normal: [-1, 0,  0], length: 5.30 },
  oppWindow: { name: 'Wall facing the window',  left: [-3.90, 0, -0.10], right: [ 0, 0,-1], normal: [ 1, 0,  0], length: 5.30 },
};

const DESTS = [
  { id: 'door', name: 'Door', aliases: ['door', 'exit', 'out', 'porte', 'sortie', 'باب', 'الباب'],
    floor: [-0.60, 0, -4.85], label: [-0.60, 2.25, -5.30],
    panel: { center: [-0.60, 1.00, -5.39], w: 1.0, h: 2.0, rotY: 0 } },
  { id: 'window', name: 'Window', aliases: ['window', 'fenetre', 'fenêtre', 'نافذة', 'الشباك', 'شباك'],
    floor: [-0.55, 0, -2.75], label: [-0.12, 1.65, -2.75],
    panel: { center: [-0.105, 1.25, -2.75], w: 0.30, h: 0.30, rotY: -Math.PI / 2 } },
];

// Default: QR stuck in the centre of the window (window wall, 2.65 m from the door-wall corner, centre 1.25 m high).
const DEFAULTS = { qrWall: 'window', qrAlong: 2.65, qrHeight: 1.25, qrSize: 0.15 };
const SAMPLES_NEEDED = 6;

// ---------- Config (localStorage + URL params) ----------
function loadConfig() {
  let c = { ...DEFAULTS };
  try { Object.assign(c, JSON.parse(localStorage.getItem('qrConfig') || '{}')); } catch {}
  const q = new URLSearchParams(location.search);
  for (const k of Object.keys(DEFAULTS)) if (q.has(k)) c[k] = k === 'qrWall' ? q.get(k) : parseFloat(q.get(k));
  if (!WALLS[c.qrWall]) c.qrWall = DEFAULTS.qrWall;
  return c;
}
let cfg = loadConfig();
const $ = (id) => document.getElementById(id);
function fillForm() { for (const k of Object.keys(DEFAULTS)) $(k).value = cfg[k]; }
function readForm() {
  cfg = { qrWall: $('qrWall').value, qrAlong: parseFloat($('qrAlong').value), qrHeight: parseFloat($('qrHeight').value), qrSize: parseFloat($('qrSize').value) };
  for (const k of Object.keys(DEFAULTS)) if (k !== 'qrWall' && !(cfg[k] > 0)) cfg[k] = DEFAULTS[k];
  localStorage.setItem('qrConfig', JSON.stringify(cfg));
}
fillForm();
for (const k of Object.keys(DEFAULTS)) $(k).addEventListener('change', readForm);
$('resetBtn').onclick = () => { cfg = { ...DEFAULTS }; localStorage.removeItem('qrConfig'); fillForm(); };

$('destList').innerHTML = DESTS.map((d) => `<option value="${d.name}">`).join('');
function matchDest(text) {
  const t = (text || '').trim().toLowerCase();
  if (!t) return null;
  return DESTS.find((d) => d.aliases.some((a) => a.startsWith(t) || t.includes(a))) || null;
}

const v3 = (a) => new THREE.Vector3(a[0], a[1], a[2]);

// Pose of the QR centre in the room frame: columns (right, up, normal-into-room).
function qrInRoom() {
  const w = WALLS[cfg.qrWall];
  const right = v3(w.right), up = new THREE.Vector3(0, 1, 0), n = v3(w.normal);
  const p = v3(w.left).addScaledVector(right, cfg.qrAlong).addScaledVector(up, cfg.qrHeight).addScaledVector(n, 0.002);
  return new THREE.Matrix4().makeBasis(right, up, n).setPosition(p);
}

// ---------- three.js scene ----------
const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true });
renderer.setPixelRatio(window.devicePixelRatio);
renderer.setSize(window.innerWidth, window.innerHeight);
renderer.xr.enabled = true;
renderer.domElement.style.display = 'none';
document.body.appendChild(renderer.domElement);
const gl = renderer.getContext();

const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(70, window.innerWidth / window.innerHeight, 0.01, 50);
scene.add(new THREE.HemisphereLight(0xffffff, 0x445566, 2.2));
const sun = new THREE.DirectionalLight(0xffffff, 1.5); sun.position.set(1, 3, 2); scene.add(sun);

const room = new THREE.Group();
room.matrixAutoUpdate = false;
room.visible = false;
scene.add(room);

// Ghost of the studio model (edges only) to check the alignment.
const ghost = new THREE.Group();
ghost.rotation.x = -Math.PI / 2;
ghost.scale.setScalar(0.01);
room.add(ghost);
new OBJLoader().load('studio.obj', (obj) => {
  obj.traverse((m) => {
    if (!m.isMesh) return;
    const edges = new THREE.EdgesGeometry(m.geometry, 30);
    ghost.add(new THREE.LineSegments(edges, new THREE.LineBasicMaterial({ color: 0x00e5ff, transparent: true, opacity: 0.45 })));
  });
});

// QR marker (outline where the app thinks the printed QR is).
const qrMarker = new THREE.LineSegments(
  new THREE.EdgesGeometry(new THREE.PlaneGeometry(1, 1)),
  new THREE.LineBasicMaterial({ color: 0x2ee59d }));
room.add(qrMarker);

// Chevron arrows on the floor (point toward -Z by default).
function chevronGeometry() {
  const s = new THREE.Shape();
  s.moveTo(0, 0.16); s.lineTo(0.16, -0.02); s.lineTo(0.10, -0.08); s.lineTo(0, 0.03);
  s.lineTo(-0.10, -0.08); s.lineTo(-0.16, -0.02); s.closePath();
  const g = new THREE.ExtrudeGeometry(s, { depth: 0.015, bevelEnabled: false });
  g.rotateX(-Math.PI / 2);
  return g;
}
const chevGeo = chevronGeometry();
const chevrons = [];
for (let i = 0; i < 40; i++) {
  const m = new THREE.Mesh(chevGeo, new THREE.MeshStandardMaterial({ color: 0x00c2ff, emissive: 0x0077aa, transparent: true, opacity: 0.95 }));
  m.visible = false; room.add(m); chevrons.push(m);
}

// Floating 3D arrow in front of the user (points toward -Z by default).
const compass = new THREE.Group();
{
  const mat = new THREE.MeshStandardMaterial({ color: 0xffb300, emissive: 0x884400 });
  const shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.018, 0.018, 0.16, 16), mat);
  shaft.rotation.x = Math.PI / 2; shaft.position.z = 0.06;
  const head = new THREE.Mesh(new THREE.ConeGeometry(0.045, 0.09, 20), mat);
  head.rotation.x = -Math.PI / 2; head.position.z = -0.06;
  compass.add(shaft, head);
}
compass.visible = false;
scene.add(compass);

// Destination visuals.
function textSprite(text) {
  const c = document.createElement('canvas'); c.width = 512; c.height = 128;
  const x = c.getContext('2d');
  x.fillStyle = 'rgba(0,0,0,0.6)'; x.beginPath(); x.roundRect(4, 4, 504, 120, 30); x.fill();
  x.fillStyle = '#fff'; x.font = 'bold 72px system-ui, sans-serif'; x.textAlign = 'center'; x.textBaseline = 'middle';
  x.fillText(text, 256, 68);
  const sp = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), depthTest: false }));
  sp.scale.set(0.6, 0.15, 1);
  return sp;
}
for (const d of DESTS) {
  const g = new THREE.Group(); g.visible = false;
  const p = d.panel;
  const panel = new THREE.Mesh(new THREE.PlaneGeometry(p.w, p.h),
    new THREE.MeshBasicMaterial({ color: 0x2ee59d, transparent: true, opacity: 0.28, side: THREE.DoubleSide, depthWrite: false }));
  panel.position.copy(v3(p.center)); panel.rotation.y = p.rotY;
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.22, 0.30, 48),
    new THREE.MeshBasicMaterial({ color: 0x2ee59d, transparent: true, opacity: 0.8, side: THREE.DoubleSide }));
  ring.rotation.x = -Math.PI / 2; ring.position.copy(v3(d.floor)).setY(0.01);
  const pin = new THREE.Mesh(new THREE.ConeGeometry(0.09, 0.22, 24), new THREE.MeshStandardMaterial({ color: 0x2ee59d, emissive: 0x116644 }));
  pin.rotation.x = Math.PI; pin.position.copy(v3(d.floor)).setY(0.9);
  const label = textSprite(d.name); label.position.copy(v3(d.label));
  g.add(panel, ring, pin, label);
  g.userData = { pin };
  room.add(g); d.group = g;
}

// Reticle for the manual "tap the QR" fallback.
const reticle = new THREE.Mesh(new THREE.RingGeometry(0.03, 0.045, 32).rotateX(-Math.PI / 2),
  new THREE.MeshBasicMaterial({ color: 0xffffff }));
reticle.matrixAutoUpdate = false; reticle.visible = false; scene.add(reticle);

// ---------- QR detection from the AR camera image ----------
const MAX_SIDE = 720;
let blit = null;
function setupBlit() {
  const vs = `#version 300 es
in vec2 p; out vec2 uv; void main(){ uv = p * 0.5 + 0.5; gl_Position = vec4(p, 0.0, 1.0); }`;
  const fs = `#version 300 es
precision mediump float; in vec2 uv; uniform sampler2D t; out vec4 o; void main(){ o = texture(t, uv); }`;
  const sh = (type, src) => { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); return s; };
  const prog = gl.createProgram();
  gl.attachShader(prog, sh(gl.VERTEX_SHADER, vs)); gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, fs));
  gl.bindAttribLocation(prog, 0, 'p'); gl.linkProgram(prog);
  const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
  const buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf);
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
  gl.bindVertexArray(null);
  blit = { prog, vao, loc: gl.getUniformLocation(prog, 't'), fbo: gl.createFramebuffer(), tex: gl.createTexture(), w: 0, h: 0, px: null, flipped: null };
}

function readCameraPixels(view) {
  const binding = renderer.xr.getBinding();
  if (!binding || !view.camera) return null;
  const camTex = binding.getCameraImage(view.camera);
  if (!camTex) return null;
  if (!blit) setupBlit();
  const s = Math.min(1, MAX_SIDE / Math.max(view.camera.width, view.camera.height));
  const w = Math.round(view.camera.width * s), h = Math.round(view.camera.height * s);
  if (w !== blit.w || h !== blit.h) {
    blit.w = w; blit.h = h;
    gl.bindTexture(gl.TEXTURE_2D, blit.tex);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, w, h, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
    gl.bindFramebuffer(gl.FRAMEBUFFER, blit.fbo);
    gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, blit.tex, 0);
    blit.px = new Uint8ClampedArray(w * h * 4);
    blit.flipped = new Uint8ClampedArray(w * h * 4);
  }
  gl.bindFramebuffer(gl.FRAMEBUFFER, blit.fbo);
  gl.viewport(0, 0, w, h);
  gl.disable(gl.DEPTH_TEST); gl.disable(gl.BLEND); gl.disable(gl.CULL_FACE); gl.disable(gl.SCISSOR_TEST);
  gl.colorMask(true, true, true, true);
  gl.useProgram(blit.prog); gl.bindVertexArray(blit.vao);
  gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, camTex); gl.uniform1i(blit.loc, 0);
  gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4);
  gl.readPixels(0, 0, w, h, gl.RGBA, gl.UNSIGNED_BYTE, blit.px);
  gl.bindVertexArray(null);
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  renderer.resetState();
  return blit;
}

let rawFirst = false; // learned: is the raw readback already top-down?
function detectQR(view) {
  const b = readCameraPixels(view);
  if (!b) return null;
  const { w, h, px, flipped } = b;
  const row = w * 4;
  for (let y = 0; y < h; y++) flipped.set(px.subarray((h - 1 - y) * row, (h - y) * row), y * row);
  const tries = rawFirst ? [px, flipped] : [flipped, px];
  for (const data of tries) {
    const r = jsQR(data, w, h, { inversionAttempts: 'dontInvert' });
    if (r) { rawFirst = data === px; return { r, w, h }; }
  }
  return null;
}

// Solve the 3x3 homography (h33 = 1) mapping 4 src points to 4 dst points.
function homography(src, dst) {
  const A = [], B = [];
  for (let i = 0; i < 4; i++) {
    const [X, Y] = src[i], [u, v] = dst[i];
    A.push([X, Y, 1, 0, 0, 0, -u * X, -u * Y]); B.push(u);
    A.push([0, 0, 0, X, Y, 1, -v * X, -v * Y]); B.push(v);
  }
  for (let c = 0; c < 8; c++) {
    let p = c;
    for (let r = c + 1; r < 8; r++) if (Math.abs(A[r][c]) > Math.abs(A[p][c])) p = r;
    [A[c], A[p]] = [A[p], A[c]]; [B[c], B[p]] = [B[p], B[c]];
    if (Math.abs(A[c][c]) < 1e-12) return null;
    for (let r = 0; r < 8; r++) {
      if (r === c) continue;
      const f = A[r][c] / A[c][c];
      for (let k = c; k < 8; k++) A[r][k] -= f * A[c][k];
      B[r] -= f * B[c];
    }
  }
  return B.map((b, i) => b / A[i][i]);
}

// QR pose in the camera (view) space from its 4 corners.
function qrPoseInView(loc, w, h, P, size) {
  const toRay = (pt) => {
    const nx = 2 * pt.x / w - 1, ny = 1 - 2 * pt.y / h; // image is top-down
    return [(nx + P[8]) / P[0], (ny + P[9]) / P[5]];   // x/-z, y/-z
  };
  const s = size / 2;
  const src = [[-s, s], [s, s], [s, -s], [-s, -s]];
  const dst = [loc.topLeftCorner, loc.topRightCorner, loc.bottomRightCorner, loc.bottomLeftCorner].map(toRay);
  const H = homography(src, dst);
  if (!H) return null;
  // Camera looks down -Z: (a, b, -1) ~ [r1 r2 t](X, Y, 1)  =>  flip the 3rd row of H.
  const m1 = new THREE.Vector3(H[0], H[3], -H[6]);
  const m2 = new THREE.Vector3(H[1], H[4], -H[7]);
  const m3 = new THREE.Vector3(H[2], H[5], -1);
  let lam = 2 / (m1.length() + m2.length());
  if (m3.z * lam > 0) lam = -lam;
  const t = m3.clone().multiplyScalar(lam);
  const r1 = m1.clone().multiplyScalar(lam).normalize();
  const r2 = m2.clone().multiplyScalar(lam);
  r2.addScaledVector(r1, -r1.dot(r2)).normalize();
  const r3 = new THREE.Vector3().crossVectors(r1, r2);
  if (r3.dot(t) > 0) return null; // QR must face the camera
  return new THREE.Matrix4().makeBasis(r1, r2, r3).setPosition(t);
}

// ---------- Alignment ----------
let samples = [];
let aligned = false;
const UP = new THREE.Vector3(0, 1, 0);

function addSample(pos, normal) {
  const n = normal.clone().setY(0);
  if (n.length() < 0.6) return false; // the QR should be on a vertical wall
  n.normalize();
  if (samples.length) {
    const mp = samples.reduce((a, s) => a.add(s.p), new THREE.Vector3()).divideScalar(samples.length);
    if (mp.distanceTo(pos) > 0.15) samples = [];
  }
  samples.push({ p: pos.clone(), n });
  return true;
}

function alignFromSamples() {
  const p = new THREE.Vector3(), n = new THREE.Vector3();
  for (const s of samples) { p.add(s.p); n.add(s.n); }
  p.divideScalar(samples.length); n.normalize();
  applyAlignment(p, n);
}

function applyAlignment(p, n) {
  const right = new THREE.Vector3().crossVectors(UP, n).normalize();
  const worldQR = new THREE.Matrix4().makeBasis(right, UP, n).setPosition(p);
  const roomQR = qrInRoom();
  room.matrix.multiplyMatrices(worldQR, roomQR.clone().invert());
  room.matrixWorldNeedsUpdate = true;
  qrMarker.matrixAutoUpdate = false;
  qrMarker.matrix.copy(roomQR).multiply(new THREE.Matrix4().makeScale(cfg.qrSize, cfg.qrSize, 1));
  room.visible = true;
  aligned = true;
  $('frame').style.display = 'none';
  $('tapHint').style.display = 'none';
  reticle.visible = false;
  if (navigator.vibrate) navigator.vibrate(80);
  setStatus('Room found ✓', 'Where do you want to go?');
  setDest(null);
}

function resetAlignment() {
  samples = []; aligned = false; room.visible = false; setDest(null);
  $('frame').style.display = ''; $('frame').classList.remove('found');
  $('dist').style.display = 'none';
  setStatus('Point the camera at the QR code', scanHint());
}

// ---------- Navigation ----------
let dest = null;
function setDest(d) {
  dest = d;
  for (const x of DESTS) x.group.visible = x === d;
  $('destPanel').style.display = d || !aligned ? 'none' : 'block';
  $('changeBtn').style.display = d ? '' : 'none';
  if (!d) { for (const c of chevrons) c.visible = false; compass.visible = false; $('dist').style.display = 'none'; }
}
$('destButtons').innerHTML = DESTS.map((d) => `<button data-id="${d.id}">${d.name}</button>`).join('');
$('destButtons').onclick = (e) => { const d = DESTS.find((x) => x.id === e.target.dataset.id); if (d) setDest(d); };
$('searchBtn').onclick = () => {
  const d = matchDest($('destAR').value);
  if (d) setDest(d); else $('searchMsg').textContent = `No place called “${$('destAR').value}”. Try: ${DESTS.map((x) => x.name).join(', ')}.`;
};
$('destAR').addEventListener('keydown', (e) => { if (e.key === 'Enter') $('searchBtn').click(); });
$('changeBtn').onclick = () => setDest(null);

const tmpInv = new THREE.Matrix4(), tmpV = new THREE.Vector3(), tmpQ = new THREE.Quaternion();
function updateNavigation(t, camPos, camQuat) {
  tmpInv.copy(room.matrix).invert();
  const me = camPos.clone().applyMatrix4(tmpInv).setY(0);
  const target = v3(dest.floor);
  const d = target.clone().sub(me); d.y = 0;
  const dist = d.length();
  const dir = d.clone().normalize();
  const arrived = dist < 0.6;
  setStatus(arrived ? `You have arrived at the ${dest.name.toLowerCase()}` : `Follow the arrows to the ${dest.name.toLowerCase()}`, '');
  $('dist').style.display = 'block';
  $('dist').textContent = arrived ? '✓' : `${dist.toFixed(1)} m`;

  const spacing = 0.45, start = 0.5, flow = (t * 0.0007) % spacing;
  const yaw = Math.atan2(-dir.x, -dir.z);
  let i = 0;
  if (!arrived) {
    for (let s = start + flow; s < dist - 0.15 && i < chevrons.length; s += spacing, i++) {
      const c = chevrons[i];
      c.visible = true;
      c.position.copy(me).addScaledVector(dir, s).setY(0.02);
      c.rotation.set(0, yaw, 0);
      const fadeIn = Math.min(1, (s - start) / 0.4), fadeOut = Math.min(1, (dist - s) / 0.4);
      c.material.opacity = 0.95 * Math.max(0, Math.min(fadeIn, fadeOut));
    }
  }
  for (; i < chevrons.length; i++) chevrons[i].visible = false;

  dest.group.userData.pin.position.y = 0.85 + 0.08 * Math.sin(t * 0.004);

  // Floating arrow 0.7 m ahead of the phone, a bit below eye level, pointing at the target.
  compass.visible = !arrived;
  if (!arrived) {
    const fwd = new THREE.Vector3(0, 0, -1).applyQuaternion(camQuat).setY(0);
    if (fwd.lengthSq() < 1e-4) fwd.set(0, 0, -1);
    fwd.normalize();
    compass.position.copy(camPos).addScaledVector(fwd, 0.7).add(tmpV.set(0, -0.25, 0));
    const targetWorld = target.clone().applyMatrix4(room.matrix);
    const toT = targetWorld.sub(compass.position).setY(0).normalize();
    compass.quaternion.setFromUnitVectors(new THREE.Vector3(0, 0, -1), toT);
  }
}

// ---------- AR session ----------
const overlay = $('overlay');
function setStatus(a, b) { $('status').textContent = a; if (b !== undefined) $('sub').textContent = b; }
let cameraAccess = false, hitSource = null, lastHit = null, frameNo = 0;
function scanHint() {
  return cameraAccess
    ? 'Hold the phone 0.5–1.5 m away, facing the QR straight on.'
    : (hitSource ? 'Aim the white dot at the centre of the QR and tap the screen.' : 'This phone cannot read the camera in AR.');
}

async function checkSupport() {
  if (!window.isSecureContext) return 'This page must be opened over https.';
  if (!navigator.xr) return 'WebXR is not available. Use Chrome on an Android phone with Google Play Services for AR.';
  try { if (!(await navigator.xr.isSessionSupported('immersive-ar'))) return 'AR is not supported on this device/browser.'; }
  catch { return 'AR support check failed.'; }
  return '';
}
checkSupport().then((err) => { if (err) { $('support').textContent = err; $('startBtn').disabled = true; $('startBtn').style.opacity = 0.5; } });

for (const el of [$('topbar'), $('bottombar'), $('destPanel')]) el.addEventListener('beforexrselect', (e) => e.preventDefault());

$('startBtn').onclick = async () => {
  readForm();
  let session;
  try {
    session = await navigator.xr.requestSession('immersive-ar', {
      optionalFeatures: ['camera-access', 'hit-test', 'dom-overlay', 'local-floor'],
      domOverlay: { root: overlay },
    });
  } catch (e) { $('support').textContent = 'Could not start AR: ' + e.message; return; }
  cameraAccess = !session.enabledFeatures || session.enabledFeatures.includes('camera-access');
  overlay.classList.add('on');
  renderer.xr.setReferenceSpaceType('local');
  await renderer.xr.setSession(session);
  try {
    const viewer = await session.requestReferenceSpace('viewer');
    hitSource = await session.requestHitTestSource({ space: viewer });
  } catch { hitSource = null; }
  if (!cameraAccess && hitSource) $('tapHint').style.display = 'block';
  resetAlignment();
  session.addEventListener('select', () => {
    if (aligned || !lastHit) return;
    const m = new THREE.Matrix4().fromArray(lastHit.transform.matrix);
    const p = new THREE.Vector3().setFromMatrixPosition(m);
    const n = new THREE.Vector3().setFromMatrixColumn(m, 1);
    if (Math.abs(n.y) > 0.5) { setStatus('That looks like the floor or a table', 'Aim at the QR on the wall and tap again.'); return; }
    applyAlignment(p, n.setY(0).normalize());
  });
  session.addEventListener('end', () => {
    overlay.classList.remove('on'); hitSource = null; resetAlignment();
  });
};
$('rescanBtn').onclick = () => resetAlignment();
$('exitBtn').onclick = () => renderer.xr.getSession()?.end();
$('ghostBtn').onclick = () => { ghost.visible = !ghost.visible; };

renderer.setAnimationLoop((t, frame) => {
  if (!frame) return;
  const refSpace = renderer.xr.getReferenceSpace();
  const pose = frame.getViewerPose(refSpace);
  if (pose) {
    frameNo++;
    const view = pose.views[0];
    if (!aligned) {
      if (hitSource) {
        const hits = frame.getHitTestResults(hitSource);
        lastHit = hits.length ? hits[0].getPose(refSpace) : null;
        reticle.visible = !!lastHit && !cameraAccess;
        if (lastHit) reticle.matrix.fromArray(lastHit.transform.matrix);
      }
      if (cameraAccess && frameNo % 5 === 0) {
        try {
          const found = detectQR(view);
          if (found) {
            const M = qrPoseInView(found.r.location, found.w, found.h, view.projectionMatrix, cfg.qrSize);
            if (M) {
              const world = new THREE.Matrix4().fromArray(view.transform.matrix).multiply(M);
              const p = new THREE.Vector3().setFromMatrixPosition(world);
              const n = new THREE.Vector3().setFromMatrixColumn(world, 2);
              const camP = new THREE.Vector3().setFromMatrixPosition(new THREE.Matrix4().fromArray(view.transform.matrix));
              if (p.distanceTo(camP) < 3 && addSample(p, n)) {
                $('frame').classList.add('found');
                setStatus(`QR found, hold still… ${samples.length}/${SAMPLES_NEEDED}`, `Read: “${found.r.data.slice(0, 40)}”`);
                if (samples.length >= SAMPLES_NEEDED) alignFromSamples();
              }
            }
          }
        } catch (e) {
          cameraAccess = false; console.error(e);
          if (hitSource) $('tapHint').style.display = 'block';
          setStatus('Camera reading failed', scanHint());
        }
      }
    } else {
      const m = new THREE.Matrix4().fromArray(pose.transform.matrix);
      const camPos = new THREE.Vector3(), camQuat = new THREE.Quaternion();
      m.decompose(camPos, camQuat, tmpV);
      if (dest) updateNavigation(t, camPos, camQuat);
    }
  }
  renderer.render(scene, camera);
});

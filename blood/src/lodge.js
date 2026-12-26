import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';

export function makeLodge(seed = 1) {
  const rng = mulberry32((seed | 0) >>> 0 || 1);
  const R = () => rng();
  const RR = (a, b) => a + (b - a) * R();

  const textures = makeTextures(R, RR);
  const mats = {
    stone: new THREE.MeshStandardMaterial({ map: textures.stone, roughness: 0.95, metalness: 0.02, color: 0x9a9691 }),
    log: new THREE.MeshStandardMaterial({ map: textures.log, roughness: 0.92, metalness: 0.03, color: 0xffd4a5 }),
    trim: new THREE.MeshStandardMaterial({ map: textures.trim, roughness: 0.82, metalness: 0.04, color: 0x7a5a42 }),
    glass: new THREE.MeshStandardMaterial({ map: textures.window, emissive: new THREE.Color(0xff9d41), emissiveMap: textures.window, emissiveIntensity: 3.4, roughness: 0.18, metalness: 0.1, color: 0xffc988 }),
    snow: new THREE.MeshStandardMaterial({ map: textures.snow, roughness: 0.96, metalness: 0.0, color: 0xf4f8ff }),
    ice: new THREE.MeshStandardMaterial({ map: textures.ice, roughness: 0.12, metalness: 0.05, color: 0xd8efff, transparent: true, opacity: 0.78 }),
    lanternMetal: new THREE.MeshStandardMaterial({ color: 0x2a2420, roughness: 0.55, metalness: 0.75 }),
    lanternGlow: new THREE.MeshStandardMaterial({ color: 0xffe2a0, emissive: new THREE.Color(0xffc04a), emissiveIntensity: 3.2, roughness: 0.2, metalness: 0.0 })
  };

  const buckets = {};
  for (const k of Object.keys(mats)) buckets[k] = [];
  function add(matName, geo) {
    if (!geo) return;
    geo.computeVertexNormals();
    buckets[matName].push(geo);
  }
  function addGeo(matName, geo, matrix) {
    const g = geo.index ? geo.toNonIndexed() : geo.clone();
    if (matrix) g.applyMatrix4(matrix);
    add(matName, g);
  }
  function box(matName, w, h, d, px, py, pz, rx = 0, ry = 0, rz = 0, sx = 1, sy = 1, sz = 1) {
    const g = new THREE.BoxGeometry(w, h, d);
    const m = new THREE.Matrix4().compose(
      new THREE.Vector3(px, py, pz),
      new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)),
      new THREE.Vector3(sx, sy, sz)
    );
    addGeo(matName, g, m);
  }
  function cyl(matName, rt, rb, h, seg, px, py, pz, rx = 0, ry = 0, rz = 0, sx = 1, sy = 1, sz = 1, open = false) {
    const g = new THREE.CylinderGeometry(rt, rb, h, seg, 1, open);
    const m = new THREE.Matrix4().compose(
      new THREE.Vector3(px, py, pz),
      new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)),
      new THREE.Vector3(sx, sy, sz)
    );
    addGeo(matName, g, m);
  }
  function sph(matName, r, ws, hs, px, py, pz, sx = 1, sy = 1, sz = 1) {
    const g = new THREE.SphereGeometry(r, ws, hs);
    const m = new THREE.Matrix4().compose(
      new THREE.Vector3(px, py, pz),
      new THREE.Quaternion(),
      new THREE.Vector3(sx, sy, sz)
    );
    addGeo(matName, g, m);
  }
  function cone(matName, r, h, seg, px, py, pz, rx = 0, ry = 0, rz = 0, sx = 1, sy = 1, sz = 1) {
    const g = new THREE.ConeGeometry(r, h, seg, 1);
    const m = new THREE.Matrix4().compose(
      new THREE.Vector3(px, py, pz),
      new THREE.Quaternion().setFromEuler(new THREE.Euler(rx, ry, rz)),
      new THREE.Vector3(sx, sy, sz)
    );
    addGeo(matName, g, m);
  }

  const W = 8;
  const D = 7;
  const eaveY = 3.8;
  const ridgeY = 6.8;
  const baseY = 0.45;
  const wallH = eaveY - baseY;
  const frontZ = -D / 2;
  const backZ = D / 2;
  const leftX = -W / 2;
  const rightX = W / 2;

  // Stone footing
  box('stone', W + 0.7, 0.45, D + 0.7, 0, 0.225, 0);
  box('stone', W + 0.9, 0.12, D + 0.9, 0, 0.45, 0);
  // Porch footing / steps base
  box('stone', 3.6, 0.28, 1.8, 0, 0.14, frontZ - 1.1);
  box('stone', 3.2, 0.14, 0.5, 0, 0.07, frontZ - 2.15);

  // Log walls (solid shell with stacked log texture)
  // front and back
  box('log', W, wallH, 0.38, 0, baseY + wallH / 2, frontZ + 0.19);
  box('log', W, wallH, 0.38, 0, baseY + wallH / 2, backZ - 0.19);
  // sides
  box('log', 0.38, wallH, D - 0.76, leftX + 0.19, baseY + wallH / 2, 0);
  box('log', 0.38, wallH, D - 0.76, rightX - 0.19, baseY + wallH / 2, 0);

  // Corner log crowns (interlocking butt ends)
  const cornerYs = [];
  for (let y = baseY + 0.2; y < eaveY - 0.1; y += 0.38) cornerYs.push(y);
  for (const y of cornerYs) {
    const r = 0.2;
    const len = 0.5;
    // front-left
    cyl('log', r, r * 1.02, len, 10, leftX + 0.2, y, frontZ + 0.2, Math.PI / 2, 0, 0);
    cyl('log', r, r * 1.02, len, 10, leftX + 0.2, y + 0.02, frontZ + 0.2, 0, 0, Math.PI / 2);
    // front-right
    cyl('log', r, r * 1.02, len, 10, rightX - 0.2, y, frontZ + 0.2, Math.PI / 2, 0, 0);
    cyl('log', r, r * 1.02, len, 10, rightX - 0.2, y + 0.02, frontZ + 0.2, 0, 0, Math.PI / 2);
    // back-left
    cyl('log', r, r * 1.02, len, 10, leftX + 0.2, y, backZ - 0.2, Math.PI / 2, 0, 0);
    cyl('log', r, r * 1.02, len, 10, leftX + 0.2, y + 0.02, backZ - 0.2, 0, 0, Math.PI / 2);
    // back-right
    cyl('log', r, r * 1.02, len, 10, rightX - 0.2, y, backZ - 0.2, Math.PI / 2, 0, 0);
    cyl('log', r, r * 1.02, len, 10, rightX - 0.2, y + 0.02, backZ - 0.2, 0, 0, Math.PI / 2);
  }

  // Gable walls (front and back) - triangle caps above eave
  function gableWall(zCenter, depth) {
    const shape = new THREE.Shape();
    shape.moveTo(-W / 2, eaveY);
    shape.lineTo(W / 2, eaveY);
    shape.lineTo(0, ridgeY);
    shape.closePath();
    const geo = new THREE.ExtrudeGeometry(shape, { depth, bevelEnabled: false });
    geo.translate(0, 0, -depth / 2);
    const m = new THREE.Matrix4().makeTranslation(0, 0, zCenter);
    addGeo('log', geo, m);
  }
  gableWall(frontZ + 0.19, 0.38);
  gableWall(backZ - 0.19, 0.38);

  // Gable trim beam at peak
  box('trim', 0.28, 3.2, 0.28, 0, eaveY + 1.35, frontZ + 0.05, 0, 0, 0);
  box('trim', 0.28, 3.2, 0.28, 0, eaveY + 1.35, backZ - 0.05, 0, 0, 0);
  // Eave fascia boards
  box('trim', W + 1.2, 0.22, 0.18, 0, eaveY + 0.05, frontZ - 0.12);
  box('trim', W + 1.2, 0.22, 0.18, 0, eaveY + 0.05, backZ + 0.12);
  box('trim', 0.18, 0.22, D + 1.0, leftX - 0.55, eaveY + 0.05, 0);
  box('trim', 0.18, 0.22, D + 1.0, rightX + 0.55, eaveY + 0.05, 0);

  // Roof structure
  const overhangX = 0.6;
  const overhangZ = 0.6;
  const halfSpan = W / 2 + overhangX;
  const rise = ridgeY - eaveY;
  const slopeLen = Math.sqrt(halfSpan * halfSpan + rise * rise);
  const roofAngle = Math.atan2(rise, halfSpan);
  const roofDepth = D + overhangZ * 2;
  const roofThick = 0.28;

  // Dark roof boards under snow
  box('trim', slopeLen, 0.12, roofDepth, halfSpan / 2, (ridgeY + eaveY) / 2 - 0.12, 0, 0, 0, -roofAngle);
  box('trim', slopeLen, 0.12, roofDepth, -halfSpan / 2, (ridgeY + eaveY) / 2 - 0.12, 0, 0, 0, roofAngle);

  // Main snow slabs on roof
  box('snow', slopeLen - 0.1, roofThick, roofDepth - 0.1, halfSpan / 2, (ridgeY + eaveY) / 2 + 0.08, 0, 0, 0, -roofAngle);
  box('snow', slopeLen - 0.1, roofThick, roofDepth - 0.1, -halfSpan / 2, (ridgeY + eaveY) / 2 + 0.08, 0, 0, 0, roofAngle);

  // Ridge snow cap
  box('snow', 0.9, 0.32, roofDepth + 0.05, 0, ridgeY + 0.18, 0, 0, 0, 0);
  sph('snow', 0.28, 8, 6, 0, ridgeY + 0.28, -2.8, 1.6, 0.7, 1.2);
  sph('snow', 0.28, 8, 6, 0, ridgeY + 0.28, 0, 1.8, 0.7, 1.4);
  sph('snow', 0.28, 8, 6, 0, ridgeY + 0.28, 2.8, 1.6, 0.7, 1.2);

  // Chunky snow pillows on roof slopes
  for (let side = -1; side <= 1; side += 2) {
    for (let i = 0; i < 18; i++) {
      const t = 0.15 + R() * 0.7;
      const z = (R() - 0.5) * (roofDepth - 1.2);
      const localX = (t - 0.5) * (slopeLen - 0.8);
      const baseX = side * halfSpan / 2;
      const baseY2 = (ridgeY + eaveY) / 2 + 0.22;
      const ang = side === 1 ? -roofAngle : roofAngle;
      const cosA = Math.cos(ang);
      const sinA = Math.sin(ang);
      const wx = baseX + localX * cosA;
      const wy = baseY2 + localX * sinA;
      const r = 0.28 + R() * 0.32;
      sph('snow', r, 7, 5, wx, wy, z, 1.4 + R() * 0.6, 0.55 + R() * 0.25, 1.2 + R() * 0.6);
    }
  }

  // Snow overhang lip at eaves (chunky)
  for (let side = -1; side <= 1; side += 2) {
    const ex = side * (halfSpan - 0.15);
    const ey = eaveY + 0.08;
    for (let i = 0; i < 10; i++) {
      const z = -roofDepth / 2 + 0.4 + i * ((roofDepth - 0.8) / 9);
      sph('snow', 0.18 + R() * 0.1, 6, 5, ex, ey, z, 1.6, 0.7, 1.1);
    }
  }

  // Icicles (uneven)
  function icicle(x, y, z, len, tiltX = 0, tiltZ = 0) {
    const r = 0.035 + R() * 0.035;
    cone('ice', r, len, 5, x, y - len / 2, z, Math.PI + tiltX, 0, tiltZ, 1, 1, 1);
  }
  for (let side = -1; side <= 1; side += 2) {
    const ex = side * (halfSpan - 0.05);
    for (let i = 0; i < 26; i++) {
      const z = -roofDepth / 2 + 0.2 + R() * (roofDepth - 0.4);
      const len = 0.18 + R() * 0.55 * (R() > 0.7 ? 1.6 : 1);
      icicle(ex + side * 0.05, eaveY - 0.02, z, len, (R() - 0.5) * 0.18, (R() - 0.5) * 0.18);
    }
  }
  // front and back eave icicles
  for (const zEdge of [frontZ - 0.12, backZ + 0.12]) {
    for (let i = 0; i < 16; i++) {
      const x = -W / 2 - 0.3 + R() * (W + 0.6);
      if (Math.abs(x) < 2.0 && zEdge < 0) continue; // leave porch area clearer
      const len = 0.15 + R() * 0.45;
      icicle(x, eaveY - 0.02, zEdge + (zEdge < 0 ? -0.02 : 0.02), len, (R() - 0.5) * 0.15, (R() - 0.5) * 0.15);
    }
  }

  // Chimney (stone) on right side
  const chimX = 2.4;
  const chimZ = 0.8;
  const chimW = 1.1;
  const chimD = 1.0;
  const chimBaseY = baseY;
  const chimTopY = ridgeY + 1.1;
  box('stone', chimW, chimTopY - chimBaseY, chimD, chimX, chimBaseY + (chimTopY - chimBaseY) / 2, chimZ);
  // chimney cap
  box('stone', chimW + 0.25, 0.18, chimD + 0.25, chimX, chimTopY + 0.09, chimZ);
  box('stone', chimW + 0.1, 0.12, chimD + 0.1, chimX, chimTopY - 0.15, chimZ);
  // chimney crown
  box('trim', chimW + 0.32, 0.08, chimD + 0.32, chimX, chimTopY + 0.22, chimZ);
  // flue dark opening
  box('trim', chimW - 0.35, 0.2, chimD - 0.35, chimX, chimTopY + 0.28, chimZ);
  // snow on chimney cap
  sph('snow', 0.42, 7, 5, chimX - 0.15, chimTopY + 0.36, chimZ - 0.1, 1.4, 0.45, 1.2);
  sph('snow', 0.32, 7, 5, chimX + 0.2, chimTopY + 0.34, chimZ + 0.15, 1.2, 0.45, 1.1);

  // Windows (double pane glowing gold) + frames + lintels
  function addWindow(cx, cy, cz, w, h, facingZ, rotY = 0) {
    const depth = 0.12;
    const frame = 0.1;
    const sillDepth = 0.22;
    // frame outer
    box('trim', w + frame * 2, h + frame * 2, depth, cx, cy, cz, 0, rotY, 0);
    // sill
    box('trim', w + frame * 2 + 0.1, 0.08, sillDepth, cx, cy - h / 2 - frame - 0.02, cz + (facingZ ? -0.02 : 0.02), 0, rotY, 0);
    // lintel
    box('trim', w + frame * 2 + 0.2, 0.16, sillDepth + 0.05, cx, cy + h / 2 + frame + 0.08, cz + (facingZ ? -0.02 : 0.02), 0, rotY, 0);
    // glass panes (two panes)
    const paneW = w / 2 - 0.04;
    const paneH = h - 0.06;
    const zOff = facingZ ? -0.084 : 0.084;
    box('glass', paneW, paneH, 0.04, cx - w / 4 + 0.01, cy, cz + zOff, 0, rotY, 0);
    box('glass', paneW, paneH, 0.04, cx + w / 4 - 0.01, cy, cz + zOff, 0, rotY, 0);
    // muntin
    box('trim', 0.05, h, 0.08, cx, cy, cz + zOff, 0, rotY, 0);
    box('trim', w, 0.05, 0.08, cx, cy, cz + zOff, 0, rotY, 0);
  }

  // Front windows (facing -Z)
  addWindow(-2.1, 2.35, frontZ - 0.02, 1.1, 1.2, true, 0);
  addWindow(2.1, 2.35, frontZ - 0.02, 1.1, 1.2, true, 0);
  // Side windows
  function sideWindow(x, cz, cy) {
    const depth = 0.12;
    const w = 1.0;
    const h = 1.1;
    const frame = 0.1;
    const zOff = x < 0 ? -0.085 : 0.085;
    box('trim', depth, h + frame * 2, w + frame * 2, x, cy, cz, 0, 0, 0);
    box('trim', 0.22, 0.08, w + frame * 2 + 0.1, x + zOff * 2, cy - h / 2 - frame - 0.02, cz);
    box('trim', 0.26, 0.16, w + frame * 2 + 0.2, x + zOff * 2, cy + h / 2 + frame + 0.08, cz);
    const paneW = w / 2 - 0.04;
    const paneH = h - 0.06;
    box('glass', 0.04, paneH, paneW, x + zOff, cy, cz - w / 4 + 0.01);
    box('glass', 0.04, paneH, paneW, x + zOff, cy, cz + w / 4 - 0.01);
    box('trim', 0.08, h, 0.05, x + zOff, cy, cz);
    box('trim', 0.08, 0.05, w, x + zOff, cy, cz);
  }
  sideWindow(leftX - 0.02, -1.2, 2.35);
  sideWindow(leftX - 0.02, 1.6, 2.35);
  sideWindow(rightX + 0.02, -1.4, 2.35);
  // right side has chimney so only one window


  // Back window
  addWindow(0, 2.5, backZ + 0.02, 1.1, 1.0, false, 0);
  // fix back window to face +Z (glass/trim offset)
  // (addWindow uses facingZ boolean for offset direction; true means toward -Z)

  // Gable round window front
  cyl('trim', 0.62, 0.62, 0.14, 14, 0, 5.0, frontZ - 0.02, Math.PI / 2, 0, 0);
  cyl('glass', 0.48, 0.48, 0.05, 14, 0, 5.0, frontZ - 0.127, Math.PI / 2, 0, 0);
  box('trim', 0.06, 1.0, 0.08, 0, 5.0, frontZ - 0.155);
  box('trim', 1.0, 0.06, 0.08, 0, 5.0, frontZ - 0.155);

  // Door (front)
  const doorW = 1.25;
  const doorH = 2.25;
  const doorY = baseY + doorH / 2;
  const doorZ = frontZ - 0.02;
  box('trim', doorW + 0.22, doorH + 0.18, 0.16, 0, doorY + 0.04, doorZ);
  box('trim', doorW, doorH, 0.1, 0, doorY, doorZ - 0.04); // door panel recessed
  // door planks detail
  for (let i = -2; i <= 2; i++) {
    box('trim', 0.04, doorH - 0.1, 0.12, i * 0.24, doorY, doorZ - 0.06);
  }
  // door cross braces
  box('trim', doorW - 0.1, 0.1, 0.13, 0, doorY + 0.45, doorZ - 0.07);
  box('trim', doorW - 0.1, 0.1, 0.13, 0, doorY - 0.55, doorZ - 0.07);
  // handle
  cyl('lanternMetal', 0.03, 0.03, 0.18, 8, 0.38, doorY - 0.05, doorZ - 0.14, Math.PI / 2, 0, 0);
  sph('lanternMetal', 0.05, 8, 6, 0.38, doorY - 0.05, doorZ - 0.22, 1, 1, 1);
  // small window in door
  box('glass', 0.35, 0.45, 0.04, 0, doorY + 0.65, doorZ - 0.08);
  box('trim', 0.42, 0.04, 0.08, 0, doorY + 0.65, doorZ - 0.09);
  box('trim', 0.04, 0.52, 0.08, 0, doorY + 0.65, doorZ - 0.09);
  box('trim', 0.42, 0.52, 0.08, 0, doorY + 0.65, doorZ - 0.05);
  // lintel over door
  box('trim', doorW + 0.5, 0.2, 0.28, 0, baseY + doorH + 0.2, doorZ - 0.02);

  // Porch
  const porchDeckY = 0.38;
  const porchZFront = frontZ - 1.8;
  // deck
  box('trim', 3.4, 0.16, 1.8, 0, porchDeckY, frontZ - 0.95);
  // deck planks
  for (let i = 0; i < 7; i++) {
    box('trim', 3.3, 0.03, 0.18, 0, porchDeckY + 0.085, frontZ - 0.25 - i * 0.24);
  }
  // posts
  const postH = 2.7;
  for (const px of [-1.45, 1.45]) {
    box('trim', 0.2, postH, 0.2, px, porchDeckY + postH / 2, porchZFront + 0.15);
    box('trim', 0.2, postH, 0.2, px, porchDeckY + postH / 2, frontZ - 0.25);
    // post base trim
    box('trim', 0.3, 0.12, 0.3, px, porchDeckY + 0.12, porchZFront + 0.15);
    box('trim', 0.3, 0.12, 0.3, px, porchDeckY + 0.12, frontZ - 0.25);
  }
  // railing
  box('trim', 0.12, 0.8, 0.12, -1.45, porchDeckY + 0.55, frontZ - 0.95);
  box('trim', 0.12, 0.8, 0.12, 1.45, porchDeckY + 0.55, frontZ - 0.95);
  for (const px of [-1.45, 1.45]) {
    box('trim', 0.08, 0.7, 0.08, px, porchDeckY + 0.5, frontZ - 0.65);
    box('trim', 0.08, 0.7, 0.08, px, porchDeckY + 0.5, frontZ - 1.25);
  }
  // top rail
  for (const px of [-1.45, 1.45]) {
    box('trim', 0.14, 0.08, 1.7, px, porchDeckY + 0.92, frontZ - 0.95);
  }
  // front rail
  box('trim', 2.8, 0.08, 0.1, 0, porchDeckY + 0.92, porchZFront + 0.15);
  box('trim', 2.8, 0.45, 0.06, 0, porchDeckY + 0.55, porchZFront + 0.15);
  // small balusters front
  for (let i = -4; i <= 4; i++) {
    box('trim', 0.06, 0.55, 0.06, i * 0.3, porchDeckY + 0.52, porchZFront + 0.15);
  }

  // Porch roof
  const porchRoofY = porchDeckY + postH;
  box('trim', 3.8, 0.14, 2.2, 0, porchRoofY, frontZ - 0.95);
  // slight slope outward
  box('trim', 3.9, 0.1, 2.3, 0, porchRoofY + 0.12, frontZ - 1.0, 0.12, 0, 0);
  // snow on porch roof
  box('snow', 3.7, 0.22, 2.1, 0, porchRoofY + 0.28, frontZ - 1.0, 0.12, 0, 0);
  for (let i = 0; i < 10; i++) {
    sph('snow', 0.18 + R() * 0.12, 6, 5, -1.5 + R() * 3.0, porchRoofY + 0.42, frontZ - 0.45 - R() * 1.3, 1.6, 0.5, 1.3);
  }
  // porch roof icicles
  for (let i = 0; i < 10; i++) {
    const x = -1.7 + R() * 3.4;
    const len = 0.12 + R() * 0.35;
    icicle(x, porchRoofY - 0.02, porchZFront - 0.05, len, (R() - 0.5) * 0.2, 0);
  }

  // Steps
  box('trim', 1.6, 0.12, 0.35, 0, 0.34, frontZ - 1.95);
  box('trim', 1.7, 0.12, 0.35, 0, 0.22, frontZ - 2.25);
  // snow dusting on steps
  box('snow', 1.4, 0.04, 0.22, 0, 0.42, frontZ - 1.93);
  box('snow', 1.5, 0.04, 0.22, 0, 0.30, frontZ - 2.23);

  // Lantern hanging by door
  const lanX = 0.95;
  const lanY = 2.55;
  const lanZ = frontZ - 0.35;
  // bracket
  box('lanternMetal', 0.06, 0.06, 0.35, lanX, lanY + 0.28, frontZ - 0.2);
  box('lanternMetal', 0.06, 0.35, 0.06, lanX, lanY + 0.12, lanZ);
  // lantern body
  box('lanternMetal', 0.22, 0.04, 0.22, lanX, lanY - 0.02, lanZ);
  box('lanternMetal', 0.22, 0.04, 0.22, lanX, lanY + 0.28, lanZ);
  // posts
  for (const dx of [-0.08, 0.08]) {
    for (const dz of [-0.08, 0.08]) {
      box('lanternMetal', 0.025, 0.3, 0.025, lanX + dx, lanY + 0.13, lanZ + dz);
    }
  }
  // cap
  cone('lanternMetal', 0.18, 0.16, 4, lanX, lanY + 0.38, lanZ, 0, Math.PI / 4, 0);
  cyl('lanternMetal', 0.03, 0.03, 0.08, 6, lanX, lanY + 0.48, lanZ);
  // glow
  box('lanternGlow', 0.12, 0.2, 0.12, lanX, lanY + 0.13, lanZ);

  // Small snow mound at base / around footing
  for (let i = 0; i < 14; i++) {
    const side = i < 7 ? -1 : 1;
    const x = side * (W / 2 + 0.2 + R() * 0.5);
    const z = -D / 2 + R() * D;
    sph('snow', 0.22 + R() * 0.2, 6, 4, x, 0.18 + R() * 0.08, z, 1.6, 0.5, 1.4);
  }
  for (let i = 0; i < 6; i++) {
    const z = backZ + 0.35 + R() * 0.25;
    const x = -W / 2 + R() * W;
    sph('snow', 0.22 + R() * 0.18, 6, 4, x, 0.18, z, 1.6, 0.5, 1.4);
  }

  // Build merged meshes
  const group = new THREE.Group();
  group.name = 'Lodge';
  const order = ['stone', 'log', 'trim', 'glass', 'snow', 'ice', 'lanternMetal', 'lanternGlow'];
  for (const name of order) {
    const geoms = buckets[name];
    if (!geoms.length) continue;
    const merged = mergeGeometries(geoms, false);
    if (!merged) continue;
    const mesh = new THREE.Mesh(merged, mats[name]);
    mesh.name = 'lodge_' + name;
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    // glass/lantern glow don't need to receive much but shadows are requested generally
    if (name === 'glass' || name === 'lanternGlow') {
      mesh.castShadow = false;
    }
    group.add(mesh);
  }

  // cleanup textures references on materials are fine; geometries merged
  return group;
}

function mulberry32(a) {
  return function () {
    let t = a += 0x6D2B79F5;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function makeCanvas(w, h) {
  const c = typeof document !== 'undefined' && document.createElement
    ? document.createElement('canvas')
    : { width: w, height: h, getContext: () => null };
  c.width = w;
  c.height = h;
  return c;
}

function makeTextures(R, RR) {
  const log = makeLogTexture(R, RR);
  const stone = makeStoneTexture(R, RR);
  const snow = makeSnowTexture(R, RR);
  const trim = makeTrimTexture(R, RR);
  const ice = makeIceTexture(R, RR);
  const windowTex = makeWindowTexture(R, RR);

  for (const t of [log, stone, snow, trim, ice, windowTex]) {
    if (t) {
      t.wrapS = THREE.RepeatWrapping;
      t.wrapT = THREE.RepeatWrapping;
    }
  }
  if (log) { log.repeat.set(2, 2); }
  if (stone) { stone.repeat.set(2, 2); }
  if (snow) { snow.repeat.set(2, 2); }
  if (trim) { trim.repeat.set(1.5, 1.5); }
  if (ice) { ice.repeat.set(1, 2); }
  if (windowTex) { windowTex.repeat.set(1, 1); }

  return { log, stone, snow, trim, ice, window: windowTex };
}

function canvasToTexture(c) {
  const t = new THREE.CanvasTexture(c);
  if (t.colorSpace !== undefined) t.colorSpace = THREE.SRGBColorSpace;
  t.needsUpdate = true;
  return t;
}

function noiseFill(ctx, w, h, R, alpha, scale = 1) {
  const img = ctx.getImageData(0, 0, w, h);
  const d = img.data;
  for (let i = 0; i < d.length; i += 4) {
    const n = (R() - 0.5) * 255 * alpha * scale;
    d[i] = Math.max(0, Math.min(255, d[i] + n));
    d[i + 1] = Math.max(0, Math.min(255, d[i + 1] + n));
    d[i + 2] = Math.max(0, Math.min(255, d[i + 2] + n));
  }
  ctx.putImageData(img, 0, 0);
}

function makeLogTexture(R, RR) {
  const w = 512, h = 512;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  // base dark stained timber
  const g = ctx.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, '#5a3a24');
  g.addColorStop(1, '#3f2718');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, w, h);

  // horizontal log courses
  const courseH = 46;
  for (let y = 0; y < h + courseH; y += courseH) {
    const yy = y + (R() - 0.5) * 4;
    // log band shading
    const band = ctx.createLinearGradient(0, yy, 0, yy + courseH);
    band.addColorStop(0, 'rgba(20,10,5,0.55)');
    band.addColorStop(0.12, 'rgba(120,75,45,0.12)');
    band.addColorStop(0.45, 'rgba(90,55,30,0.05)');
    band.addColorStop(0.82, 'rgba(30,15,8,0.25)');
    band.addColorStop(1, 'rgba(10,5,2,0.65)');
    ctx.fillStyle = band;
    ctx.fillRect(0, yy, w, courseH);

    // groove line
    ctx.strokeStyle = 'rgba(10,5,2,0.75)';
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.moveTo(0, yy + courseH - 1);
    for (let x = 0; x <= w; x += 16) {
      ctx.lineTo(x, yy + courseH - 1 + (R() - 0.5) * 2.2);
    }
    ctx.stroke();

    // highlight edge
    ctx.strokeStyle = 'rgba(180,120,70,0.12)';
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.moveTo(0, yy + 2);
    for (let x = 0; x <= w; x += 18) {
      ctx.lineTo(x, yy + 2 + (R() - 0.5) * 1.5);
    }
    ctx.stroke();

    // wood grain
    for (let i = 0; i < 18; i++) {
      const gx = R() * w;
      const gy = yy + 6 + R() * (courseH - 12);
      const len = 30 + R() * 90;
      ctx.strokeStyle = 'rgba(25,12,6,' + (0.08 + R() * 0.12).toFixed(3) + ')';
      ctx.lineWidth = 0.8 + R() * 1.6;
      ctx.beginPath();
      ctx.moveTo(gx, gy);
      ctx.bezierCurveTo(gx + len * 0.3, gy + (R() - 0.5) * 6, gx + len * 0.7, gy + (R() - 0.5) * 8, gx + len, gy + (R() - 0.5) * 4);
      ctx.stroke();
    }

    // knots
    if (R() > 0.45) {
      const kx = R() * w;
      const ky = yy + courseH * (0.35 + R() * 0.3);
      const kr = 5 + R() * 8;
      for (let ring = 0; ring < 4; ring++) {
        ctx.strokeStyle = 'rgba(20,10,5,' + (0.18 - ring * 0.03).toFixed(3) + ')';
        ctx.lineWidth = 1.2;
        ctx.beginPath();
        ctx.ellipse(kx, ky, kr + ring * 2.2, (kr + ring * 2.2) * (0.55 + R() * 0.15), R() * 0.5, 0, Math.PI * 2);
        ctx.stroke();
      }
      ctx.fillStyle = 'rgba(15,8,4,0.25)';
      ctx.beginPath();
      ctx.ellipse(kx, ky, kr * 0.7, kr * 0.4, 0.2, 0, Math.PI * 2);
      ctx.fill();
    }
  }

  // vertical subtle stain variation
  for (let i = 0; i < 10; i++) {
    const x = R() * w;
    const wv = 20 + R() * 60;
    const a = 0.03 + R() * 0.05;
    ctx.fillStyle = R() > 0.5 ? 'rgba(0,0,0,' + a + ')' : 'rgba(90,55,30,' + a + ')';
    ctx.fillRect(x, 0, wv, h);
  }

  noiseFill(ctx, w, h, R, 0.08, 1);
  return canvasToTexture(c);
}

function makeStoneTexture(R, RR) {
  const w = 512, h = 512;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  ctx.fillStyle = '#7f7a74';
  ctx.fillRect(0, 0, w, h);

  // mortar base
  ctx.fillStyle = '#6a6762';
  ctx.fillRect(0, 0, w, h);

  const rowH = 48;
  for (let row = 0; row < h / rowH + 1; row++) {
    const y = row * rowH;
    const offset = (row % 2) * 55;
    for (let x = -80 + offset; x < w + 80; x += 70 + R() * 40) {
      const bw = 55 + R() * 45;
      const bh = rowH - 6 - R() * 4;
      const bx = x + (R() - 0.5) * 4;
      const by = y + 3 + (R() - 0.5) * 2;
      const shade = 110 + Math.floor(R() * 45);
      const r = shade + Math.floor(R() * 10);
      const g = shade - 2 + Math.floor(R() * 8);
      const b = shade - 6 + Math.floor(R() * 8);
      ctx.fillStyle = 'rgb(' + r + ',' + g + ',' + b + ')';
      roundRect(ctx, bx, by, bw, bh, 6 + R() * 4);
      ctx.fill();

      // stone highlight/shadow
      ctx.strokeStyle = 'rgba(255,255,255,0.08)';
      ctx.lineWidth = 1.5;
      ctx.stroke();
      ctx.fillStyle = 'rgba(0,0,0,' + (0.05 + R() * 0.08).toFixed(3) + ')';
      ctx.fillRect(bx + 4, by + bh - 8, bw - 8, 5);

      // cracks
      if (R() > 0.6) {
        ctx.strokeStyle = 'rgba(30,28,26,0.18)';
        ctx.lineWidth = 0.8;
        ctx.beginPath();
        const cx = bx + 10 + R() * (bw - 20);
        const cy = by + 8 + R() * (bh - 16);
        ctx.moveTo(cx, cy);
        ctx.lineTo(cx + (R() - 0.5) * 20, cy + (R() - 0.5) * 14);
        ctx.stroke();
      }
    }
  }

  // mortar lines emphasis
  ctx.globalAlpha = 0.18;
  for (let row = 0; row < h / rowH + 2; row++) {
    const y = row * rowH;
    ctx.fillStyle = '#4a4743';
    ctx.fillRect(0, y - 1, w, 3);
  }
  ctx.globalAlpha = 1;

  noiseFill(ctx, w, h, R, 0.1, 1);
  return canvasToTexture(c);
}

function roundRect(ctx, x, y, w, h, r) {
  const rr = Math.min(r, w / 2, h / 2);
  ctx.beginPath();
  ctx.moveTo(x + rr, y);
  ctx.arcTo(x + w, y, x + w, y + h, rr);
  ctx.arcTo(x + w, y + h, x, y + h, rr);
  ctx.arcTo(x, y + h, x, y, rr);
  ctx.arcTo(x, y, x + w, y, rr);
  ctx.closePath();
}

function makeSnowTexture(R, RR) {
  const w = 512, h = 512;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  const g = ctx.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, '#f7fbff');
  g.addColorStop(0.5, '#edf4fb');
  g.addColorStop(1, '#dde8f2');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, w, h);

  // soft blue shadow patches
  for (let i = 0; i < 18; i++) {
    const x = R() * w;
    const y = R() * h;
    const rad = 30 + R() * 90;
    const gg = ctx.createRadialGradient(x, y, 0, x, y, rad);
    gg.addColorStop(0, 'rgba(180,205,230,' + (0.10 + R() * 0.10).toFixed(3) + ')');
    gg.addColorStop(1, 'rgba(180,205,230,0)');
    ctx.fillStyle = gg;
    ctx.fillRect(x - rad, y - rad, rad * 2, rad * 2);
  }

  // sparkle specks
  for (let i = 0; i < 220; i++) {
    const x = R() * w;
    const y = R() * h;
    const a = 0.08 + R() * 0.18;
    ctx.fillStyle = 'rgba(255,255,255,' + a.toFixed(3) + ')';
    ctx.fillRect(x, y, 1 + R() * 2, 1 + R() * 2);
  }

  // subtle wind ripples
  ctx.strokeStyle = 'rgba(200,220,235,0.18)';
  ctx.lineWidth = 1;
  for (let i = 0; i < 20; i++) {
    const y = R() * h;
    ctx.beginPath();
    ctx.moveTo(0, y);
    for (let x = 0; x <= w; x += 40) {
      ctx.lineTo(x, y + Math.sin(x * 0.03 + R() * 2) * 4 + (R() - 0.5) * 2);
    }
    ctx.stroke();
  }

  noiseFill(ctx, w, h, R, 0.035, 1);
  return canvasToTexture(c);
}

function makeTrimTexture(R, RR) {
  const w = 256, h = 256;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  ctx.fillStyle = '#5a3f2d';
  ctx.fillRect(0, 0, w, h);
  for (let i = 0; i < 60; i++) {
    const y = R() * h;
    ctx.strokeStyle = 'rgba(20,10,5,' + (0.06 + R() * 0.1).toFixed(3) + ')';
    ctx.lineWidth = 0.8 + R() * 1.8;
    ctx.beginPath();
    ctx.moveTo(0, y);
    for (let x = 0; x <= w; x += 20) {
      ctx.lineTo(x, y + (R() - 0.5) * 5);
    }
    ctx.stroke();
  }
  for (let i = 0; i < 6; i++) {
    const kx = R() * w;
    const ky = R() * h;
    ctx.strokeStyle = 'rgba(25,12,6,0.12)';
    ctx.beginPath();
    ctx.ellipse(kx, ky, 4 + R() * 6, 2 + R() * 3, R(), 0, Math.PI * 2);
    ctx.stroke();
  }
  noiseFill(ctx, w, h, R, 0.06, 1);
  return canvasToTexture(c);
}

function makeIceTexture(R, RR) {
  const w = 128, h = 256;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  const g = ctx.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, '#dff4ff');
  g.addColorStop(0.4, '#b9ddf2');
  g.addColorStop(1, '#eaf8ff');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, w, h);
  for (let i = 0; i < 20; i++) {
    const x = R() * w;
    ctx.strokeStyle = 'rgba(255,255,255,' + (0.15 + R() * 0.25).toFixed(3) + ')';
    ctx.lineWidth = 0.5 + R() * 1.5;
    ctx.beginPath();
    ctx.moveTo(x, 0);
    ctx.lineTo(x + (R() - 0.5) * 18, h);
    ctx.stroke();
  }
  noiseFill(ctx, w, h, R, 0.04, 1);
  return canvasToTexture(c);
}

function makeWindowTexture(R, RR) {
  const w = 128, h = 128;
  const c = makeCanvas(w, h);
  const ctx = c.getContext('2d');
  if (!ctx) return new THREE.Texture();
  const g = ctx.createRadialGradient(w * 0.5, h * 0.45, 10, w * 0.5, h * 0.5, 90);
  g.addColorStop(0, '#fff6c8');
  g.addColorStop(0.4, '#ffd978');
  g.addColorStop(1, '#e6a84a');
  ctx.fillStyle = g;
  ctx.fillRect(0, 0, w, h);
  // subtle pane reflection
  ctx.strokeStyle = 'rgba(255,255,255,0.25)';
  ctx.lineWidth = 2;
  ctx.beginPath();
  ctx.moveTo(10, h - 20);
  ctx.lineTo(40, h - 50);
  ctx.moveTo(20, h - 15);
  ctx.lineTo(55, h - 55);
  ctx.stroke();
  // inner glow variation
  for (let i = 0; i < 8; i++) {
    ctx.fillStyle = 'rgba(255,240,180,' + (0.05 + R() * 0.08).toFixed(3) + ')';
    ctx.fillRect(R() * w, R() * h, 10 + R() * 30, 10 + R() * 30);
  }
  noiseFill(ctx, w, h, R, 0.03, 1);
  return canvasToTexture(c);
}

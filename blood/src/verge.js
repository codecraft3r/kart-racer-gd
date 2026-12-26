import * as THREE from 'three';
import * as BufferGeometryUtils from 'three/addons/utils/BufferGeometryUtils.js';

export function makeVerge(seed = 1) {
  // Seeded PRNG (mulberry32)
  let s = (seed >>> 0) || 1;
  const rand = () => {
    s |= 0; s = (s + 0x6D2B79F5) | 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  const rng = (a, b) => a + (b - a) * rand();
  const pick = (arr) => arr[(rand() * arr.length) | 0];

  const woodA = new THREE.Color(0x6b4a2d);
  const woodB = new THREE.Color(0x8a6240);
  const woodDark = new THREE.Color(0x4a2f1a);
  const rust = new THREE.Color(0x7a3a22);
  const rustDark = new THREE.Color(0x5a2818);
  const snow = new THREE.Color(0xeef3f8);
  const snowShadow = new THREE.Color(0xc9d6e3);
  const grass = new THREE.Color(0xc8a44a);
  const grassDry = new THREE.Color(0x9a7a32);
  const rock = new THREE.Color(0x4a4d52);
  const rockDark = new THREE.Color(0x2f3236);
  const rockLite = new THREE.Color(0x6a6f75);

  const parts = [];

  function paint(geo, color) {
    const g = geo.index ? geo.toNonIndexed() : geo;
    const n = g.getAttribute('position').count;
    const c = new Float32Array(n * 3);
    // slight per-vertex variation for naturalism
    for (let i = 0; i < n; i++) {
      const v = 0.94 + rand() * 0.12;
      c[i * 3] = THREE.MathUtils.clamp(color.r * v, 0, 1);
      c[i * 3 + 1] = THREE.MathUtils.clamp(color.g * v, 0, 1);
      c[i * 3 + 2] = THREE.MathUtils.clamp(color.b * v, 0, 1);
    }
    g.setAttribute('color', new THREE.BufferAttribute(c, 3));
    g.deleteAttribute('uv');
    g.deleteAttribute('normal'); // will recompute after merge
    return g;
  }

  function paintVertex(geo, colorFn) {
    const g = geo.index ? geo.toNonIndexed() : geo;
    const pos = g.getAttribute('position');
    const n = pos.count;
    const c = new Float32Array(n * 3);
    for (let i = 0; i < n; i++) {
      const col = colorFn(pos.getX(i), pos.getY(i), pos.getZ(i), i);
      c[i * 3] = col.r; c[i * 3 + 1] = col.g; c[i * 3 + 2] = col.b;
    }
    g.setAttribute('color', new THREE.BufferAttribute(c, 3));
    g.deleteAttribute('uv');
    g.deleteAttribute('normal');
    return g;
  }

  function addMat(geo, color, matrix) {
    const g = paint(geo, color);
    g.applyMatrix4(matrix);
    parts.push(g);
  }

  function addV(geo, colorFn, matrix) {
    const g = paintVertex(geo, colorFn);
    if (matrix) g.applyMatrix4(matrix);
    parts.push(g);
  }

  const m = new THREE.Matrix4();
  const q = new THREE.Quaternion();
  const sc = new THREE.Vector3();
  const pos = new THREE.Vector3();
  const euler = new THREE.Euler();
  const tmpC = new THREE.Color();

  function xform(px, py, pz, rx, ry, rz, sx, sy, sz) {
    pos.set(px, py, pz);
    euler.set(rx, ry, rz);
    q.setFromEuler(euler);
    sc.set(sx, sy, sz);
    m.compose(pos, q, sc);
    return m.clone();
  }

  // --- Fence posts (split-rail style): 4 posts along X ---
  const postXs = [-5.1, -1.7, 1.7, 5.1];
  const postZs = postXs.map(() => rng(-0.18, 0.18));
  const postLean = postXs.map(() => ({ x: rng(-0.04, 0.04), z: rng(-0.05, 0.05) }));
  const postH = 1.05;
  const postR = 0.095;

  for (let i = 0; i < postXs.length; i++) {
    const px = postXs[i];
    const pz = postZs[i];
    const lean = postLean[i];
    const h = postH * rng(0.94, 1.0);
    const rBot = postR * rng(0.95, 1.1);
    const rTop = rBot * rng(0.72, 0.86);
    // post log
    const postGeo = new THREE.CylinderGeometry(rTop, rBot, h, 7, 2, false);
    // add a bit of irregularity by nudging vertices
    {
      const pa = postGeo.getAttribute('position');
      for (let k = 0; k < pa.count; k++) {
        const y = pa.getY(k);
        const t = (y + h / 2) / h;
        const wob = 1 + (rand() - 0.5) * 0.12;
        pa.setX(k, pa.getX(k) * wob);
        pa.setZ(k, pa.getZ(k) * (2 - wob) * (0.96 + (1 - t) * 0.06));
      }
      pa.needsUpdate = true;
    }
    addMat(postGeo, pick([woodA, woodB, woodDark]), xform(px, h / 2, pz, lean.x, rng(0, Math.PI), lean.z, 1, 1, 1));

    // snow cap on post top
    const capR = rTop * 1.35;
    const capGeo = new THREE.SphereGeometry(capR, 6, 4, 0, Math.PI * 2, 0, Math.PI * 0.55);
    // flatten and roughen
    {
      const ca = capGeo.getAttribute('position');
      for (let k = 0; k < ca.count; k++) {
        ca.setY(k, ca.getY(k) * 0.45);
        ca.setX(k, ca.getX(k) * (1 + (rand() - 0.5) * 0.15));
        ca.setZ(k, ca.getZ(k) * (1 + (rand() - 0.5) * 0.15));
      }
      ca.needsUpdate = true;
    }
    addMat(capGeo, pick([snow, snowShadow]), xform(px + lean.x * h * 0.5, h - 0.04, pz + lean.z * h * 0.5, lean.x, 0, lean.z, 1, 1, 1));
  }

  // --- Rails (two per span) ---
  const railLevels = [0.42, 0.82];
  for (let i = 0; i < postXs.length - 1; i++) {
    const x0 = postXs[i];
    const x1 = postXs[i + 1];
    const z0 = postZs[i];
    const z1 = postZs[i + 1];
    const dx = x1 - x0;
    const dz = z1 - z0;
    const spanLen = Math.sqrt(dx * dx + dz * dz);
    const midX = (x0 + x1) / 2;
    const midZ = (z0 + z1) / 2;
    const yaw = Math.atan2(dz, dx);

    for (let r = 0; r < railLevels.length; r++) {
      const baseY = railLevels[r] + rng(-0.02, 0.02);
      // slight sag/tilt
      const tilt = rng(-0.03, 0.03);
      const railR = 0.072 * rng(0.9, 1.1);
      const len = spanLen + 0.12; // overlap posts slightly
      // use a cylinder oriented along X then rotated
      const railGeo = new THREE.CylinderGeometry(railR * 0.85, railR, len, 7, 3, false);
      // make it a bit hewn/split: flatten slightly and wobble
      {
        const ra = railGeo.getAttribute('position');
        for (let k = 0; k < ra.count; k++) {
          const y = ra.getY(k); // along cylinder axis
          const nx = ra.getX(k);
          const nz = ra.getZ(k);
          // flatten to suggest split log
          ra.setX(k, nx * 1.15);
          ra.setZ(k, nz * 0.82);
          // wobble
          const wob = 1 + Math.sin(y * 3.5 + i * 1.7 + r) * 0.04 + (rand() - 0.5) * 0.05;
          ra.setX(k, ra.getX(k) * wob);
          ra.setZ(k, ra.getZ(k) * wob);
        }
        ra.needsUpdate = true;
      }
      // Cylinder is along Y by default; rotate to lie along span (X axis in local)
      const rm = new THREE.Matrix4();
      const rq = new THREE.Quaternion();
      const re = new THREE.Euler(0, 0, -Math.PI / 2); // lay along +X
      rq.setFromEuler(re);
      // add tilt and yaw
      const rq2 = new THREE.Quaternion().setFromEuler(new THREE.Euler(tilt, yaw, 0, 'YXZ'));
      const finalQ = rq2.clone().multiply(rq);
      rm.compose(new THREE.Vector3(midX, baseY, midZ), finalQ, new THREE.Vector3(1, 1, 1));
      addMat(railGeo, pick([woodA, woodB, woodDark]), rm);

      // snow on top of upper rail (and a bit on lower)
      if (r === 1 || (r === 0 && rand() > 0.45)) {
        const snowLen = len * rng(0.45, 0.75);
        const snowOff = rng(-len * 0.1, len * 0.1);
        const snowGeo = new THREE.BoxGeometry(snowLen, 0.035, railR * 1.5, 2, 1, 1);
        {
          const sa = snowGeo.getAttribute('position');
          for (let k = 0; k < sa.count; k++) {
            const nx = sa.getX(k) / (snowLen * 0.5 || 1);
            const top = sa.getY(k) > 0;
            if (top) {
              sa.setY(k, sa.getY(k) + (0.02 + (1 - Math.abs(nx)) * 0.025) * (0.5 + rand() * 0.6));
              sa.setX(k, sa.getX(k) + (rand() - 0.5) * 0.02);
              sa.setZ(k, sa.getZ(k) + (rand() - 0.5) * 0.015);
            }
          }
          sa.needsUpdate = true;
        }
        const sm = new THREE.Matrix4();
        const sq = new THREE.Quaternion().setFromEuler(new THREE.Euler(tilt, yaw, 0, 'YXZ'));
        sm.compose(new THREE.Vector3(midX + Math.cos(yaw) * snowOff, baseY + railR * 0.72, midZ + Math.sin(yaw) * snowOff), sq, new THREE.Vector3(1, 1, 1));
        addMat(snowGeo, pick([snow, snowShadow]), sm);
      }

      // rusty fastenings near each post junction (2 per rail)
      for (const end of [0, 1]) {
        const tEnd = end === 0 ? 0.12 : 0.88;
        const fx = x0 + dx * tEnd;
        const fz = z0 + dz * tEnd;
        const fy = baseY;
        // a small rusty strap / nail block
        const fastGeo = new THREE.BoxGeometry(0.06, railR * 2.4, railR * 2.6);
        const fm = new THREE.Matrix4();
        const fq = new THREE.Quaternion().setFromEuler(new THREE.Euler(tilt + rng(-0.2, 0.2), yaw + rng(-0.1, 0.1), rng(-0.2, 0.2), 'YXZ'));
        fm.compose(new THREE.Vector3(fx, fy, fz), fq, new THREE.Vector3(1, 1, 1));
        addMat(fastGeo, pick([rust, rustDark]), fm);

        // tiny nail head
        const nailGeo = new THREE.BoxGeometry(0.028, 0.02, 0.028);
        const nm = new THREE.Matrix4();
        const nq = new THREE.Quaternion().setFromEuler(new THREE.Euler(rng(-0.2, 0.2), yaw, rng(-0.2, 0.2), 'YXZ'));
        const nailSide = (end === 0 ? 1 : -1) * (r === 0 ? 1 : -1);
        nm.compose(new THREE.Vector3(fx, fy + 0.025, fz + nailSide * railR * 1.05), nq, new THREE.Vector3(1, 1, 1));
        addMat(nailGeo, rustDark, nm);
      }
    }
  }

  // --- Winter ochre dried wild grass clumps peeking out of snow ---
  function addGrassClump(cx, cy, cz, scale) {
    const blades = 7 + ((rand() * 5) | 0);
    for (let i = 0; i < blades; i++) {
      const h = scale * rng(0.18, 0.42);
      const w = scale * rng(0.012, 0.022);
      const leanX = rng(-0.6, 0.6);
      const leanZ = rng(-0.6, 0.6);
      const rotY = rng(0, Math.PI);
      // blade as a thin triangle (2 faces for visibility without DoubleSide dependence)
      const bladeGeo = new THREE.BufferGeometry();
      const hw = w * 0.5;
      // tapered blade: base two verts, tip one
      const verts = new Float32Array([
        -hw, 0, 0,   hw, 0, 0,   leanX * 0.08, h, leanZ * 0.08,
        hw, 0, 0,   -hw, 0, 0,   leanX * 0.08, h, leanZ * 0.08, // back face
      ]);
      bladeGeo.setAttribute('position', new THREE.BufferAttribute(verts, 3));
      // per-vertex color: darker at base, ochre at tip
      const c = new Float32Array(18);
      const baseCol = grassDry.clone().multiplyScalar(0.75);
      const tipCol = grass.clone();
      for (let v = 0; v < 6; v++) {
        const isTip = (v % 3) === 2;
        const col = isTip ? tipCol : baseCol;
        const jitter = 0.92 + rand() * 0.16;
        c[v * 3] = THREE.MathUtils.clamp(col.r * jitter, 0, 1);
        c[v * 3 + 1] = THREE.MathUtils.clamp(col.g * jitter, 0, 1);
        c[v * 3 + 2] = THREE.MathUtils.clamp(col.b * jitter, 0, 1);
      }
      bladeGeo.setAttribute('color', new THREE.BufferAttribute(c, 3));
      const bm = xform(cx + rng(-0.06, 0.06) * scale, cy, cz + rng(-0.06, 0.06) * scale, rng(-0.15, 0.15) + leanX * 0.2, rotY, rng(-0.15, 0.15) + leanZ * 0.2, 1, 1, 1);
      bladeGeo.applyMatrix4(bm);
      parts.push(bladeGeo);
    }
    // tiny snow mound at base of clump
    const moundGeo = new THREE.SphereGeometry(scale * 0.12, 5, 3, 0, Math.PI * 2, 0, Math.PI * 0.6);
    {
      const ma = moundGeo.getAttribute('position');
      for (let k = 0; k < ma.count; k++) {
        ma.setY(k, ma.getY(k) * 0.35);
        ma.setX(k, ma.getX(k) * (1 + (rand() - 0.5) * 0.2));
        ma.setZ(k, ma.getZ(k) * (1 + (rand() - 0.5) * 0.2));
      }
      ma.needsUpdate = true;
    }
    addMat(moundGeo, pick([snow, snowShadow]), xform(cx, cy, cz, 0, rand() * Math.PI, 0, 1, 1, 1));
  }

  // place grass clumps along the fence line, peeking out of snow
  const grassPlacements = [
    [-4.2, 0, 0.45, 1.0], [-3.0, 0, -0.55, 0.9], [-0.6, 0, 0.6, 1.1],
    [0.8, 0, -0.5, 0.85], [2.8, 0, 0.55, 1.0], [-5.6, 0, -0.35, 0.8],
    [3.6, 0, -0.7, 0.75], [-1.5, 0, 0.25, 0.7]
  ];
  for (const gp of grassPlacements) {
    addGrassClump(gp[0] + rng(-0.15, 0.15), gp[1], gp[2] + rng(-0.1, 0.1), gp[3] * rng(0.85, 1.15));
  }

  // --- Assorted snowcapped dark boulders at one end (positive X end) ---
  const boulderDefs = [
    { x: 5.55, z: -0.45, sx: 0.42, sy: 0.28, sz: 0.36, snow: true },
    { x: 5.0, z: -0.78, sx: 0.28, sy: 0.20, sz: 0.26, snow: true },
    { x: 5.85, z: 0.35, sx: 0.22, sy: 0.16, sz: 0.24, snow: true },
    { x: 4.7, z: 0.72, sx: 0.18, sy: 0.13, sz: 0.20, snow: false },
  ];

  for (const b of boulderDefs) {
    // detail 0 keeps tri count low while deformation gives a natural boulder look
    const d = 0;
    const bGeo = new THREE.IcosahedronGeometry(1, d);
    // deform into a natural boulder shape
    {
      const ba = bGeo.getAttribute('position');
      for (let k = 0; k < ba.count; k++) {
        let x = ba.getX(k);
        let y = ba.getY(k);
        let z = ba.getZ(k);
        // squash bottom, make lumpy
        const lump = 1 + Math.sin(x * 4.3 + b.x) * 0.08 + Math.cos(z * 5.1 + b.z) * 0.08 + (rand() - 0.5) * 0.1;
        x *= lump;
        y *= lump;
        z *= lump;
        // flatten base
        if (y < -0.2) y = -0.2 + (y + 0.2) * 0.25;
        // slight overall squat
        y *= 0.82;
        ba.setX(k, x);
        ba.setY(k, y);
        ba.setZ(k, z);
      }
      ba.needsUpdate = true;
    }
    addV(bGeo, (x, y, z) => {
      // darker rock with slight variation, lighter on upper faces
      const shade = 0.85 + Math.max(0, y) * 0.35 + (rand() - 0.5) * 0.08;
      const base = (y > 0.15) ? rockLite : ((y < -0.1) ? rockDark : rock);
      return tmpC.copy(base).multiplyScalar(shade);
    }, xform(b.x, b.sy * 0.55, b.z, rng(-0.2, 0.2), rng(0, Math.PI * 2), rng(-0.2, 0.2), b.sx, b.sy, b.sz));

    // snow cap on boulder
    if (b.snow) {
      const sGeo = new THREE.SphereGeometry(1, 6, 4, 0, Math.PI * 2, 0, Math.PI * 0.58);
      {
        const sa = sGeo.getAttribute('position');
        for (let k = 0; k < sa.count; k++) {
          sa.setY(k, sa.getY(k) * 0.38);
          const n = 1 + (rand() - 0.5) * 0.18;
          sa.setX(k, sa.getX(k) * n);
          sa.setZ(k, sa.getZ(k) * (2 - n));
        }
        sa.needsUpdate = true;
      }
      addMat(sGeo, pick([snow, snowShadow]), xform(b.x + rng(-0.03, 0.03), b.sy * 0.95, b.z + rng(-0.03, 0.03), rng(-0.15, 0.15), rng(0, Math.PI), rng(-0.15, 0.15), b.sx * 0.92, b.sy * 0.75, b.sz * 0.92));
    }
  }

  // --- Small snow drift/irregular clumps near boulder end (subtle, not a ground plane) ---
  // A few tiny snow lumps nestled around boulders (read as snow caught in rocks)
  for (let i = 0; i < 4; i++) {
    const sx = rng(4.6, 5.9);
    const sz = rng(-0.7, 0.7);
    const sr = rng(0.1, 0.2);
    const sg = new THREE.SphereGeometry(sr, 5, 3, 0, Math.PI * 2, 0, Math.PI * 0.55);
    {
      const sa = sg.getAttribute('position');
      for (let k = 0; k < sa.count; k++) {
        sa.setY(k, sa.getY(k) * 0.28);
        sa.setX(k, sa.getX(k) * (1 + (rand() - 0.5) * 0.25));
        sa.setZ(k, sa.getZ(k) * (1 + (rand() - 0.5) * 0.25));
      }
      sa.needsUpdate = true;
    }
    addMat(sg, pick([snow, snowShadow]), xform(sx, 0, sz, 0, rng(0, Math.PI), 0, 1, 1, 1));
  }

  // Merge everything into a single geometry (1 draw)
  const merged = BufferGeometryUtils.mergeGeometries(parts, false);
  merged.computeVertexNormals();
  merged.computeBoundingSphere();

  const material = new THREE.MeshStandardMaterial({
    vertexColors: true,
    roughness: 0.95,
    metalness: 0.05,
    flatShading: false,
  });

  const mesh = new THREE.Mesh(merged, material);
  mesh.name = 'verge';
  mesh.castShadow = true;
  mesh.receiveShadow = true;

  const group = new THREE.Group();
  group.name = 'verge';
  group.add(mesh);

  // Expose a small metadata hint for sanity checks (non-essential)
  group.userData.triangleCount = merged.index ? merged.index.count / 3 : merged.getAttribute('position').count / 3;
  group.userData.drawCount = 1;

  return group;
}

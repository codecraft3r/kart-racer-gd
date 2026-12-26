import * as T from 'three';

// Deterministic seeded RNG (mulberry32)
function mkRng(seed) {
  let s = (seed >>> 0) || 1;
  return () => {
    s |= 0; s = (s + 0x6d2b79f5) | 0;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function v3(x, y, z) { return [x, y, z]; }
function sub(a, b) { return [a[0]-b[0], a[1]-b[1], a[2]-b[2]]; }
function cross(a, b) {
  return [a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]];
}
function nor(a) {
  const l = Math.hypot(a[0], a[1], a[2]) || 1;
  return [a[0]/l, a[1]/l, a[2]/l];
}
function nrm(a, b, c) { return nor(cross(sub(b, a), sub(c, a))); }
function lerp(a, b, t) { return a + (b - a) * t; }
function clamp(x, lo, hi) { return x < lo ? lo : x > hi ? hi : x; }

export function makeFir(seed = 1) {
  const rand = mkRng(((seed * 2654435761) ^ 0x9e3779b9) >>> 0);
  const R = (a, b) => a + (b - a) * rand();
  const RI = (a, b) => Math.floor(R(a, b + 0.999999));

  const P = [];
  const N = [];
  const C = [];

  function pushTri(a, b, c, col) {
    const nn = nrm(a, b, c);
    P.push(a[0],a[1],a[2], b[0],b[1],b[2], c[0],c[1],c[2]);
    N.push(nn[0],nn[1],nn[2], nn[0],nn[1],nn[2], nn[0],nn[1],nn[2]);
    C.push(col[0],col[1],col[2], col[0],col[1],col[2], col[0],col[1],col[2]);
  }

  function pushQuad(a, b, c, d, col) {
    pushTri(a, b, c, col);
    pushTri(a, c, d, col);
  }

  // Colors (linear-ish)
  function pine(greenBias, darken) {
    const d = darken == null ? R(0.82, 1.08) : darken;
    const g = greenBias == null ? R(0.0, 1.0) : greenBias;
    return [
      lerp(0.012, 0.028, g) * d,
      lerp(0.024, 0.069, g) * d,
      lerp(0.028, 0.053, g) * d
    ];
  }
  function barkCol() {
    const d = R(0.82, 1.15);
    return [0.19 * d, 0.115 * d, 0.068 * d];
  }
  function snowCol(bright) {
    const b = (bright == null ? R(0.93, 1.0) : bright);
    return [0.86 * b, 0.91 * b, 1.0 * b];
  }
  function snowShade() {
    const b = R(0.74, 0.88);
    return [0.68 * b, 0.76 * b, 0.92 * b];
  }

  // --- Trunk (tapered, slightly leaning, irregular) ---
  const trunkSides = 7;
  const trunkH = 9.5;
  const trunkBaseR = 0.20;
  const trunkTopR = 0.06;
  const trunkSegs = 5;
  const leanX = R(-0.10, 0.10);
  const leanZ = R(-0.10, 0.10);
  const phase = R(0, Math.PI * 2);

  function trunkCenterAt(t) {
    return v3(leanX * t * t * 1.2, t * trunkH, leanZ * t * t * 1.2);
  }

  for (let si = 0; si < trunkSegs; si++) {
    const t0 = si / trunkSegs;
    const t1 = (si + 1) / trunkSegs;
    const c0 = trunkCenterAt(t0);
    const c1 = trunkCenterAt(t1);
    const r0 = lerp(trunkBaseR, trunkTopR, t0);
    const r1 = lerp(trunkBaseR, trunkTopR, t1);
    for (let i = 0; i < trunkSides; i++) {
      const a0 = (i / trunkSides) * Math.PI * 2;
      const a1 = ((i + 1) / trunkSides) * Math.PI * 2;
      const j0 = 1 + Math.sin(i * 2.4 + si * 1.9 + phase) * 0.07 + R(-0.02, 0.02);
      const j1 = 1 + Math.sin((i + 1) * 2.4 + si * 1.9 + phase) * 0.07 + R(-0.02, 0.02);
      const p00 = v3(c0[0] + Math.cos(a0) * r0 * j0, c0[1], c0[2] + Math.sin(a0) * r0 * j0);
      const p01 = v3(c0[0] + Math.cos(a1) * r0 * j1, c0[1], c0[2] + Math.sin(a1) * r0 * j1);
      const p10 = v3(c1[0] + Math.cos(a0) * r1 * j0, c1[1], c1[2] + Math.sin(a0) * r1 * j0);
      const p11 = v3(c1[0] + Math.cos(a1) * r1 * j1, c1[1], c1[2] + Math.sin(a1) * r1 * j1);
      pushQuad(p00, p10, p11, p01, barkCol());
    }
  }

  // Root flare
  for (let i = 0; i < trunkSides; i++) {
    const a0 = (i / trunkSides) * Math.PI * 2;
    const a1 = ((i + 1) / trunkSides) * Math.PI * 2;
    const mid = (a0 + a1) * 0.5;
    const rr = trunkBaseR * R(1.15, 1.75);
    const p0 = v3(Math.cos(a0) * trunkBaseR * 1.02, 0.0, Math.sin(a0) * trunkBaseR * 1.02);
    const p1 = v3(Math.cos(a1) * trunkBaseR * 1.02, 0.0, Math.sin(a1) * trunkBaseR * 1.02);
    const p2 = v3(Math.cos(mid) * rr, -0.03, Math.sin(mid) * rr);
    const p3 = v3(Math.cos(mid) * trunkBaseR * 0.72, 0.32, Math.sin(mid) * trunkBaseR * 0.72);
    const bc = barkCol();
    pushTri(p0, p2, p1, bc);
    pushTri(p0, p1, p3, bc);
  }

  // --- Boughs (jagged needle ribbons) ---
  // Each frond is a downward-sloping ribbon with serrated edges.
  function makeFrond(origin, angle, length, width, droop, curl, tilt, colBase, snowAmt) {
    // Build 4 spine points along the frond
    const segs = 4;
    const dirX = Math.cos(angle);
    const dirZ = Math.sin(angle);
    // perpendicular in horizontal plane
    const px = -dirZ;
    const pz = dirX;

    const spine = [];
    for (let i = 0; i <= segs; i++) {
      const t = i / segs;
      const out = length * t;
      // downward droop, with slight lift near base for natural branch spring
      const lift = Math.sin(t * Math.PI) * length * 0.06;
      const y = origin[1] + lift - droop * t * t;
      const x = origin[0] + dirX * out + curl * t * t * length * 0.15;
      const z = origin[2] + dirZ * out + curl * t * t * length * 0.08;
      spine.push(v3(x, y, z));
    }

    // Build left/right edge points with jagged widths
    // width multipliers create serrated needle silhouette
    const widthProfile = [0.25, 1.05, 0.72, 0.38, 0.05];
    const jag = [0.0, 0.18, -0.08, 0.12, 0.0]; // notch/spike variation
    for (let i = 0; i < segs; i++) {
      const t0 = i / segs;
      const t1 = (i + 1) / segs;
      const w0 = width * (widthProfile[i] + jag[i]);
      const w1 = width * (widthProfile[i + 1] + jag[i + 1]);
      // slight vertical tilt to edges for volume
      const up0 = tilt * (1 - t0) * 0.12;
      const up1 = tilt * (1 - t1) * 0.12;
      const down0 = -tilt * (1 - t0) * 0.08;
      const down1 = -tilt * (1 - t1) * 0.08;

      const s0 = spine[i];
      const s1 = spine[i + 1];
      const l0 = v3(s0[0] + px * w0, s0[1] + up0, s0[2] + pz * w0);
      const r0 = v3(s0[0] - px * w0, s0[1] + down0, s0[2] - pz * w0);
      const l1 = v3(s1[0] + px * w1, s1[1] + up1, s1[2] + pz * w1);
      const r1 = v3(s1[0] - px * w1, s1[1] + down1, s1[2] - pz * w1);

      // color variation along frond (darker inside, lighter tips)
      const g0 = lerp(colBase[0], colBase[0] * 1.05, t0);
      const g1 = lerp(colBase[1], colBase[1] * 1.12, t1);
      const g2 = lerp(colBase[2], colBase[2] * 1.05, t0);
      const cA = [g0, lerp(colBase[1], colBase[1] * 1.05, t0), g2];
      const cB = [lerp(colBase[0], colBase[0] * 1.08, t1), g1, lerp(colBase[2], colBase[2] * 1.08, t1)];
      // use average color per quad for simplicity
      const cQ = [(cA[0]+cB[0])*0.5, (cA[1]+cB[1])*0.5, (cA[2]+cB[2])*0.5];

      // Main ribbon quad
      pushQuad(l0, l1, r1, r0, cQ);
      if(snowAmt>.18){
        const layer=(v,t)=>[v[0]+px*t,v[1]+.055+snowAmt*.065,v[2]+pz*t]
        pushQuad(layer(l0,-.014),layer(l1,-.008),layer(r1,.008),layer(r0,.014),snowCol(R(.76,1)))
      }

      // Add a jagged needle spike on the outer edge at mid segments for texture
      if (i === 1 || i === 2) {
        const tm = (t0 + t1) * 0.5;
        const sm = v3(
          lerp(s0[0], s1[0], 0.5),
          lerp(s0[1], s1[1], 0.5) - 0.02,
          lerp(s0[2], s1[2], 0.5)
        );
        const spikeOut = width * (i === 1 ? 1.25 : 0.85) * (1 - tm * 0.3);
        const spikeDrop = 0.08 + R(0, 0.05);
        const spikeL = v3(sm[0] + px * spikeOut, sm[1] - spikeDrop + up0 * 0.3, sm[2] + pz * spikeOut);
        const spikeR = v3(sm[0] - px * spikeOut, sm[1] - spikeDrop * 0.8 + down0 * 0.3, sm[2] - pz * spikeOut);
        // small needle triangles hanging off the ribbon edge
        const cSpike = [cQ[0]*0.95, cQ[1]*R(0.95,1.05), cQ[2]*0.95];
        pushTri(l0, spikeL, l1, cSpike);
        pushTri(r1, spikeR, r0, cSpike);
      }
    }

    // Tip needle (small dangling point)
    const tip = spine[segs];
    const prev = spine[segs - 1];
    const tipDir = nor(sub(tip, prev));
    const tipSide = nor(v3(px, 0, pz));
    const tipEnd = v3(tip[0] + tipDir[0]*0.12, tip[1] - 0.10, tip[2] + tipDir[2]*0.12);
    const tl = v3(tip[0] + tipSide[0]*0.04, tip[1] + 0.01, tip[2] + tipSide[2]*0.04);
    const tr = v3(tip[0] - tipSide[0]*0.04, tip[1] - 0.01, tip[2] - tipSide[2]*0.04);
    pushTri(tl, tipEnd, tr, [colBase[0]*0.9, colBase[1]*1.02, colBase[2]*0.9]);

    // Snow on this frond (broken clumps resting on top)
    if (snowAmt > 0.05) {
      const clumps = Math.max(1, Math.floor(snowAmt * 2));
      for (let k = 0; k < clumps; k++) {
        const t = lerp(0.15, 0.72, (k + R(0, 0.6)) / clumps);
        const si = Math.min(segs - 1, Math.floor(t * segs));
        const st = t * segs - si;
        const sA = spine[si];
        const sB = spine[si + 1];
        const sx = lerp(sA[0], sB[0], st);
        const sy = lerp(sA[1], sB[1], st);
        const sz = lerp(sA[2], sB[2], st);
        const wHere = width * lerp(widthProfile[si], widthProfile[si + 1], st) * 0.55;
        const ox = (R(-0.5, 0.5)) * wHere;
        const oz = (R(-0.5, 0.5)) * wHere * 0.3;
        const cxp = sx + px * ox + dirX * oz;
        const czp = sz + pz * ox + dirZ * oz;
        const cyp = sy + 0.09 + R(0, 0.02);
        makeSnowClump(v3(cxp, cyp, czp), wHere * R(.94, 1.46), 0.06 + R(0, 0.05), angle + R(-0.4, 0.4));
      }
    }
  }

  // Small lumpy snow clump (low-poly puff)
  function makeSnowClump(center, radius, height, rot) {
    const n = 4;
    const top = v3(center[0] + R(-radius*0.15, radius*0.15), center[1] + height, center[2] + R(-radius*0.15, radius*0.15));
    const ring = [];
    for (let i = 0; i < n; i++) {
      const a = rot + (i / n) * Math.PI * 2;
      const rr = radius * R(0.7, 1.1);
      const yy = center[1] + R(-0.01, 0.02);
      ring.push(v3(center[0] + Math.cos(a) * rr, yy, center[2] + Math.sin(a) * rr * 0.8));
    }
    for (let i = 0; i < n; i++) {
      const a = ring[i];
      const b = ring[(i + 1) % n];
      pushTri(a, b, top, snowCol());
      // single shaded skirt triangle for thickness (every other side to save tris)
      if (i % 2 === 0) {
        const baseC = v3(center[0], center[1] - height * 0.25, center[2]);
        pushTri(a, baseC, b, snowShade());
      }
    }
  }

  // --- Build tiers of boughs ---
  const tiers = 14;
  for (let ti = 0; ti < tiers; ti++) {
    const t = ti / (tiers - 1); // 0 bottom, 1 top
    const y = lerp(1.4, 9.53, t) + R(-0.12, 0.12);
    const radius = lerp(2.3, 0.32, Math.pow(t, 1.1)) * R(0.92, 1.08);
    const frondCount = Math.max(4, Math.round(lerp(10, 5, t) + R(-0.6, 0.6)));
    const tierRot = R(0, Math.PI * 2);
    const droopBase = lerp(0.75, 0.22, t);
    const center = trunkCenterAt(clamp(y / trunkH, 0, 1));
    // lift center slightly so branches emerge from trunk
    center[1] = y;

    for (let fi = 0; fi < frondCount; fi++) {
      const a = tierRot + (fi / frondCount) * Math.PI * 2 + R(-0.12, 0.12);
      const len = radius * R(0.82, 1.18);
      const wid = lerp(0.56, 0.18, t) * R(0.85, 1.2);
      const droop = droopBase * R(0.75, 1.35) * (0.7 + 0.3 * (len / Math.max(0.2, radius)));
      const curl = R(-0.5, 0.5);
      const tilt = R(0.6, 1.2);
      const gb = R(0.0, 1.0);
      const dk = lerp(0.78, 1.0, t) * R(0.9, 1.08);
      const col = pine(gb, dk);
      // Snow: more on upper/middle tiers, uneven and broken
      const snowChance = lerp(0.81, 0.99, clamp((t - 0.1) / 0.7, 0, 1));
      const snowAmt = rand() < snowChance ? R(0.25, 1.0) : (rand() < 0.2 ? R(0.1, 0.3) : 0);
      // offset origin slightly out from trunk center
      const ox = center[0] + Math.cos(a) * 0.12;
      const oz = center[2] + Math.sin(a) * 0.12;
      const oy = center[1] + R(-0.04, 0.05);
      makeFrond(v3(ox, oy, oz), a, len, wid, droop, curl, tilt, col, snowAmt);

      // Secondary smaller filler frond between main fronds for density (skip some for irregularity)
      if (rand() > 0.75) {
        const a2 = a + (Math.PI * 2 / frondCount) * R(0.35, 0.65);
        const len2 = len * R(0.55, 0.8);
        const wid2 = wid * R(0.65, 0.9);
        const droop2 = droop * R(0.85, 1.2);
        const col2 = pine(R(0.0, 1.0), dk * R(0.88, 1.0));
        const snowAmt2 = rand() < snowChance * 0.6 ? R(0.15, 0.7) : 0;
        makeFrond(v3(ox, oy - R(0.02, 0.08), oz), a2, len2, wid2, droop2, R(-0.4,0.4), tilt*0.9, col2, snowAmt2);
      }
    }

    // A few extra broken snow puffs sitting in branch crotches near trunk
    const puffCount = RI(0, 2);
    for (let k = 0; k < puffCount; k++) {
      if (rand() < 0.35 + t * 0.35) {
        const pa = tierRot + R(0, Math.PI * 2);
        const pr = radius * R(0.15, 0.45);
        const pxp = center[0] + Math.cos(pa) * pr;
        const pzp = center[2] + Math.sin(pa) * pr;
        const pyp = center[1] + R(0.02, 0.12) - droopBase * 0.1;
        makeSnowClump(v3(pxp, pyp, pzp), R(0.10, 0.22) * lerp(1.2, 0.5, t), R(0.04, 0.09), pa);
      }
    }
  }

  // --- Top leader (irregular cluster) ---
  const topY = 9.46;
  const topC = trunkCenterAt(clamp(topY / trunkH, 0, 1));
  topC[1] = topY;
  // small crown fronds pointing upward/outward
  for (let i = 0; i < 6; i++) {
    const a = (i / 6) * Math.PI * 2 + R(-0.2, 0.2);
    const len = R(0.35, 0.7);
    const wid = R(0.08, 0.14);
    const base = v3(topC[0], topY + R(-0.05, 0.1), topC[2]);
    makeFrond(base, a, len, wid, R(0.05, 0.18), R(-0.2, 0.2), 0.8, pine(R(0.2, 0.8), R(0.9, 1.05)), R(0.2, 0.7));
  }
  // central tip spike
  const tipBase = v3(topC[0], topY + 0.1, topC[2]);
  const tipTop = v3(topC[0] + R(-0.04,0.04), 10.0, topC[2] + R(-0.04,0.04));
  for (let i = 0; i < 5; i++) {
    const a0 = (i / 5) * Math.PI * 2;
    const a1 = ((i + 1) / 5) * Math.PI * 2;
    const r0 = 0.12;
    const r1 = 0.02;
    const p0 = v3(tipBase[0] + Math.cos(a0)*r0, tipBase[1], tipBase[2] + Math.sin(a0)*r0);
    const p1 = v3(tipBase[0] + Math.cos(a1)*r0, tipBase[1], tipBase[2] + Math.sin(a1)*r0);
    const p2 = v3(tipTop[0] + Math.cos((a0+a1)*0.5)*r1, tipTop[1], tipTop[2] + Math.sin((a0+a1)*0.5)*r1);
    pushTri(p0, p1, p2, pine(0.5, 0.95));
  }
  // snow cap on top tip
  makeSnowClump(v3(topC[0], 9.2, topC[2]), 0.16, 0.12, R(0, Math.PI));
  makeSnowClump(v3(topC[0] + R(-0.05,0.05), 8.7, topC[2] + R(-0.05,0.05)), 0.18, 0.08, R(0, Math.PI));

  // --- Scattered hanging needle wisps (dark underside detail) ---
  for (let i = 0; i < 18; i++) {
    const t = R(0.15, 0.85);
    const y = lerp(1.5, 7.5, t);
    const a = R(0, Math.PI * 2);
    const rad = lerp(1.6, 0.45, t) * R(0.5, 0.95);
    const c = trunkCenterAt(clamp(y / trunkH, 0, 1));
    const ox = c[0] + Math.cos(a) * rad;
    const oz = c[2] + Math.sin(a) * rad;
    const oy = y - R(0.1, 0.35);
    const len = R(0.18, 0.35);
    const w = R(0.04, 0.08);
    const col = pine(R(0.0, 0.4), R(0.6, 0.85));
    const tip = v3(ox + R(-0.05,0.05), oy - len, oz + R(-0.05,0.05));
    const l = v3(ox - Math.sin(a)*w, oy, oz + Math.cos(a)*w);
    const r = v3(ox + Math.sin(a)*w, oy, oz - Math.cos(a)*w);
    pushTri(l, tip, r, col);
  }

  const geo = new T.BufferGeometry();
  geo.setAttribute('position', new T.Float32BufferAttribute(P, 3));
  geo.setAttribute('normal', new T.Float32BufferAttribute(N, 3));
  geo.setAttribute('color', new T.Float32BufferAttribute(C, 3));
  geo.computeBoundingSphere();
  return geo;
}

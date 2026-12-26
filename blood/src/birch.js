import * as T from 'three';

export function makeBirch(seed = 1) {
  function mulberry32(a) {
    return function () {
      let t = (a += 0x6d2b79f5);
      t = Math.imul(t ^ (t >>> 15), t | 1);
      t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }
  const rng = mulberry32((seed | 0) + 0x9e3779b9);
  const rand = (a = 0, b = 1) => a + (b - a) * rng();

  const pos = [];
  const nor = [];
  const col = [];
  const idx = [];
  let triCount = 0;
  const TRI_LIMIT = 7000;

  function h3(a, b, c) {
    const x = Math.sin(a * 127.1 + b * 311.7 + c * 74.7 + (seed | 0) * 19.19) * 43758.5453123;
    return x - Math.floor(x);
  }

  function add(a, b) { return [a[0] + b[0], a[1] + b[1], a[2] + b[2]]; }
  function sub(a, b) { return [a[0] - b[0], a[1] - b[1], a[2] - b[2]]; }
  function mul(a, s) { return [a[0] * s, a[1] * s, a[2] * s]; }
  function cross(a, b) {
    return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
  }
  function len(a) { return Math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]); }
  function nrm(a) {
    const l = len(a) || 1;
    return [a[0] / l, a[1] / l, a[2] / l];
  }
  function lerp(a, b, t) { return a + (b - a) * t; }
  function clamp(x, a, b) { return x < a ? a : x > b ? b : x; }

  function ortho(d) {
    const up = Math.abs(d[1]) < 0.9 ? [0, 1, 0] : [1, 0, 0];
    let u = nrm(cross(up, d));
    let w = nrm(cross(d, u));
    return [u, w];
  }

  function barkColor(y, angle, radialY, depth, sideIndex, segIndex) {
    if (depth >= 3) {
      const t = h3(y * 3.1, sideIndex * 7.7, segIndex * 5.3);
      return [0.24 + t * 0.08, 0.17 + t * 0.05, 0.11 + t * 0.03];
    }
    const t = h3(y * 2.3, sideIndex * 13.1, segIndex * 9.7);
    const t2 = h3(y * 5.7, angle * 4.2, sideIndex * 3.3);
    let r = 0.78 + t * 0.12;
    let g = 0.76 + t * 0.11;
    let b = 0.70 + t2 * 0.10;

    const asym = Math.sin(angle * 1.7 + y * 0.25 + (seed | 0) * 0.3) * 0.03;
    r += asym;
    b -= asym * 0.5;

    const band = Math.sin(y * 4.2 + h3(sideIndex, 0.5, 1.2) * 2.0);
    const band2 = Math.sin(y * 13.0 + angle * 0.7);
    const scarGate = h3(Math.floor(y * 2.4), sideIndex * 2 + Math.floor(angle * 1.3), 7.1);
    if (band > 0.55 && band2 > 0.1 && scarGate > 0.58) {
      const darkness = 0.08 + h3(y * 9.0, sideIndex, 2.2) * 0.07;
      r = darkness;
      g = darkness * 0.95;
      b = darkness * 0.9;
    }
    const patch = h3(Math.floor(y * 1.3), Math.floor(angle * 1.8), 3.7);
    if (patch > 0.88 && band > 0.2) {
      const d = 0.12 + h3(y, sideIndex * 0.7, 9.9) * 0.08;
      r = r * 0.25 + d * 0.2;
      g = g * 0.25 + d * 0.18;
      b = b * 0.25 + d * 0.16;
    }
    const fiss = Math.sin(angle * 8.0 + h3(segIndex, 1, 1) * 6.0 + y * 0.6);
    if (fiss > 0.965) {
      r *= 0.72; g *= 0.70; b *= 0.68;
    }
    if (y > 4.2 && radialY > 0.15) {
      const snow = h3(y * 6.5, sideIndex * 4.1, segIndex * 2.9);
      if (snow > 0.82) {
        const s = (snow - 0.82) / 0.18;
        const amt = (0.25 + 0.55 * s) * clamp((y - 4.2) / 3.0, 0, 1) * clamp(radialY * 1.2, 0, 1);
        r = r + (0.94 - r) * amt;
        g = g + (0.96 - g) * amt;
        b = b + (1.00 - b) * amt;
      }
    }
    return [clamp(r, 0, 1), clamp(g, 0, 1), clamp(b, 0, 1)];
  }

  function addTube(p0, p1, r0, r1, sides, segs, depth, flareBase) {
    if (triCount >= TRI_LIMIT) return;
    const d = sub(p1, p0);
    const L = len(d);
    if (L < 0.001) return;
    const dir = mul(d, 1 / L);
    const [u, w] = ortho(dir);
    const slope = Math.atan2(r0 - r1, L);
    const ringStart = pos.length / 3;
    const ringVerts = sides + 1;

    for (let i = 0; i <= segs; i++) {
      const t = i / segs;
      const c = add(p0, mul(d, t));
      let rr = lerp(r0, r1, t);
      if (flareBase && i === 0 && depth === 0) rr *= 1.35;
      const wob = 1 + (h3(i * 2.1, depth * 3.3, (seed | 0) * 0.7) - 0.5) * 0.06 * (depth < 2 ? 1 : 0.4);
      rr *= wob;
      const y = c[1];
      for (let j = 0; j <= sides; j++) {
        const a = (j / sides) * Math.PI * 2;
        const ca = Math.cos(a);
        const sa = Math.sin(a);
        const radial = add(mul(u, ca), mul(w, sa));
        const px = c[0] + radial[0] * rr;
        const py = c[1] + radial[1] * rr;
        const pz = c[2] + radial[2] * rr;
        const nr = Math.cos(slope);
        const nd = Math.sin(slope);
        let nx = radial[0] * nr + dir[0] * nd;
        let ny = radial[1] * nr + dir[1] * nd;
        let nz = radial[2] * nr + dir[2] * nd;
        const nl = Math.sqrt(nx * nx + ny * ny + nz * nz) || 1;
        nx /= nl; ny /= nl; nz /= nl;
        const cc = barkColor(y, a, ny, depth, j, i);
        pos.push(px, py, pz);
        nor.push(nx, ny, nz);
        col.push(cc[0], cc[1], cc[2]);
      }
    }

    for (let i = 0; i < segs; i++) {
      for (let j = 0; j < sides; j++) {
        if (triCount + 2 > TRI_LIMIT) return;
        const a = ringStart + i * ringVerts + j;
        const b = a + ringVerts;
        const c = b + 1;
        const d2 = a + 1;
        idx.push(a, b, d2);
        idx.push(d2, b, c);
        triCount += 2;
      }
    }
  }

  function addCap(center, dir, radius, sides, depth, inward) {
    if (triCount >= TRI_LIMIT || radius <= 0.001) return;
    const [u, w] = ortho(dir);
    const centerIndex = pos.length / 3;
    const n = inward ? mul(dir, -1) : dir;
    const cc = depth >= 3 ? [0.28, 0.2, 0.14] : [0.72, 0.69, 0.63];
    pos.push(center[0], center[1], center[2]);
    nor.push(n[0], n[1], n[2]);
    col.push(cc[0], cc[1], cc[2]);
    const start = pos.length / 3;
    for (let j = 0; j <= sides; j++) {
      const a = (j / sides) * Math.PI * 2;
      const ca = Math.cos(a);
      const sa = Math.sin(a);
      const p = add(center, add(mul(u, ca * radius), mul(w, sa * radius)));
      pos.push(p[0], p[1], p[2]);
      nor.push(n[0], n[1], n[2]);
      const c2 = depth >= 3 ? [0.26, 0.18, 0.12] : barkColor(center[1], a, n[1], depth, j, 0);
      col.push(c2[0], c2[1], c2[2]);
    }
    for (let j = 0; j < sides; j++) {
      if (triCount + 1 > TRI_LIMIT) return;
      const a = start + j;
      const b = start + j + 1;
      if (inward) idx.push(centerIndex, b, a);
      else idx.push(centerIndex, a, b);
      triCount += 1;
    }
  }

  function grow(origin, direction, length, r0, r1, sides, segs, depth, opts) {
    if (triCount >= TRI_LIMIT || length < 0.08 || r0 < 0.004) return;
    const dir0 = nrm(direction);
    let p = origin.slice();
    let d = dir0.slice();
    const steps = Math.max(1, segs);
    const segLen = length / steps;
    let prevR = r0;
    let first = true;

    for (let i = 0; i < steps; i++) {
      if (triCount >= TRI_LIMIT) return;
      const t1 = (i + 1) / steps;
      const nextR = lerp(r0, r1, t1);
      const sway = depth === 0 ? 0.03 : depth < 3 ? 0.08 : 0.14;
      d = nrm([
        d[0] + (h3(i, depth, 1.1 + length) - 0.5) * sway,
        d[1] + (depth === 0 ? 0.02 : 0.01),
        d[2] + (h3(i, depth, 2.2 + length) - 0.5) * sway,
      ]);
      if (depth <= 1) d[1] = Math.abs(d[1]) * 0.9 + 0.25;
      d = nrm(d);
      const p2 = add(p, mul(d, segLen));
      addTube(p, p2, prevR, nextR, sides, 1, depth, first && !!opts.flareBase);
      first = false;

      if (depth <= 3) {
        const spawnChance = depth === 0 ? (i >= 4 ? 0.85 : 0.12) : depth === 1 ? 0.48 : depth === 2 ? 0.37 : 0.25;
        if (h3(i * 7.3, depth * 11.1, length * 3.7) < spawnChance) {
          const count = depth === 0 ? (i > 5 ? 2 : 1) : depth === 1 ? (h3(i, depth, 5.5) > 0.6 ? 2 : 1) : 1;
          for (let s = 0; s < count; s++) {
            if (triCount >= TRI_LIMIT) break;
            const az = h3(i * 3.1 + s * 9.2, depth * 4.7, length * 1.3) * Math.PI * 2;
            const upBias = depth === 0 ? 0.55 : depth === 1 ? 0.45 : depth === 2 ? 0.28 : 0.18;
            const out = depth === 0 ? rand(0.35, 0.75) : depth === 1 ? rand(0.45, 0.9) : rand(0.55, 1.0);
            const side = nrm([Math.cos(az) * out, upBias + rand(-0.05, 0.35), Math.sin(az) * out]);
            const blend = depth === 0 ? 0.45 : depth === 1 ? 0.35 : 0.25;
            let cd = nrm([side[0] * (1 - blend) + d[0] * blend, side[1] * (1 - blend) + d[1] * blend * 0.6, side[2] * (1 - blend) + d[2] * blend]);
            if (cd[1] < 0.15) cd[1] = 0.15 + rand(0, 0.2);
            cd = nrm(cd);
            const childLen = length * (depth === 0 ? rand(0.55, 0.78) : depth === 1 ? rand(0.5, 0.72) : depth === 2 ? rand(0.45, 0.68) : rand(0.4, 0.65));
            const childR0 = nextR * (depth === 0 ? 0.72 : 0.68);
            const childR1 = Math.max(0.004, childR0 * (depth >= 2 ? 0.25 : 0.35));
            const childSides = depth === 0 ? 6 : depth === 1 ? 5 : depth === 2 ? 4 : 3;
            const childSegs = depth === 0 ? 5 : depth === 1 ? 4 : depth === 2 ? 3 : 2;
            grow(add(p2, mul(cd, nextR * 0.2)), cd, childLen, childR0, childR1, childSides, childSegs, depth + 1, {});
          }
        }
      }

      if (depth >= 2 && depth < 4) {
        const twigChance = depth === 2 ? 0.25 : depth === 3 ? 0.55 : 0.35;
        if (h3(i * 17.1, depth * 5.9, length * 8.3) < twigChance) {
          const nTw = depth >= 3 ? (h3(i, 9.2, depth) > 0.5 ? 2 : 1) : 1;
          for (let s = 0; s < nTw; s++) {
            if (triCount >= TRI_LIMIT) break;
            const az = h3(i * 2.7 + s * 5.1, depth * 8.2, 4.4) * Math.PI * 2;
            const up = rand(0.0, 0.55);
            const out = rand(0.6, 1.1);
            let td = nrm([Math.cos(az) * out + d[0] * 0.3, up + d[1] * 0.35, Math.sin(az) * out + d[2] * 0.3]);
            if (td[1] < -0.1) td[1] = -0.1 + rand(0, 0.2);
            td = nrm(td);
            const tl = length * rand(0.25, 0.45) * (depth >= 3 ? 0.8 : 1.0);
            const tr0 = nextR * 0.55;
            const tr1 = 0.004;
            grow(p2, td, Math.max(0.12, tl), Math.max(0.006, tr0), tr1, 3, 2, Math.min(4, depth + 1), {});
          }
        }
      }

      p = p2;
      prevR = nextR;
    }

    addCap(p, d, prevR, sides, depth, false);
  }

  addCap([0, 0, 0], [0, -1, 0], 0.22, 8, 0, false);

  const leanX = (h3(1, 2, 3) - 0.5) * 0.18;
  const leanZ = (h3(4, 5, 6) - 0.5) * 0.18;
  grow([0, 0, 0], nrm([leanX, 1.0, leanZ]), 4.8, 0.24, 0.13, 8, 8, 0, { flareBase: true });

  const forkA = nrm([0.55 + rand(-0.1, 0.2), 0.75 + rand(0, 0.15), -0.25 + rand(-0.15, 0.15)]);
  grow([leanX * 1.2, 2.2, leanZ * 1.2], forkA, 3.6, 0.11, 0.03, 6, 5, 1, {});

  const forkB = nrm([-0.45 + rand(-0.15, 0.1), 0.82 + rand(0, 0.1), 0.5 + rand(-0.1, 0.2)]);
  grow([leanX * 1.8, 3.1, leanZ * 1.8], forkB, 3.2, 0.095, 0.025, 6, 5, 1, {});

  const forkC = nrm([0.1 + rand(-0.2, 0.2), 1.0, 0.05 + rand(-0.2, 0.2)]);
  grow([leanX * 3.2, 4.6, leanZ * 3.2], forkC, 4.4, 0.1, 0.02, 6, 6, 1, {});

  const forkD = nrm([-0.2 + rand(-0.15, 0.15), 1.0, -0.15 + rand(-0.15, 0.15)]);
  grow([leanX * 2.5 + 0.15, 5.2, leanZ * 2.5 - 0.1], forkD, 3.8, 0.065, 0.008, 5, 5, 2, {});

  const forkE = nrm([0.85, 0.55, 0.15 + rand(-0.2, 0.2)]);
  grow([leanX * 1.5 + 0.05, 2.8, leanZ * 1.5], forkE, 2.4, 0.07, 0.015, 5, 4, 2, {});

  const geom = new T.BufferGeometry();
  geom.setAttribute('position', new T.Float32BufferAttribute(pos, 3));
  geom.setAttribute('normal', new T.Float32BufferAttribute(nor, 3));
  geom.setAttribute('color', new T.Float32BufferAttribute(col, 3));
  geom.setIndex(idx);
  geom.computeBoundingSphere();
  return geom;
}

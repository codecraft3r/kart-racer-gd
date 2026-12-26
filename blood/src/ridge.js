import * as T from 'three';

// Seeded PRNG (mulberry32) for deterministic ridge layout and detail.
function mulberry32(seed) {
  let s = seed >>> 0;
  return function rand() {
    s += 0x6d2b79f5;
    let t = Math.imul(s ^ (s >>> 15), 1 | s);
    t ^= t + Math.imul(t ^ (t >>> 7), 61 | t);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

function clamp(v, lo, hi) {
  return v < lo ? lo : v > hi ? hi : v;
}

function lerp(a, b, t) {
  return a + (b - a) * t;
}

function smoothstep(e0, e1, x) {
  const t = clamp((x - e0) / (e1 - e0), 0, 1);
  return t * t * (3 - 2 * t);
}

// Hash-based 2D value noise returning [0,1).
function hash2(x, y, seed) {
  const n = Math.sin(x * 127.1 + y * 311.7 + seed * 0.137) * 43758.5453123;
  return n - Math.floor(n);
}

function valueNoise2(x, y, seed) {
  const ix = Math.floor(x);
  const iy = Math.floor(y);
  const fx = x - ix;
  const fy = y - iy;
  const ux = fx * fx * (3 - 2 * fx);
  const uy = fy * fy * (3 - 2 * fy);
  const a = hash2(ix, iy, seed);
  const b = hash2(ix + 1, iy, seed);
  const c = hash2(ix, iy + 1, seed);
  const d = hash2(ix + 1, iy + 1, seed);
  return lerp(lerp(a, b, ux), lerp(c, d, ux), uy);
}

function fbm(x, y, seed, octaves, lac, gain) {
  let sum = 0;
  let amp = 0.5;
  let freq = 1;
  let norm = 0;
  for (let i = 0; i < octaves; i++) {
    sum += amp * valueNoise2(x * freq, y * freq, seed + i * 19.7);
    norm += amp;
    amp *= gain;
    freq *= lac;
  }
  return sum / (norm || 1);
}

// Ridged multifractal for sharp alpine ridgelines.
function ridged(x, y, seed, octaves) {
  let sum = 0;
  let amp = 0.55;
  let freq = 1;
  let prev = 1;
  let norm = 0;
  for (let i = 0; i < octaves; i++) {
    let n = valueNoise2(x * freq, y * freq, seed + i * 31.3);
    n = 1 - Math.abs(n * 2 - 1);
    n = n * n;
    sum += n * amp * prev;
    norm += amp;
    prev = n;
    amp *= 0.58;
    freq *= 2.05;
  }
  return sum / (norm || 1);
}

// Bake aerial perspective into a color (muted, cooler, lighter with distance).
function applyAerial(r, g, b, dist, maxDist) {
  const t = smoothstep(220, maxDist, dist);
  // Haze color: cool muted blue-grey.
  const hr = 0.62;
  const hg = 0.69;
  const hb = 0.78;
  // Desaturate slightly and lift toward haze.
  const lum = r * 0.299 + g * 0.587 + b * 0.114;
  const desat = 0.35 * t;
  let rr = lerp(r, lum, desat);
  let gg = lerp(g, lum, desat);
  let bb = lerp(b, lum, desat);
  rr = lerp(rr, hr, t * 0.62);
  gg = lerp(gg, hg, t * 0.62);
  bb = lerp(bb, hb, t * 0.65);
  return [rr, gg, bb];
}

function buildPeakGeometry(opts) {
  const {
    baseRadius,
    height,
    radialSeg,
    heightSeg,
    seed,
    skewX,
    skewZ,
    peakJitter,
  } = opts;

  // Body grid: (heightSeg+1) rings * (radialSeg+1) verts, plus a base cap center and edge ring.
  const ringVerts = radialSeg + 1;
  const bodyVerts = (heightSeg + 1) * ringVerts;
  const capCenterIndex = bodyVerts;
  const capEdgeStart = bodyVerts + 1;
  const totalVerts = bodyVerts + 1 + ringVerts;

  const positions = new Float32Array(totalVerts * 3);
  const colors = new Float32Array(totalVerts * 3);

  // Wind direction in XZ (normalized). Windward faces are scoured to rock; lee holds snow.
  const windX = -0.94;
  const windZ = -0.34;

  // First pass: displaced positions.
  for (let iy = 0; iy <= heightSeg; iy++) {
    const v = iy / heightSeg; // 0 at base, 1 at tip
    const yBase = v * height;

    // Taper profile: wide base, narrow tip, with a slight shoulder.
    const taper = Math.pow(1 - v, .84);
    const shoulder = 1 + 0.08 * Math.sin(v * Math.PI * 1.2);

    for (let ix = 0; ix <= radialSeg; ix++) {
      const u = ix / radialSeg;
      const ang = u * Math.PI * 2;

      // Base radius varies by angle to form ridges/spurs.
      const spur = 0.72 + 0.28 * Math.pow(Math.abs(Math.sin(ang * 2 + seed * 0.7)), 1.6);
      const spur2 = 0.82 + 0.18 * Math.pow(Math.abs(Math.sin(ang * 3 + 1.3 + seed * 1.1)), 1.3);
      const lobe = 0.88 + 0.12 * valueNoise2(Math.cos(ang) * 2.2, Math.sin(ang) * 2.2, seed + 7);

      const rBase = baseRadius * taper * shoulder * spur * spur2 * lobe;

      // Fractal displacement: stronger on mid/upper slopes for crags.
      const freqA = 2.4;
      const freqB = 5.5;
      const nA = ridged(Math.cos(ang) * freqA + seed * 3, v * 3.2, seed + 10, 4);
      const nB = fbm(Math.cos(ang) * freqB + v * 4.0, Math.sin(ang) * freqB, seed + 33, 3, 2.1, 0.55);
      const jag = (nA * 0.72 + nB * 0.28);
      // Displacement amplitude tapers toward tip and base.
      const amp = baseRadius * (0.50 * Math.pow(1 - v, 0.7) + 0.06);
      const radialDisp = (jag - 0.48) * amp;

      // Vertical crag displacement.
      const yDisp = (nB - 0.5) * height * 0.185 * (1 - Math.abs(v - 0.55) * 0.8);

      // Slight lean/skew for a windswept, asymmetric silhouette.
      const lean = v * v;
      const sx = skewX * lean + peakJitter * (fbm(v * 2.1, seed * 0.1, seed + 55, 2, 2, 0.5) - 0.5) * 10 * v;
      const sz = skewZ * lean + peakJitter * (fbm(v * 2.1 + 9, seed * 0.1, seed + 77, 2, 2, 0.5) - 0.5) * 10 * v;

      // Collapse tip to a sharp point with a tiny jagged offset.
      const tipPinch = v > 0.92 ? 1 - Math.pow((v - 0.92) / 0.08, 1.6) : 1;
      const r = Math.max(0, (rBase + radialDisp) * tipPinch);

      let x = Math.cos(ang) * r + sx;
      let z = Math.sin(ang) * r + sz;
      let y = yBase + yDisp;

      // Ensure tip ends near the peak height.
      if (iy === heightSeg) {
        x = skewX + (fbm(seed * 1.3, 0.5, seed + 99, 2, 2, 0.5) - 0.5) * 2.0;
        z = skewZ + (fbm(seed * 1.7, 1.5, seed + 111, 2, 2, 0.5) - 0.5) * 2.0;
        y = height + (fbm(seed * 2.1, 2.5, seed + 123, 2, 2, 0.5) - 0.5) * 1.5;
      }

      const idx = iy * ringVerts + ix;
      positions[idx * 3] = x;
      positions[idx * 3 + 1] = y;
      positions[idx * 3 + 2] = z;
    }
  }

  // Base cap center and edge ring.
  positions[capCenterIndex * 3] = 0;
  positions[capCenterIndex * 3 + 1] = -height * 0.02;
  positions[capCenterIndex * 3 + 2] = 0;
  for (let ix = 0; ix <= radialSeg; ix++) {
    const src = ix; // base ring iy=0
    const dst = capEdgeStart + ix;
    positions[dst * 3] = positions[src * 3];
    positions[dst * 3 + 1] = 0;
    positions[dst * 3 + 2] = positions[src * 3 + 2];
  }

  // Indices.
  const bodyQuads = heightSeg * radialSeg;
  const capTris = radialSeg;
  const indexCount = bodyQuads * 6 + capTris * 3;
  const indices = indexCount > 65535 ? new Uint32Array(indexCount) : new Uint16Array(indexCount);
  let w = 0;
  for (let iy = 0; iy < heightSeg; iy++) {
    for (let ix = 0; ix < radialSeg; ix++) {
      const a = iy * ringVerts + ix;
      const b = a + 1;
      const c = a + ringVerts;
      const d = c + 1;
      indices[w++] = a; indices[w++] = c; indices[w++] = b;
      indices[w++] = b; indices[w++] = c; indices[w++] = d;
    }
  }
  for (let ix = 0; ix < radialSeg; ix++) {
    const a = capEdgeStart + ix;
    const b = capEdgeStart + ix + 1;
    indices[w++] = capCenterIndex;
    indices[w++] = b;
    indices[w++] = a;
  }

  const geom = new T.BufferGeometry();
  geom.setAttribute('position', new T.BufferAttribute(positions, 3));
  geom.setIndex(new T.BufferAttribute(indices, 1));
  geom.computeVertexNormals();

  // Vertex colors: rock/snow by slope, altitude, wind exposure, with baked aerial perspective.
  const normals = geom.getAttribute('normal');
  const originX = opts.worldX || 0;
  const originZ = opts.worldZ || 0;

  for (let i = 0; i < totalVerts; i++) {
    const x = positions[i * 3];
    const y = positions[i * 3 + 1];
    const z = positions[i * 3 + 2];
    const nx = normals.getX(i);
    const ny = normals.getY(i);
    const nz = normals.getZ(i);

    // Slope: 1 = flat/upward, 0 = vertical cliff.
    const slope = clamp(ny, 0, 1);

    // Altitude factor (0 base, 1 tip).
    const alt = clamp(y / (height || 1), 0, 1);

    // Crag noise for color breakup.
    const cn = fbm(x * 0.08 + seed, z * 0.08 - seed * 0.3, seed + 200, 3, 2.2, 0.55);
    const cn2 = fbm(x * 0.22 + y * 0.05, z * 0.22, seed + 260, 2, 2.3, 0.5);

    // Wind exposure: faces pointing into wind are scoured (more rock), lee faces hold snow.
    const windFace = nx * windX + nz * windZ; // >0 means facing into wind
    const lee = clamp(-windFace * 0.5 + 0.5, 0, 1);

    // Snow amount: prefers high altitude, flatter slopes, lee side.
    let snow = smoothstep(0.32, 0.78, alt) * smoothstep(0.25, 0.78, slope);
    snow *= lerp(0.55, 1.15, lee);
    // Patchy snow breakup.
    snow *= lerp(0.75, 1.2, cn);
    // Steep cliffs shed snow.
    snow *= smoothstep(0.18, 0.45, slope);
    // Windward scour.
    snow -= smoothstep(0.55, 0.95, windFace) * 0.25 * (1 - alt * 0.5);
    // Extra snow near very top ridgelines in patches.
    snow += smoothstep(0.82, 0.98, alt) * smoothstep(0.35, 0.75, slope) * 0.25 * cn2;
    snow = clamp(snow, 0, 1);

    // Rock colors (cold blue-grey to warmer brown-grey).
    const rockDark = [0.22, 0.24, 0.28];
    const rockMid = [0.40, 0.41, 0.44];
    const rockWarm = [0.50, 0.46, 0.42]; // slight warmth on sun-kissed faces
    const sun = clamp(nx * 0.35 + ny * 0.75 - nz * 0.15, 0, 1);
    let rr = lerp(rockDark[0], rockMid[0], cn);
    let rg = lerp(rockDark[1], rockMid[1], cn);
    let rb = lerp(rockDark[2], rockMid[2], cn);
    rr = lerp(rr, rockWarm[0], sun * 0.45 * (1 - alt * 0.4));
    rg = lerp(rg, rockWarm[1], sun * 0.35 * (1 - alt * 0.4));
    rb = lerp(rb, rockWarm[2], sun * 0.20 * (1 - alt * 0.4));
    // Crevice darkening.
    const crevice = smoothstep(0.55, 0.75, 1 - slope) * (0.6 + 0.4 * (1 - cn2));
    rr *= 1 - crevice * 0.35;
    rg *= 1 - crevice * 0.35;
    rb *= 1 - crevice * 0.32;

    // Snow colors: shadowed snow is cold blue, lit snow has peach highlight.
    const snowShadow = [0.63, 0.72, 0.84];
    const snowMid = [0.84, 0.87, 0.92];
    const snowPeach = [0.96, 0.87, 0.80];
    let sr = lerp(snowShadow[0], snowMid[0], sun);
    let sg = lerp(snowShadow[1], snowMid[1], sun);
    let sb = lerp(snowShadow[2], snowMid[2], sun);
    // Peach highlight on sun-facing upper snow.
    const peach = smoothstep(0.55, 0.95, sun) * smoothstep(0.45, 0.9, alt);
    sr = lerp(sr, snowPeach[0], peach * 0.55);
    sg = lerp(sg, snowPeach[1], peach * 0.45);
    sb = lerp(sb, snowPeach[2], peach * 0.35);
    // Subsurface/blue shadow in less-lit snow.
    const blueShadow = (1 - sun) * smoothstep(0.3, 0.8, alt);
    sr = lerp(sr, 0.58, blueShadow * 0.18);
    sg = lerp(sg, 0.68, blueShadow * 0.12);
    sb = lerp(sb, 0.82, blueShadow * 0.22);

    // Blend rock and snow.
    let cr = lerp(rr, sr, snow);
    let cg = lerp(rg, sg, snow);
    let cb = lerp(rb, sb, snow);

    // Subtle vertical darkening near base for grounding.
    const baseDark = smoothstep(0.0, 0.18, alt);
    cr *= lerp(0.72, 1.0, baseDark);
    cg *= lerp(0.74, 1.0, baseDark);
    cb *= lerp(0.80, 1.0, baseDark);

    // Aerial perspective baked from world-space distance.
    const wx = x + originX;
    const wz = z + originZ;
    const dist = Math.sqrt(wx * wx + wz * wz);
    const [ar, ag, ab] = applyAerial(cr, cg, cb, dist, 620);

    const ci = i * 3;
    colors[ci] = clamp(ar, 0, 1);
    colors[ci + 1] = clamp(ag, 0, 1);
    colors[ci + 2] = clamp(ab, 0, 1);
  }

  geom.setAttribute('color', new T.BufferAttribute(colors, 3));
  geom.computeBoundingSphere();
  return geom;
}

function buildRidgeConnector(opts) {
  // A low jagged ridge between two points, used to connect peaks into a range.
  const { x1, z1, x2, z2, baseWidth, height, seed } = opts;
  const dx = x2 - x1;
  const dz = z2 - z1;
  const len = Math.sqrt(dx * dx + dz * dz) || 1;
  const nx = -dz / len;
  const nz = dx / len;

  const alongSeg = 18;
  const acrossSeg = 6;
  const rowVerts = acrossSeg + 1;
  const totalVerts = (alongSeg + 1) * rowVerts;
  const positions = new Float32Array(totalVerts * 3);
  const colors = new Float32Array(totalVerts * 3);

  const windX = -0.94;
  const windZ = -0.34;

  for (let i = 0; i <= alongSeg; i++) {
    const u = i / alongSeg;
    const px = x1 + dx * u;
    const pz = z1 + dz * u;
    // Ridge height profile along length.
    const arch = Math.sin(u * Math.PI);
    const jag = ridged(u * 4.5, seed * 0.2, seed + 40, 3);
    const crestH = height * (0.35 + 0.65 * arch) * (0.7 + 0.35 * jag);

    for (let j = 0; j <= acrossSeg; j++) {
      const v = j / acrossSeg; // 0..1 across width
      const side = v * 2 - 1; // -1..1
      const w = baseWidth * (0.7 + 0.3 * arch);
      const ox = nx * side * w;
      const oz = nz * side * w;
      // Height falls off toward sides, with rocky roughness.
      const sideFall = 1 - Math.pow(Math.abs(side), 1.7);
      const rough = fbm(u * 6 + side * 2, seed * 0.13 + j, seed + 90, 3, 2.1, 0.55);
      const y = Math.max(0, crestH * sideFall * (0.75 + 0.35 * rough) + (rough - 0.5) * 4 * sideFall);

      const idx = i * rowVerts + j;
      positions[idx * 3] = px + ox;
      positions[idx * 3 + 1] = y;
      positions[idx * 3 + 2] = pz + oz;
    }
  }

  const quadCount = alongSeg * acrossSeg;
  const indices = new Uint16Array(quadCount * 6);
  let wIdx = 0;
  for (let i = 0; i < alongSeg; i++) {
    for (let j = 0; j < acrossSeg; j++) {
      const a = i * rowVerts + j;
      const b = a + 1;
      const c = a + rowVerts;
      const d = c + 1;
      indices[wIdx++] = a; indices[wIdx++] = c; indices[wIdx++] = b;
      indices[wIdx++] = b; indices[wIdx++] = c; indices[wIdx++] = d;
    }
  }

  const geom = new T.BufferGeometry();
  geom.setAttribute('position', new T.BufferAttribute(positions, 3));
  geom.setIndex(new T.BufferAttribute(indices, 1));
  geom.computeVertexNormals();

  const normals = geom.getAttribute('normal');
  for (let i = 0; i < totalVerts; i++) {
    const x = positions[i * 3];
    const y = positions[i * 3 + 1];
    const z = positions[i * 3 + 2];
    const ny = clamp(normals.getY(i), 0, 1);
    const nxx = normals.getX(i);
    const nzz = normals.getZ(i);
    const alt = clamp(y / (height || 1), 0, 1);
    const slope = ny;
    const cn = fbm(x * 0.06 + seed, z * 0.06, seed + 210, 3, 2.1, 0.55);
    const sun = clamp(nxx * 0.35 + ny * 0.75 - nzz * 0.15, 0, 1);
    const windFace = nxx * windX + nzz * windZ;
    const lee = clamp(-windFace * 0.5 + 0.5, 0, 1);

    let snow = smoothstep(0.45, 0.85, alt) * smoothstep(0.3, 0.8, slope);
    snow *= lerp(0.6, 1.1, lee) * lerp(0.8, 1.15, cn);
    snow *= smoothstep(0.2, 0.5, slope);
    snow = clamp(snow, 0, 1);

    const rockR = lerp(0.26, 0.44, cn) + sun * 0.05;
    const rockG = lerp(0.27, 0.43, cn) + sun * 0.03;
    const rockB = lerp(0.31, 0.46, cn) - sun * 0.01;

    const sr = lerp(0.68, 0.92, sun) + 0.08 * smoothstep(0.6, 1, sun);
    const sg = lerp(0.74, 0.88, sun);
    const sb = lerp(0.84, 0.88, sun);

    let cr = lerp(rockR, sr, snow);
    let cg = lerp(rockG, sg, snow);
    let cb = lerp(rockB, sb, snow);

    const dist = Math.sqrt(x * x + z * z);
    const [ar, ag, ab] = applyAerial(cr, cg, cb, dist, 620);

    const ci = i * 3;
    colors[ci] = clamp(ar, 0, 1);
    colors[ci + 1] = clamp(ag, 0, 1);
    colors[ci + 2] = clamp(ab, 0, 1);
  }

  geom.setAttribute('color', new T.BufferAttribute(colors, 3));
  geom.computeBoundingSphere();
  return geom;
}

export function makeRidge() {
  const group = new T.Group();
  group.name = 'Ridge';

  const seed = 20260325;
  const rand = mulberry32(seed);

  // Shared material: vertex colors, no fog (aerial perspective baked into colors).
  const mat = new T.MeshStandardMaterial({
    vertexColors: true,
    roughness: 0.92,
    metalness: 0.02,
    flatShading: false,
    fog: false,
  });

  // Define peaks around the camera XZ origin at radius 320-510.
  // Angle convention: theta=0 points to +Z, theta=PI/2 points to +X (left when looking +Z).
  const peaks = [];

  // Dominant peak: towards +Z, slightly left (positive X), highest ~126.
  peaks.push({
    theta: 0.055,
    radius: 430,
    height: 146,
    baseRadius: 179,
    radialSeg: 72,
    heightSeg: 36,
    skewX: 8,
    skewZ: 6,
    peakJitter: 1.0,
    seed: seed + 1,
  });

  // Supporting major peaks near the dominant one to form a massif.
  peaks.push({
    theta: -0.32,
    radius: 395,
    height: 98,
    baseRadius: 96,
    radialSeg: 56,
    heightSeg: 28,
    skewX: -10,
    skewZ: 4,
    peakJitter: 1.0,
    seed: seed + 2,
  });
  peaks.push({
    theta: 0.52,
    radius: 465,
    height: 92,
    baseRadius: 90,
    radialSeg: 52,
    heightSeg: 26,
    skewX: 12,
    skewZ: -5,
    peakJitter: 1.0,
    seed: seed + 3,
  });

  // Remaining peaks distributed around the full circle.
  const peakCount = 23;
  for (let i = 0; i < peakCount - 3; i++) {
    // Distribute around circle but avoid clustering too tightly on dominant.
    let t = (i / (peakCount - 3)) * Math.PI * 2 + 0.9;
    // Add jitter.
    t += (rand() - 0.5) * 0.28;
    const r = 330 + rand() * 170; // 330..500
    // Keep some variation; make peaks facing forward slightly taller on average.
    const facingForward = Math.cos(t); // 1 when near +Z
    const hBase = 52 + rand() * 38;
    const h = hBase + facingForward * 10;
    const br = 58 + rand() * 34 + h * 0.18;
    const detail = h > 78 ? 1 : 0;
    peaks.push({
      theta: t,
      radius: clamp(r, 320, 510),
      height: clamp(h, 44, 104),
      baseRadius: br,
      radialSeg: detail ? 48 : 40,
      heightSeg: detail ? 24 : 20,
      skewX: (rand() - 0.5) * 18,
      skewZ: (rand() - 0.5) * 18,
      peakJitter: 0.8 + rand() * 0.6,
      seed: seed + 10 + i * 7,
    });
  }

  for(let i=0;i<11;i++)peaks.push({...peaks[0],theta: -.54+.096*i+rand()*.037,radius:354+rand()*102,height:57+rand()*57,baseRadius:90+rand()*44,radialSeg:42,heightSeg:28,seed:547+i*43})
  let totalTris = 0;

  for (let i = 0; i < peaks.length; i++) {
    const p = peaks[i];
    const x = Math.sin(p.theta) * p.radius;
    const z = Math.cos(p.theta) * p.radius;

    const geom = buildPeakGeometry({
      baseRadius: p.baseRadius,
      height: p.height,
      radialSeg: p.radialSeg,
      heightSeg: p.heightSeg,
      seed: p.seed,
      skewX: p.skewX,
      skewZ: p.skewZ,
      peakJitter: p.peakJitter,
      worldX: x,
      worldZ: z,
    });

    const mesh = new T.Mesh(geom, mat);
    mesh.name = i === 0 ? 'RidgePeakDominant' : ('RidgePeak_' + i);
    mesh.position.set(x, 0, z);
    // Slight random yaw so ridges don't align unnaturally.
    mesh.rotation.y = (mulberry32(p.seed + 999)() - 0.5) * 1.2;
    mesh.frustumCulled = true;
    group.add(mesh);

    const idx = geom.getIndex();
    totalTris += idx ? idx.count / 3 : 0;
  }

  // Add ridge connectors between nearby peaks to form a continuous range.
  const connectors = [
    { a: 0, b: 1, width: 42, height: 38 },
    { a: 0, b: 2, width: 38, height: 34 },
    { a: 1, b: 3, width: 30, height: 24 },
    { a: 2, b: 5, width: 30, height: 24 },
    { a: 4, b: 7, width: 26, height: 20 },
    { a: 6, b: 9, width: 26, height: 20 },
    { a: 10, b: 12, width: 24, height: 18 },
    { a: 14, b: 16, width: 24, height: 18 },
  ];

  for (let i = 0; i < connectors.length; i++) {
    const c = connectors[i];
    const pa = peaks[c.a];
    const pb = peaks[c.b];
    if (!pa || !pb) continue;
    const ax = Math.sin(pa.theta) * pa.radius;
    const az = Math.cos(pa.theta) * pa.radius;
    const bx = Math.sin(pb.theta) * pb.radius;
    const bz = Math.cos(pb.theta) * pb.radius;

    // Pull connector endpoints slightly toward each other to sit between peaks.
    const t0 = 0.18;
    const t1 = 0.82;
    const x1 = lerp(ax, bx, t0);
    const z1 = lerp(az, bz, t0);
    const x2 = lerp(ax, bx, t1);
    const z2 = lerp(az, bz, t1);

    const geom = buildRidgeConnector({
      x1, z1, x2, z2,
      baseWidth: c.width,
      height: c.height,
      seed: seed + 500 + i * 17,
    });

    const mesh = new T.Mesh(geom, mat);
    mesh.name = 'RidgeConnector_' + i;
    mesh.frustumCulled = true;
    group.add(mesh);

    const idx = geom.getIndex();
    totalTris += idx ? idx.count / 3 : 0;
  }

  // Metadata for diagnostics (no runtime cost).
  group.userData.triangleCount = Math.round(totalTris);
  group.userData.seed = seed;

  return group;
}

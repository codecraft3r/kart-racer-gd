import * as THREE from 'three';

export function makePowder(scene) {
  const MAX_SNOW = 160;
  const MAX_KICK = 96;
  const TRAIL_MAX = 72;
  const TRAIL_FADE = 0.55;
  const TRAIL_WIDTH = 0.22;
  const REAR = 0.92;
  const HALF = 0.49;
  const Y_TRACK = 0.025;

  const tmpM = new THREE.Matrix4();
  const tmpQ = new THREE.Quaternion();
  const tmpS = new THREE.Vector3(1, 1, 1);
  const tmpP = new THREE.Vector3();
  const zeroS = new THREE.Vector3(0, 0, 0);
  const up = new THREE.Vector3(0, 1, 0);

  function rand(a, b) { return a + Math.random() * (b - a); }

  // Snowfall: sparse subtle motes in a volume around the player.
  const snowGeo = new THREE.SphereGeometry(0.032, 5, 4);
  const snowMat = new THREE.MeshBasicMaterial({
    color: 0xf4f8ff,
    transparent: true,
    opacity: 0.55,
    depthWrite: false
  });
  const snow = new THREE.InstancedMesh(snowGeo, snowMat, MAX_SNOW);
  snow.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
  snow.frustumCulled = false;
  snow.renderOrder = 2;
  scene.add(snow);

  const snowP = [];
  for (let i = 0; i < MAX_SNOW; i++) {
    snowP.push({
      x: rand(-12, 12), y: rand(0.2, 6.5), z: rand(-12, 12),
      vy: rand(0.35, 0.8), vx: rand(-0.12, 0.12), vz: rand(-0.08, 0.08),
      phase: rand(0, Math.PI * 2), s: rand(0.6, 1.25)
    });
  }

  function seedSnow(cx, cz) {
    for (let i = 0; i < MAX_SNOW; i++) {
      const p = snowP[i];
      p.x = cx + rand(-12, 12);
      p.y = rand(0.2, 6.5);
      p.z = cz + rand(-12, 12);
    }
  }

  function hideMesh(mesh, count) {
    tmpM.compose(tmpP.set(0, -999, 0), tmpQ.identity(), zeroS);
    for (let i = 0; i < count; i++) mesh.setMatrixAt(i, tmpM);
    mesh.instanceMatrix.needsUpdate = true;
  }

  // Tire kick-up: small pooled puffs behind rear wheels.
  const kickGeo = new THREE.SphereGeometry(0.05, 4, 3);
  const kickMat = new THREE.MeshBasicMaterial({
    color: 0xeaf2fb,
    transparent: true,
    opacity: 0.42,
    depthWrite: false
  });
  const kick = new THREE.InstancedMesh(kickGeo, kickMat, MAX_KICK);
  kick.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
  kick.frustumCulled = false;
  kick.renderOrder = 3;
  scene.add(kick);

  const kickP = [];
  for (let i = 0; i < MAX_KICK; i++) {
    kickP.push({ x: 0, y: -999, z: 0, vx: 0, vy: 0, vz: 0, life: 0, max: 1, s: 1 });
  }
  let kickCursor = 0;
  let kickAcc = 0;

  function spawnKick(x, y, z, fx, fz, speed, drift, boost) {
    const p = kickP[kickCursor];
    kickCursor = (kickCursor + 1) % MAX_KICK;
    const side = rand(-0.18, 0.18);
    const back = rand(0.1, 0.5);
    const power = 0.6 + speed * 0.015 + (drift ? 0.7 : 0) + (boost ? 0.35 : 0);
    p.x = x - fx * back + side * fz * 0.4;
    p.y = y + rand(0.02, 0.12);
    p.z = z - fz * back - side * fx * 0.4;
    p.vx = -fx * rand(0.1, 0.5) * power + rand(-0.6, 0.6) + (drift ? rand(-0.8, 0.8) : 0);
    p.vy = rand(0.35, 1.0) * power;
    p.vz = -fz * rand(0.1, 0.5) * power + rand(-0.6, 0.6) + (drift ? rand(-0.8, 0.8) : 0);
    p.max = rand(0.35, 0.75);
    p.life = p.max;
    p.s = rand(0.5, 1.1) * (0.8 + (drift ? 0.35 : 0));
  }

  // Twin dark snow tire grooves: one batched ribbon mesh for both wheels.
  const maxVerts = (TRAIL_MAX - 1) * 6 * 2;
  const trailPos = new Float32Array(maxVerts * 3);
  const trailAlpha = new Float32Array(maxVerts);
  const trailGeo = new THREE.BufferGeometry();
  trailGeo.setAttribute('position', new THREE.BufferAttribute(trailPos, 3));
  trailGeo.setAttribute('alpha', new THREE.BufferAttribute(trailAlpha, 1));
  trailGeo.setDrawRange(0, 0);
  const trailMat = new THREE.ShaderMaterial({
    transparent: true,
    depthWrite: false,
    depthTest: true,
    side: THREE.DoubleSide,
    polygonOffset: true,
    polygonOffsetFactor: -2,
    polygonOffsetUnits: -2,
    uniforms: { uColor: { value: new THREE.Color(0x2a3340) } },
    vertexShader: [
      'attribute float alpha;',
      'varying float vA;',
      'void main(){',
      '  vA = alpha;',
      '  gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);',
      '}'
    ].join('\n'),
    fragmentShader: [
      'uniform vec3 uColor;',
      'varying float vA;',
      'void main(){',
      '  float a = clamp(vA, 0.0, 1.0) * 0.62;',
      '  if (a < 0.01) discard;',
      '  gl_FragColor = vec4(uColor, a);',
      '}'
    ].join('\n')
  });
  const trailMesh = new THREE.Mesh(trailGeo, trailMat);
  trailMesh.frustumCulled = false;
  trailMesh.renderOrder = 1;
  scene.add(trailMesh);

  function makeTrail() {
    return { pts: [], lastX: NaN, lastZ: NaN, acc: 0 };
  }
  const trails = [makeTrail(), makeTrail()];

  function clearTrail(t) {
    t.pts.length = 0;
    t.lastX = NaN;
    t.lastZ = NaN;
    t.acc = 0;
  }

  function clearAllTrails() {
    clearTrail(trails[0]);
    clearTrail(trails[1]);
    trailPos.fill(0);
    trailAlpha.fill(0);
    trailGeo.attributes.position.needsUpdate = true;
    trailGeo.attributes.alpha.needsUpdate = true;
    trailGeo.setDrawRange(0, 0);
  }

  function pushTrailPoint(t, x, z, strength) {
    const last = t.pts[t.pts.length - 1];
    if (last) {
      const dx = x - last.x;
      const dz = z - last.z;
      if (dx * dx + dz * dz < 0.0009) {
        last.a = Math.max(last.a, strength);
        last.x = x;
        last.z = z;
        return;
      }
    }
    t.pts.push({ x, z, a: strength });
    if (t.pts.length > TRAIL_MAX) t.pts.shift();
  }

  function ageTrails(dt) {
    for (let k = 0; k < trails.length; k++) {
      const pts = trails[k].pts;
      for (let i = pts.length - 1; i >= 0; i--) {
        pts[i].a -= dt * TRAIL_FADE;
        if (pts[i].a <= 0) pts.splice(i, 1);
      }
    }
  }

  function writeVert(out, vi, x, y, z, a) {
    const i3 = vi * 3;
    trailPos[i3] = x;
    trailPos[i3 + 1] = y;
    trailPos[i3 + 2] = z;
    trailAlpha[vi] = a;
    return vi + 1;
  }

  function buildTrailGeometry() {
    let vi = 0;
    for (let tIndex = 0; tIndex < trails.length; tIndex++) {
      const pts = trails[tIndex].pts;
      if (pts.length < 2) continue;
      for (let i = 0; i < pts.length - 1; i++) {
        const p0 = pts[i];
        const p1 = pts[i + 1];
        let dx = p1.x - p0.x;
        let dz = p1.z - p0.z;
        const len = Math.hypot(dx, dz) || 1;
        dx /= len;
        dz /= len;
        const px = -dz * TRAIL_WIDTH * 0.5;
        const pz = dx * TRAIL_WIDTH * 0.5;
        const a0 = Math.max(0, Math.min(1, p0.a));
        const a1 = Math.max(0, Math.min(1, p1.a));
        const x0l = p0.x - px, z0l = p0.z - pz;
        const x0r = p0.x + px, z0r = p0.z + pz;
        const x1l = p1.x - px, z1l = p1.z - pz;
        const x1r = p1.x + px, z1r = p1.z + pz;
        // two triangles: (0l,0r,1r) (0l,1r,1l)
        vi = writeVert(null, vi, x0l, Y_TRACK, z0l, a0);
        vi = writeVert(null, vi, x0r, Y_TRACK, z0r, a0);
        vi = writeVert(null, vi, x1r, Y_TRACK, z1r, a1);
        vi = writeVert(null, vi, x0l, Y_TRACK, z0l, a0);
        vi = writeVert(null, vi, x1r, Y_TRACK, z1r, a1);
        vi = writeVert(null, vi, x1l, Y_TRACK, z1l, a1);
        if (vi >= maxVerts) break;
      }
      if (vi >= maxVerts) break;
    }
    // zero the rest so stale triangles don't flash
    for (let i = vi; i < maxVerts; i++) {
      trailAlpha[i] = 0;
      const i3 = i * 3;
      trailPos[i3] = 0;
      trailPos[i3 + 1] = Y_TRACK;
      trailPos[i3 + 2] = 0;
    }
    trailGeo.attributes.position.needsUpdate = true;
    trailGeo.attributes.alpha.needsUpdate = true;
    trailGeo.setDrawRange(0, vi);
  }

  let lastX = NaN;
  let lastZ = NaN;
  let lastYaw = 0;
  let time = 0;

  function resetAll(cx, cz) {
    seedSnow(cx, cz);
    hideMesh(kick, MAX_KICK);
    for (let i = 0; i < MAX_KICK; i++) {
      kickP[i].life = 0;
      kickP[i].y = -999;
    }
    clearAllTrails();
    lastX = cx;
    lastZ = cz;
  }

  function update(g, dt, enabled) {
    const step = Math.min(Math.max(dt || 0, 0), 0.05);
    time += step;

    const player = g && g.player ? g.player : null;
    const px = player && Number.isFinite(player.x) ? player.x : 0;
    const pz = player && Number.isFinite(player.z) ? player.z : 0;
    const yaw = player && Number.isFinite(player.yaw) ? player.yaw : lastYaw;
    const speed = player && Number.isFinite(player.speed) ? Math.max(0, player.speed) : 0;
    const drifting = !!(player && player.drifting);
    const boosting = !!(player && player.boosting);

    const teleport = !Number.isFinite(lastX) || Math.hypot(px - lastX, pz - lastZ) > 6;

    if (!enabled) {
      resetAll(px, pz);
      // keep snow hidden when disabled for a clean state
      hideMesh(snow, MAX_SNOW);
      lastYaw = yaw;
      return;
    }

    if (teleport) {
      resetAll(px, pz);
    }

    // Snowfall update
    const windX = 0.18 + Math.sin(time * 0.18) * 0.06;
    const windZ = 0.06 + Math.cos(time * 0.13) * 0.04;
    for (let i = 0; i < MAX_SNOW; i++) {
      const p = snowP[i];
      p.y -= p.vy * step;
      p.x += (p.vx + windX) * step + Math.sin(time * 0.7 + p.phase) * 0.002;
      p.z += (p.vz + windZ) * step + Math.cos(time * 0.6 + p.phase) * 0.002;
      // wrap around player volume
      if (p.y < 0.05) {
        p.y = rand(4.5, 6.8);
        p.x = px + rand(-12, 12);
        p.z = pz + rand(-12, 12);
      }
      if (p.x - px > 12) p.x -= 24;
      if (p.x - px < -12) p.x += 24;
      if (p.z - pz > 12) p.z -= 24;
      if (p.z - pz < -12) p.z += 24;
      const bob = 1 + Math.sin(time * 1.2 + p.phase) * 0.04;
      tmpS.setScalar(p.s * 0.9 * bob);
      tmpM.compose(tmpP.set(p.x, p.y, p.z), tmpQ.identity(), tmpS);
      snow.setMatrixAt(i, tmpM);
    }
    snow.instanceMatrix.needsUpdate = true;

    // Rear wheel positions
    const fx = Math.sin(yaw);
    const fz = Math.cos(yaw);
    const rx = Math.cos(yaw);
    const rz = -Math.sin(yaw);
    const ax = px - fx * REAR;
    const az = pz - fz * REAR;
    const wheels = [
      { x: ax - rx * HALF, z: az - rz * HALF },
      { x: ax + rx * HALF, z: az + rz * HALF }
    ];

    // Twin grooves
    const moving = speed > 0.35;
    const markStrength = drifting ? 1.0 : (boosting ? 0.85 : (moving ? 0.72 : 0.0));
    for (let i = 0; i < 2; i++) {
      const t = trails[i];
      const w = wheels[i];
      if (moving) {
        const dx = w.x - (Number.isFinite(t.lastX) ? t.lastX : w.x);
        const dz = w.z - (Number.isFinite(t.lastZ) ? t.lastZ : w.z);
        const dist = Math.hypot(dx, dz);
        if (!Number.isFinite(t.lastX) || dist > 0.08) {
          pushTrailPoint(t, w.x, w.z, markStrength);
          t.lastX = w.x;
          t.lastZ = w.z;
        } else {
          // keep latest point anchored to wheel for smoothness
          const last = t.pts[t.pts.length - 1];
          if (last) { last.x = w.x; last.z = w.z; last.a = Math.max(last.a, markStrength * 0.98); }
        }
      } else {
        t.lastX = w.x;
        t.lastZ = w.z;
      }
    }
    ageTrails(step);
    buildTrailGeometry();

    // Kick-up emission
    const emitRate = drifting ? (18 + speed * 0.35) : (boosting ? (10 + speed * 0.2) : (speed > 3 ? (2 + speed * 0.08) : 0));
    kickAcc += emitRate * step;
    const emitN = Math.min(6, Math.floor(kickAcc));
    if (emitN > 0) kickAcc -= emitN;
    for (let n = 0; n < emitN; n++) {
      const w = wheels[n & 1];
      spawnKick(w.x, 0, w.z, fx, fz, speed, drifting, boosting);
    }

    // Kick-up update
    for (let i = 0; i < MAX_KICK; i++) {
      const p = kickP[i];
      if (p.life > 0) {
        p.life -= step;
        p.vy -= 2.4 * step;
        p.x += p.vx * step;
        p.y += p.vy * step;
        p.z += p.vz * step;
        if (p.y < 0.02) { p.y = 0.02; p.vy *= -0.15; p.vx *= 0.75; p.vz *= 0.75; }
        const tLife = Math.max(0, p.life / p.max);
        const s = p.s * (0.35 + (1 - tLife) * 1.4);
        tmpS.set(s, s * 0.8, s);
        tmpM.compose(tmpP.set(p.x, p.y, p.z), tmpQ.identity(), tmpS);
        kick.setMatrixAt(i, tmpM);
      } else {
        tmpM.compose(tmpP.set(0, -999, 0), tmpQ.identity(), zeroS);
        kick.setMatrixAt(i, tmpM);
      }
    }
    kick.instanceMatrix.needsUpdate = true;

    lastX = px;
    lastZ = pz;
    lastYaw = yaw;
  }

  hideMesh(kick, MAX_KICK);
  clearAllTrails();

  return update;
}

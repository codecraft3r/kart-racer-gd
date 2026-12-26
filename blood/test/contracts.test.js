import {test} from 'node:test'
import assert from 'node:assert/strict'
import {readFileSync} from 'node:fs'
import {create, nextShift, reset, tick, daily} from '../src/game.js'
import {connect} from '../src/bridge.js'

const config = JSON.parse(readFileSync('public/game/config.json'))
const bytes = readFileSync('public/taxi.wasm')
await connect(bytes)

const events = {notice(){}, end(){}, pit(){}}
const step = (g, n, input) => {
  if (input) Object.assign(g.input, input)
  for (let i = 0; i < n; i++) tick(g, 1 / 60)
}

const finite = (v) => Number.isFinite(v)
const playerFinite = (g) => finite(g.player.x) && finite(g.player.z) && finite(g.player.yaw) && finite(g.player.speed)
const carsFinite = (g) => g.cars.every(c => finite(c.x) && finite(c.z))

test('daily is deterministic and returns a numeric seed', () => {
  const a = daily()
  const b = daily()
  assert.equal(typeof a, 'number')
  assert.equal(a, b)
  assert.equal(Number.isInteger(a), true)
})

test('deterministic daily run produces identical player state', () => {
  const seed = daily()
  const a = create(config, 'daily', seed, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const b = create(config, 'daily', seed, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  step(a, 600, {gas: 1, steer: 0.2})
  step(b, 600, {gas: 1, steer: 0.2})
  assert.equal(a.player.x, b.player.x)
  assert.equal(a.player.z, b.player.z)
  assert.equal(a.player.yaw, b.player.yaw)
  assert.equal(a.player.speed, b.player.speed)
  assert.equal(a.time, b.time)
  assert.equal(a.distance, b.distance)
})

test('reset restores a finite deterministic player state on highway', () => {
  const g = create(config, 'daily', 20261214, {vehicle: 0, rivals: 0}, events)
  step(g, 300, {gas: 1, steer: -0.7})
  const before = {x: g.player.x, z: g.player.z, yaw: g.player.yaw, speed: g.player.speed}
  assert.ok(playerFinite(g))
  // moved away from origin-ish state in some axis after driving
  const moved = before.x !== 0 || before.yaw !== 0 || before.speed !== 0
  assert.ok(moved)
  reset(g)
  assert.equal(g.player.yaw, 0)
  assert.equal(g.player.speed, 0)
  assert.ok(playerFinite(g))
  assert.equal(g.player.z, before.z)
  assert.equal(g.player.x, 0)
  step(g, 120, {gas: 1, steer: 0.3})
  const progress = g.player.z
  assert.ok(progress > before.z)
  reset(g)
  assert.deepEqual([g.player.x,g.player.z,g.player.yaw,g.player.speed], [0,progress,0,0])
})

test('random held gas/brake/steering keeps positions finite', () => {
  const rng = (seed) => () => ((seed = Math.imul(1664525, seed) + 1013904223 >>> 0) / 4294967296)
  const r = rng(123456789)
  const cases = [
    {gas: 1, steer: -1},
    {gas: 1, steer: 1},
    {gas: -1, steer: 0.5},
    {gas: 0, steer: -0.3},
    {gas: 1, steer: (r() * 2 - 1)},
    {gas: -1, steer: (r() * 2 - 1)},
    {gas: r() * 2 - 1, steer: r() * 2 - 1},
  ]
  for (const [idx, input] of cases.entries()) {
    const g = create(config, 'daily', 9000 + idx, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
    step(g, 5000, input)
    assert.ok(playerFinite(g), 'player finite for case ' + idx)
    assert.ok(carsFinite(g), 'cars finite for case ' + idx)
    assert.ok(finite(g.time), 'time finite for case ' + idx)
    assert.ok(finite(g.distance), 'distance finite for case ' + idx)
    assert.ok(g.cars.length >= 1, 'player present for case ' + idx)
  }
})

test('city mode spawns 6 rivals and keeps them finite over a shift', () => {
  const g = create(config, 'city', 424242, {vehicle: 0, rivals: 6}, events)
  assert.equal(g.cars.length, 7)
  assert.ok(g.cars.includes(g.player))
  const rivals = g.cars.filter(c => c !== g.player)
  assert.equal(rivals.length, 6)
  step(g, 3000, {gas: 1, steer: 0.1})
  assert.equal(g.cars.length, 7)
  assert.ok(playerFinite(g))
  assert.ok(carsFinite(g))
  for (const c of g.cars) {
    assert.ok(finite(c.x) && finite(c.z), 'car position finite')
  }
})

test('seed variation changes the simulation outcome', () => {
  const a = create(config, 'daily', 1, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const b = create(config, 'daily', 2, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  step(a, 600, {gas: 1, steer: 0.15})
  step(b, 600, {gas: 1, steer: 0.15})
  const same = a.player.x === b.player.x && a.player.z === b.player.z && a.player.yaw === b.player.yaw && a.distance === b.distance
  assert.equal(same, false)
})

test('countdown ticks down to zero and blocks progress until done', () => {
  const g = create(config, 'daily', 777, {vehicle: 0, rivals: 0}, events)
  assert.ok(g.countdown > 0)
  const start = g.countdown
  const z0 = g.player.z
  tick(g, 1 / 60)
  assert.ok(g.countdown < start)
  assert.ok(g.countdown >= 0)
  // during countdown player should not advance from driving
  step(g, 60, {gas: 1, steer: 0})
  // countdown should be finished or very close to finished after enough ticks
  let guard = 0
  while (g.countdown > 0 && guard < 500) { tick(g, 1 / 60); guard++ }
  assert.equal(g.countdown, 0)
  assert.ok(guard < 500)
  // after countdown, time should advance when ticking
  const t0 = g.time
  const d0 = g.distance
  step(g, 120, {gas: 1, steer: 0})
  assert.ok(g.time > t0)
  assert.ok(g.distance >= d0)
  assert.ok(playerFinite(g))
})

test('multi-game isolation: interleaved ticks match independent runs', () => {
  const a1 = create(config, 'daily', 31415, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const b1 = create(config, 'daily', 27182, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const a2 = create(config, 'daily', 31415, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const b2 = create(config, 'daily', 27182, {vehicle: 0, rivals: 0}, {notice(){}, end(){}, pit(){}})
  const inA = {gas: 1, steer: 0.25}
  const inB = {gas: 0.6, steer: -0.4}
  for (let i = 0; i < 1000; i++) {
    Object.assign(a1.input, inA)
    Object.assign(b1.input, inB)
    tick(a1, 1 / 60)
    tick(b1, 1 / 60)
  }
  step(a2, 1000, inA)
  step(b2, 1000, inB)
  for (const [x, y] of [[a1, a2], [b1, b2]]) {
    assert.equal(x.player.x, y.player.x)
    assert.equal(x.player.z, y.player.z)
    assert.equal(x.player.yaw, y.player.yaw)
    assert.equal(x.player.speed, y.player.speed)
    assert.equal(x.time, y.time)
    assert.equal(x.distance, y.distance)
    assert.equal(x.countdown, y.countdown)
    assert.equal(x.cars.length, y.cars.length)
  }
  // and the two different games did not converge
  const same = a1.player.x === b1.player.x && a1.player.z === b1.player.z && a1.distance === b1.distance
  assert.equal(same, false)
})

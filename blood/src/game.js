import {instance} from './bridge.js'
import {village} from './course.js'

export const highway=g=>g.mode==='road'||g.mode==='daily'
export const daily=()=>Number(new Date().toISOString().slice(0,10).replaceAll('-',''))
const events=[null,['Nitrous','boost'],['Drift boost','boost'],['Impact','crash'],['Tow to depot  −$50','crash'],
  ['Boarding','pickup_enter'],['Passenger aboard','boarding_complete'],['Fare complete','fare_complete'],['Passenger bailed','crash'],
  ['Repairing','repair'],['Repaired','repair_done'],['Crate  +$25','crate_break'],['Nitrous','pickup_item'],['Armor','pickup_item'],
  ['Radar','pickup_item'],['Cash  +$100','cash'],['Weapon ready','pickup_item'],['Fired','fire'],['Rival hit','fire'],
  ['Fare taken','near'],['Drift','near'],['Takedown','near'],['Near miss','near'],['Draft','near'],['Repair','repair'],['Cash','cash'],['Boost','boost']]
const models=['fastback','estate','courier','wreck','barricade','cargo','pursuit']
const colors=[0xd94868,0xf69339,0x1ac9c6,0xf7cb53,0x836ee8,0x6ba6ff]
const bonuses=['','crate','nitro','armor','radar','cash','weapon']
const drops=['','boost','cash','repair']
const distances=['near','moderate','far'], archetypes=['standard','vip','thrill','commuter']

export function create(config,mode,seed,settings,hooks={}){
  const runtime=instance(), s=runtime.state
  const player={kind:'player',vehicle:settings.vehicle}
  const g={mode,seed,config,roads:config.roads,player,cars:[player],items:[],input:{},runtime,
    slots:new Map(),_city:{pickups:[]},notice(){},end(){},pit(){},...hooks}
  const car=config.cars[player.vehicle]
  s.set([car.MaxSpeed,car.Acceleration,car.SteeringSpeed,car.DriftChargeMultiplier,car.PanicDampener],24)
  s[29]=highway(g)?1:mode==='online'?2:0
  s[38]=mode==='online'||mode==='menu'?0:Math.max(0,Math.min(6,settings.rivals|0))
  s[39]=seed>>>0
  s.set(g.roads.xs,100)
  s.set(g.roads.zs,110)
  const blocks=mode==='alpine'||mode==='menu'?village(config).blocks:config.blocks
  s[1341]=blocks.length
  blocks.forEach(({x,z,w,d},i)=>s.set([x,z,w,d],1350+i*4))
  config.shops.forEach(({x,z},i)=>s.set([x,z],410+i*2))
  runtime.call('init')
  g.replacePickups=id=>{runtime.call('claim',id);sync(g)}
  g.applyPickups=list=>{
    if(list.length!==5)return
    list.forEach((o,i)=>s.set([o.id,o.pos.x,o.pos.z,distances.indexOf(o.distance),o.groupSize,archetypes.indexOf(o.archetype),o.loadTime,0],120+i*8))
    if(!list.some(o=>o.id===s[47]))s[46]=s[47]=0
  }
  sync(g)
  if(mode==='menu'){g.items=[];g.cars=[player]}
  return g
}

function sync(g){
  const s=g.runtime.state,p=g.player
  ;[p.x,p.z,p.yaw,p.speed,p.turn,p.slip,p.hp,p.boost,p.drifting,p.charge,p.boosting,p.armor,p.radar]=s
  p.weapon=s[13]?{type:'assault',ammo:s[13]}:null
  p.boardingProgress=s[60]
  g.time=s[30];g.countdown=s[31];g.shift=s[32];g.remaining=s[33];g.quota=s[34]
  g.cash=s[35];g.total=s[36];g.score=s[37];g.rivals=s[38];g.balance=s[1340]
  g.panic=s[44]*.01;g.distance=s[70];g.multiplier=s[71]
  g.isBoosting=!!p.boosting
  const cars=g.cars,items=g.items
  let n=0
  if(g.mode!=='online')cars.length=1
  function car(b,kind,model,color){
    let c=g.slots.get(b)
    if(!c||c.kind!==kind||c.model!==model||c.color!==color){
      c={kind,model,color}
      g.slots.set(b,c)
    }
    c.x=s[b];c.z=s[b+1];c.yaw=s[b+2];c.speed=s[b+3];c.hp=s[b+4];c.score=s[b+5]
    cars.push(c)
  }
  function item(kind,x,z){
    const it=items[n]??={}
    it.kind=kind;it.x=x;it.z=z;it.active=true
    n++
  }
  if(highway(g)){
    for(let b=500;b<1268;b+=12)if(s[b])car(b+1,s[b]===2?'rival':'traffic',models[s[b+6]],colors[s[b+7]])
    for(let b=1270;b<1334;b+=4)if(s[b])item(drops[s[b]],s[b+1],s[b+2])
  }else{
    for(let i=0;i<s[38];i++)car(160+i*20,'rival','pursuit',colors[i])
    for(let b=280;b<408;b+=4)if(s[b])item(bonuses[s[b]],s[b+1],s[b+2])
    for(const o of g.config.shops)item('repair_shop',o.x,o.z)
    const zones=g._city.pickups
    zones.length=0
    for(let b=120;b<160;b+=8)if(s[b]){
      item('pickup_marker',s[b+1],s[b+2])
      if(g.mode==='online')zones.push({id:s[b],pos:{x:s[b+1],z:s[b+2]},distance:distances[s[b+3]],
        groupSize:s[b+4],archetype:archetypes[s[b+5]],loadTime:s[b+6],baseFare:[50,150,300][s[b+3]]})
    }
    g._city.activeFare=s[48]?{id:s[48]}:null
    if(s[48])item('dropoff_marker',s[49],s[50])
    g.fare={active:!!s[48],boarding:!!s[47],payoutPreview:s[54]}
    g.target=s[59]?{x:s[57],z:s[58],label:s[59]===2?'DROP OFF':'PICKUP'}:null
    g.repairShop={x:s[61],z:s[62],cost:s[63],busy:s[64]>0}
  }
  items.length=n
}
export function reset(g){g.runtime.call('reset');sync(g)}
export function nextShift(g){g.runtime.call('next');sync(g)}
export function purchase(g,i){const ok=g.runtime.call('buy',i);sync(g);return ok}
export function tick(g,dt){
  const i=g.input,s=g.runtime.state,count=Math.ceil(g.countdown)
  if(s[41])return
  s[16]=i.gas||0;s[17]=i.steer||0;s[18]=+!!i.drift;s[19]=+!!i.boost;s[20]=+!!i.fire;s[21]=+!!i.repair
  g.runtime.call('tick',dt)
  sync(g)
  if(count>0 && Math.ceil(g.countdown)!==count)g.notice(count===1?'GO!':'',count===1?'go':'countdown')
  if(s[42]>0){g.notice('Fare  +$'+s[42],'fare_complete');s[42]=0}
  else if(events[s[40]])g.notice(...events[s[40]])
  if(s[41]===1)g.pit()
  else if(s[41])g.end(s[41]===3?'wrecked':'quota')
}

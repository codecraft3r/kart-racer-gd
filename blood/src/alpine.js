import * as T from 'three'
import {makeBirch} from './birch.js'
import {makeFir} from './fir.js'
import {makeLodge} from './lodge.js'
import {makeRidge} from './ridge.js'
import {makeVerge} from './verge.js'
import {makePowder} from './powder.js'
import {noiseMap,skyDome,snowField} from './snow.js'
import {village} from './course.js'

export function radial(){
  const canvas=document.createElement('canvas')
  canvas.width=canvas.height=128
  const ctx=canvas.getContext('2d'), ramp=ctx.createRadialGradient(64,64,0,64,64,64)
  for(const [stop,a] of [[0,1],[.22,.84],[.54,.37],[.82,.08],[1,0]])ramp.addColorStop(stop,'rgba(255,255,255,'+a+')')
  ctx.fillStyle=ramp;ctx.fillRect(0,0,128,128)
  return new T.CanvasTexture(canvas)
}

function batch(root,mesh,list,cast=true){
  const out=new T.InstancedMesh(mesh.geometry,mesh.material,list.length)
  const dummy=new T.Object3D()
  list.forEach(([x,y,z,rotation,scale,sy,sz],i)=>{
    dummy.position.set(x,y,z)
    dummy.rotation.y=rotation
    dummy.scale.set(scale,sy??scale,sz??scale)
    dummy.updateMatrix()
    out.setMatrixAt(i,dummy.matrix)
  })
  out.castShadow=cast;out.receiveShadow=true
  root.add(out)
  return out
}

export function alpine(scene,config){
  let seed=514
  const r=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296)
  const root=new T.Group(),town=new T.Group(),road=new T.Group()
  const noise=noiseMap(),glow=radial()
  const sky=skyDome(noise),ridge=makeRidge()
  const ground=snowField(config,noise,false),pavement=snowField(config,noise,true)
  town.add(ground);road.add(pavement);root.add(town,road,ridge,sky);scene.add(root)
  const snow=makePowder(root)
  const sun=new T.DirectionalLight(0xffdbb0,3.65)
  const ambient=new T.HemisphereLight(0xb6d2ff,0xc7bfbb,1.6)
  root.add(ambient,sun,sun.target)
  sun.castShadow=true
  Object.assign(sun.shadow.camera,{left:-36,right:36,bottom:-36,top:36,near:.3,far:155})
  sun.shadow.camera.updateProjectionMatrix()
  sun.shadow.mapSize.set(2048,2048)
  sun.shadow.normalBias=.024;sun.shadow.bias=-.00018;sun.shadow.radius=2.4
  const fog=new T.FogExp2(0xbecfdf,.0155)
  const trunk=new T.MeshStandardMaterial({vertexColors:true,side:T.DoubleSide,roughness:.94})
  const firs=[1,14,61].map(i=>new T.Mesh(makeFir(i),trunk))
  const lodge=makeLodge(23), fence=makeVerge(5)
  const halo=new T.SpriteMaterial({color:0xff9632,map:glow,transparent:true,opacity:.38,blending:T.AdditiveBlending,depthWrite:false})
  const shade=new T.Mesh(new T.PlaneGeometry().rotateX(-Math.PI/2),
    new T.MeshBasicMaterial({map:glow,color:0x304164,transparent:true,opacity:.68,depthWrite:false}))
  const trees=[[],[],[]],houses=[],fences=[],contact=[],fires=[]
  function plant(x,z,size=1,y=0){
    trees[Math.floor(r()*3)].push([x,y,z,6*r(),size*(.8+.3*r()),size])
    contact.push([x,y+.038,z,0,size*6,1,size*6])
  }
  function house(x,z,rot,size){
    houses.push([x,.21,z,rot,size])
    contact.push([x,.56,z,rot,size*14,1,size*13])
    const toWorld=(a,b,c)=>new T.Vector3(a,b,c).multiplyScalar(size).applyAxisAngle(T.Object3D.DEFAULT_UP,rot).add(new T.Vector3(x,.21,z))
    const smoke=toWorld(2.4,8.15,.8)
    fires.push(smoke)
    for(const a of [-2.1,2.1]){
      const lamp=new T.Sprite(halo)
      lamp.scale.set(3.4*size,3.4*size,1)
      lamp.position.copy(toWorld(a,2.35,-3.93))
      town.add(lamp)
    }
  }
  const {lots}=village(config)
  for(const {x,z,w,d,i,j,shop} of lots){
    const key=i*4+j
    const hero=i===2&&j===1
    if(shop){
      for(const sign of [-1,1]){
        house(x+sign*(w+7)/4,z,sign*Math.PI/2,.75)
        plant(x+sign*(w+8)/4,z+d*.32,1.17)
        plant(x+sign*(w+4)/4,z-d*.32,.8)
      }
      continue
    }
    const hx=hero?config.roads.xs[3]-10.9:x+(r()-.5)*w*.41
    const hz=hero?config.roads.zs[1]+23.2:z+(r()-.5)*d*.37
    const hasHouse=hero||key%3===0
    if(hasHouse)house(hx,hz,hero?-.32:Math.PI*.5*(key%4)+r()*.3,hero?1.16:.86+r()*.25)
    for(let k=0;k<13;k++){
      const px=x+(r()-.5)*(w-2.7),pz=z+(r()-.5)*(d-2.7)
      if(hasHouse&&(Math.hypot(px-hx,pz-hz)<7.2||hero&&pz<hz&&px>hx-7))continue
      plant(px,pz,.48+r()*1.12,.19)
    }
    fences.push([x+(hero?5:0),.14,z-d/2+.84,0,1.05])
    if(!hero)fences.push([x+w/2-.9,.12,z,Math.PI/2,1.13])
  }
  for(let k=0;k<150;k++){
    const sign=k%2?1:-1
    if(k%4<2)plant(sign*(141+r()*22),r()*225-112,.7+r()*1.33)
    else plant(r()*312-156,sign*(99+r()*25),.82+r()*1.3)
  }
  const birch=new T.Mesh(makeBirch(72),trunk)
  const birches=[[10,0,-33,2,1.18],[-6.7,0,-31.8,.4,.92],[-11.9,.2,-15,.5,1.43],[12.8,0,-16,5,1.1]]
  for(let i=0;i<lots.length;i+=2){
    const lot=lots[i]
    birches.push([lot.x-lot.w*.43,.16,lot.z+lot.d*.36,r()*6,.76+r()*.46])
  }
  batch(town,birch,birches)
  const ox=config.roads.xs[3],oz=config.roads.zs[1]
  for(let i=0;i<7;i++)plant(ox-7.9-r()*10,oz+30+r()*5,1.14+r()*.55,.18)
  plant(ox+8.5,oz+12,1.28,.1)
  plant(ox-8.1,oz+29,1.36,.14)
  fences.push([ox-12,.12,oz+9,0,.95],[ox+12,.12,oz+9,0,1])
  for(const [i,list] of trees.entries())batch(town,firs[i],list)
  for(const piece of lodge.children)batch(town,piece,houses,piece.castShadow)
  for(const piece of fence.children)batch(town,piece,fences)
  batch(town,shade,contact,false)
  const soot=new T.SpriteMaterial({map:glow,color:0xf6ebe1,opacity:.31,depthWrite:false,transparent:true})
  const smoke=Array.from({length:12},()=>{const s=new T.Sprite(soot.clone());town.add(s);return s})
  const sectors=[]
  for(let k=0;k<5;k++){
    const patch=new T.Group()
    const woods=[],rail=[]
    for(const side of [-1,1]){
      for(let i=0;i<27;i++)woods.push([side*(11.4+r()*15),.05,r()*64,6*r(),.6+r()*1.15])
      for(let i=0;i<5;i++)rail.push([side*10,.06,6+i*12.8,Math.PI/2,1.06])
    }
    batch(patch,firs[k%3],woods)
    for(const piece of fence.children)batch(patch,piece,rail)
    if(k%2===0)for(const piece of lodge.children)batch(patch,piece,[[k===0?17:-17,.1,42,k===0?1:-1,1]],piece.castShadow)
    sectors.push(patch)
    road.add(patch)
  }
  let t=0
  return function update(g,dt,active,isRoad,settings,camera){
    root.visible=active
    sun.castShadow=active
    if(!active)return
    town.visible=!isRoad;road.visible=isRoad
    scene.fog=fog
    const {x,z}=g.player
    if(!settings.reduced)t+=dt
    const tx=Math.round(x/4)*4, tz=Math.round(z/4)*4
    sun.target.position.set(tx,0,tz)
    sun.position.set(tx+43,31,tz-32)
    sky.position.copy(camera.position)
    ridge.position.set(x,-8,z)
    if(isRoad){
      pavement.position.z=Math.floor(z/64)*64+64
      for(let k=0;k<5;k++)sectors[k].position.z=(Math.floor(z/64)-1+k)*64
    }else{
      let near=fires[0], d=Infinity
      for(const pt of fires){
        const m=pt.distanceToSquared(camera.position)
        if(m<d){near=pt;d=m}
      }
      smoke.forEach((p,i)=>{
        const u=(i/12+t*.13)%1
        p.position.copy(near).add(new T.Vector3(u*u*6,6*u,.43*Math.sin(u*9)))
        p.scale.setScalar(.78+u*3.15)
        p.material.opacity=.43*(1-u)
      })
    }
    snow(g,dt,!settings.reduced)
  }
}

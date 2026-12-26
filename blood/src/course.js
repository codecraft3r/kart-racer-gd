// A shared course description drives both the collision rectangles and scenery.
export function village(config) {
  const {xs,zs} = config.roads
  const lots = []
  const blocks = config.blocks.slice(0,4)
  for(let i=0;i<xs.length-1;i++) for(let j=0;j<zs.length-1;j++){
    const x=(xs[i]+xs[i+1])/2,z=(zs[j]+zs[j+1])/2
    const w=xs[i+1]-xs[i]-13,d=zs[j+1]-zs[j]-13
    const shop=config.shops.some(o=>Math.hypot(x-o.x,z-o.z)<1)
    const lot={x,z,w,d,i,j,shop}
    lots.push(lot)
    if(shop){
      // Keep a drive-through lane through the repair bays.
      for(const sign of [-1,1]) blocks.push({x:x+sign*(w+8)/4,z,w:(w-8)/2,d})
    }else blocks.push(lot)
  }
  return {lots,blocks}
}

import * as T from 'three'

// A linear, low-frequency environment for Fresnel reflections on the cab.
// It follows the same sun vector, treeline and snow bounce as the key lights.
export function reflectionSky(){
  const w=256,h=128,data=new Float32Array(w*h*4)
  const light=new T.Vector3(43,31,-32).normalize(),dir=new T.Vector3()
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){
    const a=(x/w-.5)*Math.PI*2,b=(y/h-.5)*Math.PI
    dir.set(Math.cos(a)*Math.cos(b),Math.sin(b),Math.sin(a)*Math.cos(b))
    const treeline=.12+.08*Math.cos(47*a)+.05*Math.cos(22*a)
    const k=y*w*4+x*4,sun=Math.pow(Math.max(0,dir.dot(light)),300)*8
    const sky=dir.y>treeline
    const lum=sky?.56:dir.y<-.07?.27:.026
    data.set([lum*.76+sun,lum*.87+sun*.81,lum+sun*.62,1],k)
  }
  const env=new T.DataTexture(data,w,h,T.RGBAFormat,T.FloatType)
  env.mapping=T.EquirectangularReflectionMapping
  env.needsUpdate=true
  return env
}

// Convert a height field to tangent-space normals. Grain and the local slope
// also drive separate roughness and cavity maps for the timber and masonry.
export function surfaceMaps(mesh){
  const mat=mesh.material,src=mat.map?.image
  if(!src?.getContext||!/log|trim|stone|snow/.test(mesh.name))return
  const w=src.width,h=src.height,rgba=src.getContext('2d').getImageData(0,0,w,h).data
  const n=new Uint8Array(w*h*4),orm=new Uint8Array(w*h*4)
  const height=(x,y)=>rgba[4*((x+w)%w+((y+h)%h)*w)]/255
  for(let y=0;y<h;y++)for(let x=0;x<w;x++){
    const k=4*(x+y*w),m=height(x,y)
    const a=height(x+1,y),b=height(x-1,y),c=height(x,y+1),d=height(x,y-1)
    const dx=(b-a)*2,dy=(c-d)*2,l=Math.hypot(dx,dy,1)
    n[k]=127+127*dx/l;n[k+1]=127+127*dy/l;n[k+2]=127+127/l;n[k+3]=255
    orm[k]=255*T.MathUtils.clamp(1-((a+b+c+d)*.25-m)*3,.38,1)
    orm[k+1]=255*(.98-.24*m);orm[k+2]=0;orm[k+3]=255
  }
  const map=buf=>{
    const tex=new T.DataTexture(buf,w,h)
    tex.flipY=true;tex.wrapS=tex.wrapT=T.RepeatWrapping
    tex.repeat.copy(mat.map.repeat);tex.needsUpdate=true
    tex.minFilter=T.LinearMipmapLinearFilter;tex.generateMipmaps=true;tex.magFilter=T.LinearFilter
    return tex
  }
  mat.normalMap=map(n)
  mat.aoMap=mat.roughnessMap=map(orm)
  mat.normalScale.setScalar(.57)
}

export function crags(group,noise){
  const material=new T.ShaderMaterial({
    uniforms:{rock:{value:noise}},side:T.DoubleSide,
    vertexShader:`varying vec3 vPos; varying vec3 vN;
    void main(){
      vec4 world=modelMatrix*vec4(position,1.);
      vN=mat3(modelMatrix)*normal;
      vPos=world.xyz-cameraPosition;
      gl_Position=projectionMatrix*viewMatrix*world;
    }`,
    fragmentShader:`varying vec3 vPos; varying vec3 vN;
    uniform sampler2D rock;
    void main(){
      vec2 p=vec2(vPos.x+.53*vPos.z,.64*vPos.y+.18*vPos.x);
      float slab=texture2D(rock,p*.007).r;
      float dust=texture2D(rock,p*.05).r;
      vec3 f=normalize(cross(dFdx(vPos),dFdy(vPos)));
      vec3 n=normalize(mix(normalize(vN),f,.63));
      float snow=smoothstep(.45,.61,n.y+(slab-.5)*1.4+(dust-.5)*.66);
      float light=max(0.,dot(n,normalize(vec3(43.,31.,-32.))));
      vec3 stone=mix(vec3(.048,.071,.10),vec3(.41,.49,.57),snow);
      vec3 c=stone*mix(vec3(.5,.59,.78),vec3(1.4,1.18,.99),light)*(.62+.68*dust);
      float veil=.28+.65*(1.-smoothstep(0.,83.,vPos.y+19.*slab));
      gl_FragColor=vec4(mix(c,vec3(.53,.64,.77),veil),1.);
      #include <tonemapping_fragment>
      #include <colorspace_fragment>
    }`
  })
  group.children.forEach(obj=>obj.material=material)
}

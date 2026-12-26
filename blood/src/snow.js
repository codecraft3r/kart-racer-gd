import * as T from 'three'

// Repeatable, tileable height and grain sources. Red stores wind ripples,
// green stores crust detail, and blue is uncorrelated glint noise.
export function noiseMap(){
  let seed=2969
  const r=()=>((seed=Math.imul(seed,1664525)+1013904223>>>0)/4294967296)
  const dim=512, bytes=new Uint8Array(dim*dim*4)
  const noise=new Float32Array(dim*dim)
  for(let f=8;f<=512;f*=2){
    const field=Float32Array.from({length:f*f},()=>r()-.5)
    const scale=dim/f,amp=.58*Math.pow(8/f,.63)
    for(let y=0;y<dim;y++){
      const ty=y/scale,j=ty|0,b=ty-j,fy=b*b*(3-2*b)
      for(let x=0;x<dim;x++){
        const tx=x/scale,i=tx|0,a=tx-i,fx=a*a*(3-2*a),k=(i+1)%f,l=(j+1)%f
        const v=field[i+j*f]*(1-fx)+field[k+j*f]*fx,w=field[i+l*f]*(1-fx)+field[k+l*f]*fx
        noise[x+y*dim]+=(v*(1-fy)+w*fy)*amp
      }
    }
  }
  for(let i=0;i<noise.length;i++){
    bytes[i*4]=T.MathUtils.clamp((.5+noise[i])*255,0,255)
    bytes[i*4+1]=r()*255
    bytes[i*4+2]=r()*255
    bytes[i*4+3]=255
  }
  const texture=new T.DataTexture(bytes,dim,dim)
  texture.wrapS=texture.wrapT=T.RepeatWrapping
  texture.magFilter=T.LinearFilter;texture.minFilter=T.LinearMipMapLinearFilter
  texture.generateMipmaps=true;texture.anisotropy=4
  texture.needsUpdate=true
  return texture
}

export function skyDome(noise){
  return new T.Mesh(new T.SphereGeometry(655,48,32),new T.ShaderMaterial({
    uniforms:{noise:{value:noise}},side:T.BackSide,depthWrite:false,
    vertexShader:`varying vec3 vRay;
    void main(){vRay=position;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}`,
    fragmentShader:`varying vec3 vRay;
    uniform sampler2D noise;
    void main(){
      vec3 r=normalize(vRay);
      float h=max(0.,r.y);
      vec2 uv=r.xz/(h+.055)*vec2(.034,.12);
      float n=texture2D(noise,uv).r*.74+texture2D(noise,uv*2.72).r*.26;
      float sunset=pow(max(0.,dot(r,normalize(vec3(-.77,.4,-.33)))),4.);
      vec3 haze=mix(vec3(.78,.805,.87),vec3(1.,.746,.58),sunset);
      vec3 sky=mix(haze,vec3(.18,.31,.54),smoothstep(.015,.52,h));
      float cloud=smoothstep(.36,.67,n)*smoothstep(0.,.12,h);
      sky=mix(sky,mix(vec3(.69,.641,.64),vec3(1.,.865,.76),n),cloud*.84);
      gl_FragColor=vec4(sky+sunset*.24,1.);
      #include <tonemapping_fragment>
      #include <colorspace_fragment>
    }`
  }))
}

export function snowField(config,noise,highway){
  const {xs,zs}=config.roads
  const geo=new T.PlaneGeometry(highway?150:370,highway?540:280,highway?112:320,highway?195:246)
  geo.rotateX(-Math.PI/2)
  const pos=geo.attributes.position
  const near=(v,lines)=>Math.min(...lines.map(t=>Math.abs(v-t)))
  for(let i=0;i<pos.count;i++){
    const x=pos.getX(i),z=pos.getZ(i)
    let d=highway?Math.abs(x)-9:Math.min(near(x,xs),near(z,zs))-5.4
    if(!highway)for(const shop of config.shops)d=Math.min(d,Math.abs(x-shop.x)-3.5+Math.max(0,Math.abs(z-shop.z)-17))
    let m=Math.sin(3.1*x+Math.sin(z*3))*Math.sin(z*2.1+x)*.08+
      Math.sin(x*.82+.5*z)*Math.sin(z*1.35)*.14+.14*Math.cos(.42*x-.56*z)
    const drift=T.MathUtils.smoothstep(d,0,2.5)
    pos.setY(i,-.007+drift*(.45+m+.12*Math.sin(x+z)))
  }
  geo.computeVertexNormals()
  const mat=new T.MeshStandardMaterial({color:0xf2f5ff,roughness:.76})
  const closest=(axis,lines)=>lines.map(v=>'abs(q.'+axis+' - '+v.toFixed(5)+')').reduce((a,b)=>'min('+a+','+b+')')
  mat.onBeforeCompile=s=>{
    s.uniforms.tex={value:noise}
    s.vertexShader='varying vec3 snowWorld;\n'+s.vertexShader.replace('#include <begin_vertex>',`#include <begin_vertex>
      snowWorld=(modelMatrix*vec4(position,1.)).xyz;`)
    s.fragmentShader='uniform sampler2D tex; varying vec3 snowWorld;\n'+s.fragmentShader
    s.fragmentShader=s.fragmentShader.replace('#include <color_fragment>',`
      vec2 q=snowWorld.xz;
      vec3 granular=texture2D(tex,q*.45).rgb;
      float patches=texture2D(tex,q*.056).r;
      float dx=${highway?'abs(q.x)':closest('x',xs)};
      float dz=${highway?'999.':closest('y',zs)};
      vec2 stripe=dx<dz?q:q.yx;
      float d=min(dx,dz);
      float crooked=texture2D(tex,stripe*vec2(.055,.009)).r-.5;
      float lane=d+crooked*.6;
      float tread=${highway?'abs(mod(lane+1.6,3.2)-1.6)':'min(abs(lane-1.85),abs(lane-4.1))'};
      float groove=abs(tread-.53);
      float scratches=texture2D(tex,stripe*vec2(1.9,.04)).r;
      float track=1.-smoothstep(.06,.22+scratches*.18,groove);
      float packed=1.-smoothstep(${highway?'7.5,8.7':'3.85,5.55'},d+patches*.65-.3);
      float ice=packed*clamp(.25+track*.31+scratches*.23-patches*.42+.11*(granular.g-.5),0.,.8);
      diffuseColor.rgb*=mix(vec3(1.02,.98,.94),vec3(.195,.248,.31),ice);
      diffuseColor.rgb*=.81+granular.r*.22+granular.g*.085+patches*.09;
      diffuseColor.rgb+=smoothstep(.946,1.,granular.b)*.7;
    `).replace('#include <roughnessmap_fragment>',`#include <roughnessmap_fragment>
      roughnessFactor=clamp(.83-.71*ice,.24,.93);`)
    .replace('#include <normal_fragment_maps>',`#include <normal_fragment_maps>
      vec2 grit=texture2D(tex,q*.24).gb-.5;
      vec2 rill=vec2(dFdx(granular.r),dFdy(granular.r));
      normal=normalize(normal+vec3(grit*.115+rill*.29,0.));`)
  }
  mat.customProgramCacheKey=()=>highway?'highwaySnow':'streetSnow'
  const field=new T.Mesh(geo,mat)
  field.receiveShadow=true
  return field
}

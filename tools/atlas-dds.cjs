// Encode opaque panel art as DXT1. Four-colour blocks and a full mip chain
// let KSP upload the texture as-is, including on installations without KSPCF.
const sharp = require('sharp')
function blockLevel(rgb,w,h) {
  const dest=Buffer.alloc(Math.ceil(w/4)*Math.ceil(h/4)*8)
  const pixels=new Uint32Array(16)
  const channels=new Float32Array(12)
  let pos=0
  for(let y=0;y<h;y+=4) for(let x=0;x<w;x+=4) {
    // Use the two most distant colours of this 4 x 4 block.
    let a=0,b=0,max=-1
    for(let i=0;i<16;i++) {
      const p=3*(Math.min(h-1,y+(i>>2))*w+Math.min(w-1,x+(i&3)))
      pixels[i]=p
      for(let j=0;j<=i;j++){
        const q=pixels[j]
        const d=(rgb[p]-rgb[q])**2+(rgb[p+1]-rgb[q+1])**2+(rgb[p+2]-rgb[q+2])**2
        if(d>max){max=d;a=p;b=q}
      }
    }
    const pack=p=>(Math.round(rgb[p]*31/255)<<11)|(Math.round(rgb[p+1]*63/255)<<5)|Math.round(rgb[p+2]*31/255)
    let hi=pack(a),lo=pack(b)
    if(hi<lo) [hi,lo]=[lo,hi]
    dest.writeUInt16LE(hi,pos)
    dest.writeUInt16LE(lo,pos+2)
    if(hi!==lo){
      for(let c=0;c<3;c++){
        const shift=[11,5,0][c],mask=c===1?63:31
        const u=((hi>>shift)&mask)*255/mask,v=((lo>>shift)&mask)*255/mask
        channels[c]=u;channels[c+3]=v
        channels[c+6]=(2*u+v)/3;channels[c+9]=(u+2*v)/3
      }
      let bits=0
      for(let i=0;i<16;i++){
        const p=pixels[i]
        let best=Infinity,idx=0
        for(let j=0;j<4;j++){
          const d=(rgb[p]-channels[3*j])**2+(rgb[p+1]-channels[3*j+1])**2+(rgb[p+2]-channels[3*j+2])**2
          if(d<best){best=d;idx=j}
        }
        bits|=idx<<(2*i)
      }
      dest.writeUInt32LE(bits>>>0,pos+4)
    }
    pos+=8
  }
  return dest
}

module.exports=async function dds(data,raw){
  const header=Buffer.alloc(128)
  header.write('DDS ')
  const levels=[header]
  let w=raw.width,h=raw.height
  if(raw.channels!==3) throw Error('RGB atlas required')
  while(true){
    const rgb=await sharp(data,{raw}).resize(w,h,{fit:'fill'}).flip().raw().toBuffer()
    levels.push(blockLevel(rgb,w,h))
    if(w===1 && h===1)break
    w=Math.max(1,w>>1);h=Math.max(1,h>>1)
  }
  const fields={4:124,8:0xa1007,12:raw.height,16:raw.width,20:levels[1].length,
                28:levels.length-1,76:32,80:4,108:0x401008}
  for(const [offset,value] of Object.entries(fields))header.writeUInt32LE(value,+offset)
  header.write('DXT1',84)
  return Buffer.concat(levels)
}

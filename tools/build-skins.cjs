// node tools/build-skins.cjs (requires sharp). Atlas origin is top-left.
// Left 1536 px = unwrap, top right = face/rims, lower right = internal skin.
const sharp=require('sharp'), fs=require('fs')
const folder='GameData/LoftForge/Textures'
fs.mkdirSync(folder,{recursive:true})
const bodies=[['Open','01','DUCT','#148e8b','#12625f'],['Closed','02','SHELL','#466993','#244163'],['Tank','03','FUEL','#ec982e','#ac541d']]
bodies.push(['Clean','04','LF','#9aabb6','#54626d'],['Sport','05','LF','#34404e','#15232d'])
async function skin([kind,id,name,accent,deep]){
 let s='<svg xmlns="http://www.w3.org/2000/svg" width="2048" height="1024">'
 function rect(x,y,w,h,fill,r=0){s+='<rect x="'+x+'" y="'+y+'" width="'+w+'" height="'+h+'" rx="'+r+'" fill="'+fill+'"/>'}
 function disc(x,y,r,fill){s+='<circle cx="'+x+'" cy="'+y+'" r="'+r+'" fill="'+fill+'"/>'}
 function bolt(x,y,r=3){disc(x,y+1,r+1,'#fafaf3');disc(x,y,r,'#596169');disc(x,y,r*.62,'#94999c')}
 function label(x,y,text,size,color){s+='<text x="'+x+'" y="'+y+'" font-family="Arial" font-size="'+size+'" font-weight="bold" fill="'+color+'">'+text+'</text>'}
 function group(t){s+='<g transform="'+t+'">'}
 function end(){s+='</g>'}
 rect(0,0,2048,1024,'#d4d6d5')
 for(let j=0;j<8;j++){
   const x=j*192
   for(let k=0;k<4;k++){
     const y=k*256
     rect(x,y,192,256,['#d4d6d5','#dcdcd8','#d9dbda','#d8d9d5'][(j*3+k)%4])
     rect(x,y,192,2,'#888e91');rect(x,y+2,192,2,'#f7f7f2')
     rect(x,y,2,256,'#8d959b');rect(x+2,y,2,256,'#f4f5ed')
     for(let n=0;n<4;n++){bolt(x+9,y+n*64+16,1.6);bolt(x+24+44*n,y+10,1.5)}
   }
   if(j%2==0){
     rect(x+47,575,98,124,'#80898d',12);rect(x+49,578,94,120,'#f6f4ee',10)
     rect(x+51,579,90,116,'#c0c6c8',9)
     for(const dx of [60,132])for(const y of [590,681])bolt(x+dx,y,3)
     for(let i=0;i<5;i++){
       rect(x+69,610+i*10,54,6,'#f4f4ec',2)
       rect(x+69,610+i*10,54,4,'#5c6972',2)
     }
   }
 }
 for(let j of [0,768]){
   group('translate('+j+' 0)')
   rect(23,0,21,1024,accent);rect(50,0,4,1024,deep)
   rect(712,0,6,1024,deep)
   group('translate(167 456) rotate(-90)')
   rect(-15,-76,241,96,'#e5e4df',4)
   rect(-15,-76,10,96,accent)
   label(6,-20,'LF  /  '+id,50,'#303c47');label(9,7,'LOFTFORGE   '+name,17,deep)
   end()
   group('translate(601 195)')
   disc(0,0,45,'#888f90');disc(0,0,42,'#f0ede4');disc(0,0,37,deep)
   disc(0,0,31,accent);rect(-18,-4,36,8,'#263440',3)
   for(let k=0;k<8;k++)bolt(38*Math.cos(k*Math.PI/4),38*Math.sin(k*Math.PI/4),2)
   end()
   for(let k=0;k<3;k++)rect(129,740+k*12,42,6,accent)
   end()
 }
 for(let flip=0;flip<2;flip++){
   group(flip?'translate(0 1024) scale(1 -1)':'translate(0 0)')
   rect(0,0,1536,53,'#3b424a');rect(0,7,1536,2,'#c6ced0')
   rect(0,13,1536,28,'#717981');rect(0,44,1536,4,'#1d2731')
   rect(0,52,1536,4,'#fbfaf5');rect(0,57,1536,14,accent)
   rect(0,73,1536,3,deep)
   for(let i=0;i<48;i++){bolt(16+32*i,27,3); if(i%3==0)rect(32*i,13,3,28,'#353f46')}
   end()
 }
 // Paintable neutral panels without a type marking, or paired racing stripes.
 if(kind==='Clean'||kind==='Sport'){
   rect(0,0,1536,1024,'#eeefed')
   for(let x=0;x<1536;x+=192){
     rect(x,0,2,1024,'#a6aaac');rect(x+2,0,2,1024,'#fff')
     for(let y=32;y<1024;y+=96)bolt(x+10,y,2)
   }
   for(let y of [0,250,768,1016]){
     rect(0,y,1536,6,'#9fa6a8');rect(0,y+6,1536,2,'#fff')
   }
   if(kind==='Sport')for(let x of [0,768]){
     group('translate('+x+' 0)')
     s+='<path fill="#26313e" d="M60 0H161L310 388V640L161 1024H60L207 630V400Z"/>'
     s+='<path fill="#586979" d="M184 0H204L355 388V640L204 1024H184L333 640V388Z"/>'
     for(let y=0;y<6;y++)rect(225,451+y*21,67,6,'#b9c9cc')
     end()
   }
 }
 rect(1536,0,512,1024,'#414950')
 group('translate(1792 256)')
 for(const [r,color] of [[248,'#7d8488'],[236,'#252d36'],[228,'#b8bfc1'],[209,'#343c45'],[201,deep],[187,accent],[177,'#58616a'],[168,'#c7cccb'],[144,'#8e979b'],[141,'#aeb6b9']])disc(0,0,r,color)
 for(let i=0;i<32;i++){group('rotate('+(i*11.25)+')');bolt(218,0,5);if(i%2==0)bolt(156,0,3);end()}
 if(kind==='Tank'){
    disc(0,0,98,'#343a41');disc(0,0,89,accent);disc(0,0,72,'#5c6368')
    for(let i=0;i<6;i++){group('rotate('+(i*60)+')');rect(58,-7,34,14,'#d3d4cf',3);end()}
 }
 rect(-61,-23,122,46,'#343e48',4);label(-48,11,name,30,'#e5e7e4')
 end()
 rect(1536,512,512,512,'#727b82')
 for(let i=0;i<16;i++){rect(1536+i*32,512,5,512,'#46505a');rect(1538+i*32,512,2,512,'#abb3b5')}
 for(let i=0;i<8;i++){rect(1536,522+i*68,512,7,'#283039');rect(1536,523+i*68,512,3,'#a4aaab')}
 s+='</svg>'
 const {data,info}=await sharp(Buffer.from(s)).removeAlpha().raw().toBuffer({resolveWithObject:true})
 let seed=405
 for(let i=0;i<data.length;i+=3){
   seed=(Math.imul(seed,1664525)+1013904223)>>>0
   const k=(seed>>>30)-1
   for(let j=i;j<i+3;j++)data[j]=Math.min(255,Math.max(0,data[j]+k))
 }
 fs.writeFileSync(folder+'/LF_'+kind+'.dds',await require('./atlas-dds.cjs')(data,info))
}
Promise.all(bodies.map(skin)).catch(e=>{console.error(e);process.exitCode=1})

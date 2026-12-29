// Original procedural masks for the luminous point and the pixel spirits.
// All coordinates are local to the effect. No source images are needed.
const fs=require('node:fs'),z=require('node:zlib'),path=require('node:path');
const {exp,abs,round,min,max}=Math;
const out=path.resolve(__dirname,'..','Content');
const int=n=>{let b=Buffer.alloc(4);b.writeUInt32BE(n);return b};
function chunk(key,body){
 const bytes=Buffer.concat([Buffer.from(key),body]);let crc=-1;
 for(const b of bytes){crc^=b;for(let j=0;j<8;j++)crc=(crc>>>1)^((crc&1)?0xedb88320:0)}
 return Buffer.concat([int(body.length),bytes,int((crc^-1)>>>0)]);
}
const clamp=t=>min(1,max(0,t)),gauss=(v,r)=>exp(-v*v/(r*r));
function mask(name,w,h,fn){
 const n=w*4+1, data=Buffer.alloc(n*h);
 for(let y=0;y<h;y++)for(let x=0;x<w;x++){
  const p=fn(x+.5,y+.5);if(!p)continue;
  // SpriteBatch adds RGB directly for emissive draws (vertex alpha = 0).
  // The tModLoader rawimg packer preserves nonzero-alpha RGB verbatim.
  // Store premultiplied energy once, even for nearly transparent texels.
  const at=n*y+1+x*4,a=round(clamp(p[3]/255)*255);
  for(let i=0;i<3;i++) data[at+i]=round(clamp(p[i]/255)*a);
  data[at+3]=a;
 }
 fs.writeFileSync(path.join(out,name+'.png'),Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),
 chunk('IHDR',Buffer.concat([int(w),int(h),Buffer.from([8,6,0,0,0])])),
 chunk('IDAT',z.deflateSync(data,{level:9})),chunk('IEND',Buffer.alloc(0))]));
}
// Additive falloff: luminous core, soft warm halo, terminal spark.
mask('TipRadiance',128,64,(x,y)=>{
 let u=x-32,v=y-32,fade=clamp((95-u)/13),gate=clamp((u+31)/17)*clamp((31-abs(v))/9);
 let haze=gauss(u-13,37)*gauss(v,15), ember=gauss(u-10,20)*gauss(v,8);
 let spine=gauss(v,1.05+3.6*gauss(u-13,32))*gauss(u-16,58)*clamp((u+9)/16);
 let ray=gauss(v,.85)*gauss(u-38,55)*clamp((u+6)/10);
 let c=.40*haze+.85*ember+1.08*spine+.91*ray;
 return [255,103+95*spine+65*ray+47*ember,64+122*spine+75*ray+28*ember,255*fade*gate*c];
});

// 3 hand-keyed pairs of wings. One source pixel per world pixel at 100% zoom.
// Each line describes the upper silhouette. Mirror the wings, then set the
// two rows of the thorax and tail separately for a crisp dorsal highlight.
const colors={
    d:[94,19,46,215], r:[216,34,50,248], t:[251,64,63,250],
    c:[255,140,101,255], h:[255,233,180,255], w:[255,251,231,255],
    a:[255,202,198,224], p:[248,125,144,184], v:[224,67,101,139],
    b:[133,31,71,130], g:[255,241,234,201]
};
const poses=[
 [
   '.................ap...',
   '......pa........awg...',
   '......gga......agpv...',
   '.......agp....agpv....',
   '........app..agpv.....',
   '.........pvpagpv......',
   '..........prhtv.ddd...',
   '....dd.d.drrctrrhwt...',
   '.rcttcttcttchhctctrr..'
 ],[
   '......................',
   '......................',
   '......................',
   '....pagp........paga..',
   '.....vagap....pagapv..',
   '.......vppap.agpv.....',
   '..........prhtv.ddd...',
   '....dd.d.drrctrrhwt...',
   '.rcttcttcttchhctctrr..'
 ],[
   '......................',
   '......................',
   '......................',
   '......................',
   '......................',
   '......paaap...paga....',
   '........vpprhtp.ddd...',
   '....dd.d.drrctrrhwt...',
   '.rcttcttcttchhctctrr..'
 ]
];
mask('SpiritPixels',22,60,(x,y)=>{
 const frame=Math.floor(y/20),row=Math.floor(y)%20-1;
 if(row<0||row>=18)return;
 const line=row===9?'.ddrrdrrdrrrtttrtrrd..':poses[frame][row<9?row:17-row];
 if(line.length!==22)throw Error(line);
 return colors[line[Math.floor(x)]];
});

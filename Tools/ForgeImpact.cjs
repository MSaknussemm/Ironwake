// Offline native pixel animation and foley. Run with Node, no dependencies.
const fs=require('node:fs'),z=require('node:zlib'),path=require('node:path');
const {sin,cos,PI,exp,pow,hypot,sqrt,abs,min,max,floor,round,atan2}=Math;
const out=path.resolve(__dirname,'..','Content'), tau=2*PI;
const N=160, cols=5, W=N*cols,H=N*8, stride=4*W+1, raw=Buffer.alloc(H*stride);
const sat=x=>max(0,min(1,x)),ease=x=>1-pow(1-sat(x),3);
const ember=0xf7caff,hot=0xfffaff,core=0xce86ff,purple=0x984be9,violet=0x712dd1,
      shell=0x4e2796,mid=0x342354,cold=0x201731,ink=0x110e20,silver=0xbad9ff;
let seed=17771;
const rand=()=>((seed=(Math.imul(1664525,seed)+1013904223)>>>0)/4294967296);
const rays=Array.from({length:38},(_,i)=>({a:tau*(i+rand()*.7)/38,s:rand(),p:rand(),delay:floor(rand()*4)}));
const smoke=Array.from({length:22},(_,i)=>({a:tau*(i+rand()*.6)/22,s:rand(),p:rand(),v:rand()}));
for(let wall=0;wall<=1;wall++)for(let frame=0;frame<20;frame++){
 const x0=frame%cols*N,y0=(wall*4+floor(frame/cols))*N;
 const t=frame,side=wall!==0;
 function px(x,y,c,a=1){
   if(a<=.002||x< -77||y< -77||x>76||y>76||side&&y>5)return;
   let o=(y0+80+round(y))*stride+1+(x0+80+round(x))*4;
   a=sat(a);let a2=(1-a)*raw[o+3]/255,k=a+a2;
   for(let channel=0;channel<3;channel++){
     let v=c>>(16-8*channel)&255;
     raw[o+channel]=round((v*a+raw[o+channel]*a2)/k);
   }
   raw[o+3]=round(255*k);
 }
 function disc(x,y,r,c,a){
   for(let j=-floor(r);j<=r;j++){
     let w=floor(sqrt(max(0,r*r-j*j)));
     for(let k=-w;k<=w;k++)px(x+k,y+j,c,a);
   }
 }
 function stroke(x,y,x2,y2,width,c,a,tail=0){
   let steps=max(1,round(max(abs(x2-x),abs(y2-y))));
   for(let k=0;k<=steps;k++){
     let f=k/steps;
     disc(round(x+(x2-x)*f),round(y+(y2-y)*f),width*(1-f)+tail*f,c,a);
   }
 }
 // A leading pressure edge and a thinner, broken inner edge. 68px = hit radius.
 let wave=68*ease((t+1)/7),fade=sat((14-t)/10);
 for(let y=-72;y<=72;y++)for(let x=-72;x<=72;x++){
   let r=hypot(x+.5,y+.5),a=atan2(y+.5,x+.5),delta=wave-r;
   let tooth=sin(a*9+.31*t)+.34*sin(a*17-.21*t)+.19*sin(a*29);
   if(delta>=-1&&delta<10)px(x,y,violet,.28*fade*(1-delta/10));
   if(delta>=0&&delta<2.6+tooth*.72 && tooth>(t-7)*.29-.55)px(x,y,purple,fade*.95);
   if(delta>=0&&delta<1.35 && tooth>(t-7)*.25-.35)px(x,y,ember,fade);
   if(abs(r-.84*wave)<.83&&tooth>.32)px(x,y,core,.8*fade);
 }
 // Billows: independent lobes with illuminated rims and rising shadow pockets.
 for(const [i,q] of smoke.entries()){
   let a=side?PI+q.a*.5:q.a,age=t-(i%3)*.76;
   if(age<0)continue;
   let r=(19+q.s*30)*ease((age+1)/11);
   let X=cos(a)*r,Y=sin(a)*r-.039*age*age,opacity=.89*sat((19-age-q.v*4)/9);
   let R=(6+q.v*8)*ease((age+1)/7)*sat((20-age)/10);
   if(R<1||opacity<.01)continue;
   disc(X,Y,R,ink,opacity);
   disc(X-.5,Y-1,R*.91,age<6?shell:mid,opacity);
   disc(X-R*.22,Y-R*.27,R*.62,age<5?purple:age<10?shell:mid,opacity);
   disc(X+R*.11,Y+R*.10,R*.79,age<5?mid:cold,opacity);
   disc(X+R*.33,Y+R*.32,R*.5,ink,opacity*.83);
   if(age<9)disc(X*.82,Y*.82,R*.65,age<4?core:purple,.72*sat((9-age)/5));
 }
 // Bright hot core breaks apart, revealing the hollow centre of the explosion.
 if(t<11){
   let front=(side?44:40)*ease((t+1)/5),hole=front*sat((t-2)/8);
   for(let y=-61;y<=61;y++)for(let x=-61;x<=61;x++){
     let r=hypot(x+.5,y+.5),a=atan2(y+.5,x+.5);
     let s=sin(a*8+.15)+.53*sin(a*13-.17*t)+.3*cos(a*19+.12*t);
     let dent=front*(1+.16*s),inner=hole*(1-.26*s);
     if(r>=dent||r<inner)continue;
     let level=(r-inner)/max(1,dent-inner);
     let c=level<.26?hot:level<.5?ember:level<.69?core:level<.84?purple:violet;
     px(x,y,c,sat((10.5-t)/5)*(.86+.14*cos(a*5)));
   }
 }
 // Eight tapering impact blades echo the broad facets of the weapon.
 if(t<9)for(let i=0;i<12;i++){
   let a=side?PI+PI*(i+.4)/12:tau*(i+.28)/12,
     u=cos(a),v=sin(a),r=(i%2?62:44)*ease((t+2)/6),start=r*sat((t-1)/8);
   let k=sat((8.6-t)/6);
   stroke(u*start,v*start,u*r,v*r,k*4.1,purple,k);
   stroke(u*start,v*start,u*r*.98,v*r*.98,k*2.5,ember,k);
   stroke(u*start,v*start,u*r*.88,v*r*.88,k*1.55,hot,k);
 }
 for(const [i,q] of rays.entries()){
   let age=t-q.delay;
   if(age<0)continue;
   let a=side?PI+q.a*.5:q.a;
   let speed=(3.5+q.s*4.6),dist=8+speed*10*(1-exp(-age*.119));
   let X=dist*cos(a),Y=dist*sin(a)+age*age*.068;
   let fade=sat((20-t)/6),size=1+q.p*1.4;
   if(i%3!==0){
     let l=(3+q.p*9)*sat((15-t)/9);
     stroke(X-cos(a)*l,Y-sin(a)*l,X,Y,0,purple,fade*.94);
     stroke(X-cos(a)*l*.6,Y-sin(a)*l*.6,X,Y,0,i%2?ember:silver,fade);
     if(t%6==i%6){stroke(X-2,Y,X+2,Y,0,hot,fade);stroke(X,Y-2,X,Y+2,0,hot,fade);}
   }else{
     let angle=q.p*tau+age*(q.s-.5)*.8,u=cos(angle)*size,v=sin(angle)*size;
     stroke(X-u,Y-v,X+u*1.7,Y+v*1.7,1.9,ink,fade,1.1);
     stroke(X-u,Y-v,X+u*1.25,Y+v*1.25,1,mid,fade);
     stroke(X-u,Y-v-1,X+.5*u,Y+.5*v-1,0,age<9?silver:core,fade);
   }
 }
 // Tile contact accent: two short surface cracks that fade without changing tiles.
 if(side&&t<12)for(const dir of [-1,1]){
   for(let j=0;j<6;j++){
     let x=j*11,k=sat((11-t)/5)*sat((wave-x)/5);
     stroke(dir*x,4-j%3,dir*(x+11),4-(j+1)%3,1,shell,k,1);
     stroke(dir*x,3-j%3,dir*(x+11),3-(j+1)%3,0,ember,k);
   }
 }
}
// Premultiply the completed pixels exactly once for the in-game blend state.
for(let y=0;y<H;y++)for(let x=0;x<W;x++){
 const o=y*stride+1+x*4;
 for(let i=0;i<3;i++)raw[o+i]=round(raw[o+i]*raw[o+3]/255);
}
function int(n){let b=Buffer.alloc(4);b.writeUInt32BE(n);return b}
function chunk(key,body){
 let bytes=Buffer.concat([Buffer.from(key),body]),crc=-1;
 for(let b of bytes){crc^=b;for(let j=0;j<8;j++)crc=(crc>>>1)^((crc&1)?0xedb88320:0)}
 return Buffer.concat([int(body.length),bytes,int((crc^-1)>>>0)]);
}
fs.writeFileSync(path.join(out,'ImpactAtlas.png'),Buffer.concat([Buffer.from('89504e470d0a1a0a','hex'),
 chunk('IHDR',Buffer.concat([int(W),int(H),Buffer.from([8,6,0,0,0])])),
 chunk('IDAT',z.deflateSync(raw,{level:9})),chunk('IEND',Buffer.alloc(0))]));
// Short, non-musical collision sound. Single-cycle thump, steel tick and debris.
const sr=44100,count=floor(sr*.57),wav=Buffer.alloc(44+count*2);
wav.write('RIFF');wav.writeUInt32LE(36+2*count,4);wav.write('WAVEfmt ',8);wav.writeUInt32LE(16,16);
wav.writeUInt16LE(1,20);wav.writeUInt16LE(1,22);wav.writeUInt32LE(sr,24);wav.writeUInt32LE(2*sr,28);
wav.writeUInt16LE(2,32);wav.writeUInt16LE(16,34);wav.write('data',36);wav.writeUInt32LE(2*count,40);
let deep=0,midrange=0,bass=0;
const chips=Array.from({length:13},()=>[.042+rand()*.255,1600+rand()*5100]);
for(let i=0;i<count;i++){
 let t=i/sr,n=2*rand()-1;
 deep+=.023*(n-deep);midrange+=.175*(n-midrange);bass+=.008*(deep-bass);
 let s=(sin(tau*(46*t+2.4*(1-exp(-t*64))))*.75+2.9*deep)*exp(-12*t)
  +(deep-bass)*4.5*exp(-9*t)+midrange*.91*exp(-15*t)+n*.68*exp(-110*t);
 for(let [start,f] of chips){let v=t-start;if(v>=0)s+=.126*(n+sin(f*tau*v))*exp(-166*v);}
 wav.writeInt16LE(round(26600*Math.tanh(s*1.16)*sat(t*1200)*sat((.57-t)*15)),44+i*2);
}
fs.writeFileSync(path.join(out,'Impact.wav'),wav);

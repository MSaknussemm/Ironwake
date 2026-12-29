// Offline Foley for a small steel edge. Mono PCM, no external samples.
const fs=require('node:fs'),path=require('node:path');
const rate=44100,count=Math.round(.125*rate),wav=Buffer.alloc(44+count*2);
wav.write('RIFF');wav.writeUInt32LE(wav.length-8,4);wav.write('WAVEfmt ',8);
wav.writeUInt32LE(16,16);wav.writeUInt16LE(1,20);wav.writeUInt16LE(1,22);
wav.writeUInt32LE(rate,24);wav.writeUInt32LE(rate*2,28);
wav.writeUInt16LE(2,32);wav.writeUInt16LE(16,34);wav.write('data',36);
wav.writeUInt32LE(count*2,40);
const {sin,PI,exp,tanh,min}=Math;
let seed=37,low=0,fast=0;
for(let i=0;i<count;i++){
  let t=i/rate,x=((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/2147483648-1);
  fast+=.61*(x-fast);low+=.13*(fast-low);
  let scrape=(fast-low)*(1.45*exp(-65*t)+.43*exp(-1700*(t-.025)**2));
  let metal=0;
  for(const [hz,weight,decay] of [[1567,.29,57],[2957,.31,34],[4791,.2,69],[8123,.09,82]])
    metal+=sin(2*PI*hz*(t+.00038*(1-exp(-78*t))))*weight*exp(-decay*t);
  let y=tanh(1.2*(scrape+metal))*min(1,i/32,(count-i)/340);
  wav.writeInt16LE(Math.round(y*26000),44+i*2);
}
fs.writeFileSync(path.join(__dirname,'..','Content','SteelCut.wav'),wav);

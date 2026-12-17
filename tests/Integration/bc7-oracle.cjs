const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
const [phase,output]=process.argv.slice(2);
const decode=require(path.join(path.resolve(phase),'review-bc7.cjs'));
const width=128,height=512,blocks=(width/4)*(height/4);
const dds=Buffer.alloc(148+16*blocks);
const alpha=Buffer.alloc(width*height);
dds.write('DDS ');
for(const [offset,value] of [[4,124],[12,height],[16,width],[76,32],[80,4],[128,99],[132,3],[140,1]])dds.writeUInt32LE(value,offset);
dds.write('DX10',84);
const rgba=Buffer.alloc(64);
let state=61965;
for(let i=0;i<blocks;i++){
  const mode=i%8,start=148+i*16;
  for(let j=0;j<16;j++){
    state^=state<<13;state^=state>>>17;state^=state<<5;
    dds[start+j]=state&255;
  }
  dds[start]=(dds[start]&~((1<<(mode+1))-1))|(1<<mode);
  decode(dds,start,rgba);
  const x=(i%(width/4))*4,y=Math.floor(i/(width/4))*4;
  for(let v=0;v<16;v++)alpha[(y+(v>>2))*width+x+(v&3)]=rgba[v*4+3];
}
assert.equal(blocks,4096);
fs.writeFileSync(path.join(output,'oracle.dds'),dds);
fs.writeFileSync(path.join(output,'oracle-alpha.bin'),alpha);

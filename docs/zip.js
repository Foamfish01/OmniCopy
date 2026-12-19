// Small ZIP writer for the already-compressed PNG files. No external scripts.
(() => {
  const table=Array.from({length:256},(_,n)=>{
    for(let k=0;k<8;k++)n=(n&1)?0xedb88320^(n>>>1):n>>>1;
    return n>>>0;
  });
  function checksum(data){
    let crc=-1;
    for(const x of data)crc=table[(crc^x)&255]^(crc>>>8);
    return (crc^-1)>>>0;
  }
  globalThis.omniZip=async entries=>{
    const local=[],index=[];
    let offset=0,total=0;
    for(const {name,blob} of entries){
      const label=new TextEncoder().encode(name),bytes=new Uint8Array(await blob.arrayBuffer());
      const sum=checksum(bytes);
      for(const central of [false,true]){
        const h=new Uint8Array(central?46:30),view=new DataView(h.buffer);
        const u16=(i,v)=>view.setUint16(i,v,true),u32=(i,v)=>view.setUint32(i,v,true);
        u32(0,central?0x02014b50:0x04034b50);
        const d=central?6:4;
        if(central){u16(4,20);u32(42,offset)}
        u16(d,20);u16(d+2,0x800);u16(d+8,33);
        u32(d+10,sum);u32(d+14,bytes.length);u32(d+18,bytes.length);u16(d+22,label.length);
        if(central){index.push(h,label);total+=h.length+label.length}
        else local.push(h,label,bytes);
      }
      offset+=30+label.length+bytes.length;
    }
    const end=new DataView(new ArrayBuffer(22));
    end.setUint32(0,0x06054b50,true);
    end.setUint16(8,entries.length,true);end.setUint16(10,entries.length,true);
    end.setUint32(12,total,true);end.setUint32(16,offset,true);
    return new Blob([...local,...index,end],{type:'application/zip'});
  };
})();

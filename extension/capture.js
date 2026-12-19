(() => {
  if(globalThis.__omniClose){globalThis.__omniClose();return}
  const engine=globalThis.OmniEngine;
  const host=document.createElement('div');
  host.style.cssText='all:initial!important;position:fixed!important;inset:0!important;z-index:2147483647!important;display:block!important;pointer-events:auto!important';
  const root=host.attachShadow({mode:'closed'});
  const style=document.createElement('style');
  style.textContent=':host{color-scheme:light}*{box-sizing:border-box;font-family:"Segoe UI","Microsoft YaHei",sans-serif;line-height:1.5;color:#172039;font-size:14px}button{cursor:pointer;border:none;background:#eff2f7;padding:8px 14px;border-radius:9px;font-weight:550;transition:background .15s}button:focus-visible{outline:3px solid #7592ff;outline-offset:1px}button:hover{background:#dce5ff}button:disabled{opacity:.55;cursor:wait}button.primary{background:#2547ed;color:white}.primary:hover{background:#1837c5}.mask{position:fixed;inset:0;cursor:crosshair;touch-action:none;user-select:none;background:#17245538}.rect{position:absolute;border:2px solid #3765ff;box-shadow:0 0 0 9999px #09143970;pointer-events:none}.tip{position:fixed;top:20px;left:50%;transform:translateX(-50%);padding:11px 19px;color:white;background:#13203b;border-radius:14px;box-shadow:0 5px 24px #0003;pointer-events:none;max-width:95vw}.backdrop{position:fixed;inset:0;background:#111a3352;display:grid;place-items:center;padding:12px}.panel{width:min(650px,100%);max-height:95vh;overflow:auto;border-radius:19px;background:white;box-shadow:0 20px 80px #10163255;padding:20px}.row{display:flex;align-items:center;gap:8px;flex-wrap:wrap}.head{margin-bottom:14px}.head b{font-size:19px;letter-spacing:-.7px}.head img{width:28px;height:28px}.muted{color:#626c81;font-size:12px}.spacer{flex:1}button.ghost{background:none;padding:6px 9px}.ghost:hover{background:#eef1fb}.tabs{gap:4px;margin-bottom:10px}.tabs button{background:transparent;font-size:13px;padding:7px 12px}.tabs button[aria-pressed=true]{color:#2444de;background:#e8edff}.preview{height:clamp(130px,37vh,340px);border-radius:11px;background:#f4f6fa;border:1px solid #dfe5ef;overflow:auto;overscroll-behavior:contain}.shot{width:100%;height:100%;object-fit:contain;display:block}.preview table{border-collapse:collapse;min-width:100%;background:white}.preview td{border:1px solid #e3e7f0;padding:8px;white-space:pre;max-width:340px;overflow:hidden;text-overflow:ellipsis;font-size:13px}.preview tr:first-child td{background:#e7eeff;position:sticky;top:0}.preview pre{margin:0;white-space:pre-wrap;overflow-wrap:anywhere;padding:13px}.gallery{display:grid;grid-template-columns:repeat(auto-fit,minmax(105px,1fr));gap:8px;padding:10px}.gallery button{background:white;overflow:hidden;border:1px solid #dee5ed;padding:6px}.gallery button:hover{border-color:#2547ed}.gallery img{display:block;width:100%;height:105px;object-fit:contain}.gallery small{display:block;font-size:12px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}.bottom{margin-top:12px}.status{margin-top:10px;min-height:21px;font-size:13px;color:#42506e;overflow-wrap:anywhere}.status.bad{color:#ad3512}.help{color:#2547ed}.note{font-size:12px;color:#59627a;margin-top:6px}';
  root.append(style);
  const dom=(tag,cls,text)=>{
    const el=document.createElement(tag);
    if(cls)el.className=cls;
    if(text!==undefined)el.textContent=text;
    return el;
  };
  const add=(p,tag,cls,text)=>{const el=dom(tag,cls,text);p.append(el);return el};
  const btn=(p,label,fn,cls='')=>{
    const b=add(p,'button',cls,label);b.type='button';b.addEventListener('click',fn);return b;
  };
  const abort=new AbortController();
  const listen=(target,type,handler,opts={})=>target.addEventListener(type,handler,{...opts,signal:abort.signal});
  const oldFocus=document.activeElement;
  const close=()=>{
    abort.abort();host.remove();delete globalThis.__omniClose;
    if(oldFocus instanceof HTMLElement && oldFocus.isConnected && document.activeElement===document.body)oldFocus.focus({preventScroll:true});
  };
  globalThis.__omniClose=close;
  const msg=body=>chrome.runtime.sendMessage(body);
  const help=()=>msg({action:'help'});
  document.documentElement.append(host);
  const mask=add(root,'div','mask'),tip=add(mask,'div','tip','拖动框选网页内容　·　Esc 退出');
  let start,rect,box,phase='pick';
  listen(window,'keydown',e=>{
    if(e.key==='Escape'){e.preventDefault();e.stopImmediatePropagation();close()}
    if(phase!=='show'&&['PageUp','PageDown','ArrowUp','ArrowDown',' '].includes(e.key))e.preventDefault();
  },{capture:true});
  listen(window,'wheel',e=>{if(phase!=='show')e.preventDefault()},{passive:false,capture:true});
  listen(mask,'contextmenu',e=>{e.preventDefault();close()});
  function update(e){
    const x=Math.min(innerWidth,Math.max(0,e.clientX)),y=Math.min(innerHeight,Math.max(0,e.clientY));
    box={x:Math.min(x,start.x),y:Math.min(y,start.y),width:Math.abs(start.x-x),height:Math.abs(start.y-y)};
    for(const [key,v] of Object.entries(box))rect.style[({x:'left',y:'top'})[key]||key]=v+'px';
    tip.textContent=Math.round(box.width)+' × '+Math.round(box.height)+'　·　松开提取';
  }
  listen(mask,'pointerdown',e=>{
    if(e.button!==0||start||phase!=='pick')return;
    e.preventDefault();e.stopPropagation();
    mask.setPointerCapture(e.pointerId);
    start={x:e.clientX,y:e.clientY};
    rect=add(mask,'div','rect');mask.style.background='none';update(e);
  });
  listen(mask,'pointermove',e=>{if(start)update(e)});
  listen(mask,'pointercancel',close);
  listen(mask,'pointerup',async e=>{
    if(!start||phase!=='pick')return;
    update(e);start=null;
    if(box.width<8||box.height<8){rect.remove();mask.style.background='';tip.textContent='范围太小，请重新框选';return}
    phase='reading';mask.remove();host.style.setProperty('pointer-events','none','important');
    const {scrollX:sx,scrollY:sy,innerWidth:w,innerHeight:h}=window;
    try{
      await new Promise(ok=>requestAnimationFrame(()=>requestAnimationFrame(ok)));
      if(abort.signal.aborted)return;
      const result=engine.collect(box);
      const {data,error}=await msg({action:'capture'});
      if(error)throw Error(error);
      if(w!==innerWidth||h!==innerHeight||sx!==scrollX||sy!==scrollY)throw Error('页面位置变了，请重新框选。');
      const screen=new Image();screen.src=data;await screen.decode();
      const crop=b=>render(screen,b.x*screen.width/w,b.y*screen.height/h,b.width*screen.width/w,b.height*screen.height/h,5000000);
      result.shot=crop(box);
      let remain=10000000;
      result.images=result.images.map((item,i)=>{
        let data,mode='网页图';
        try{
          const image=item.el;
          const limit=Math.min(2200000,Math.floor(remain/(result.images.length-i)));
          const pixels=image.naturalWidth*image.naturalHeight;
          if(pixels>limit)mode='已缩小';
          data=render(image,0,0,image.naturalWidth,image.naturalHeight,limit);
          remain-=Math.min(pixels,limit);
        }catch{
          mode='屏幕裁图';
          const r=item.r,x=Math.max(r.left,box.x),y=Math.max(r.top,box.y);
          const bw=Math.min(r.right,box.x+box.width)-x,bh=Math.min(r.bottom,box.y+box.height)-y;
          data=render(screen,x*screen.width/w,y*screen.height/h,bw*screen.width/w,bh*screen.height/h,300000);
        }
        return {data,mode,name:String(i+1).padStart(2,'0')+'-'+(item.name||'image').replace(/[^\p{L}\p{N} _-]/gu,'').slice(0,48).trim()+'.png'};
      });
      if(!abort.signal.aborted)panel(result);
    }catch(err){
      if(abort.signal.aborted)return;
      phase='show';host.style.setProperty('pointer-events','auto','important');
      const bg=add(root,'div','backdrop'),p=add(bg,'div','panel row');
      add(p,'span','',err.message.includes('MAX_CAPTURE')?'截图太频繁，请稍后重试。':err.message);
      btn(p,'重试',retry,'primary');btn(p,'关闭',close);
    }
  });
  function retry(){close();msg({action:'retry'}).catch(()=>{})}
  function render(img,x,y,w,h,limit){
    const scale=Math.min(1,Math.sqrt(limit/Math.max(1,w*h)),8192/w,8192/h);
    const c=document.createElement('canvas');
    c.width=Math.max(1,Math.round(w*scale));c.height=Math.max(1,Math.round(h*scale));
    c.getContext('2d').drawImage(img,x,y,w,h,0,0,c.width,c.height);
    const url=c.toDataURL('image/png');c.width=c.height=1;
    if(!url.startsWith('data:image/png;'))throw Error('图片过大，请缩小选区。');
    return url;
  }
  function png(url){return new Blob([Uint8Array.from(atob(url.split(',')[1]),x=>x.charCodeAt(0))],{type:'image/png'})}
  function download(blob,name){
    const a=dom('a');a.href=URL.createObjectURL(blob);a.download=name;
    a.click();setTimeout(()=>URL.revokeObjectURL(a.href),30000);
  }
  function panel(data){
    phase='show';host.style.setProperty('pointer-events','auto','important');
    const {rows,links,images,text,shot,kind}=data;
    const bg=add(root,'div','backdrop'),p=add(bg,'section','panel');
    p.role='dialog';p.ariaLabel='OmniCopy 框选结果';p.setAttribute('aria-modal','true');
    const top=add(p,'div','row head');
    const icon=add(top,'img');icon.src=chrome.runtime.getURL('icons/48.png');icon.alt='';
    add(top,'b','','OmniCopy');add(top,'span','muted',kind);add(top,'span','spacer');
    btn(top,'重选',retry,'ghost');btn(top,'帮助',help,'ghost help');btn(top,'关闭',close,'ghost');
    const tabs=add(p,'div','row tabs'),preview=add(p,'div','preview');
    const bottom=add(p,'div','row bottom'),status=add(p,'div','status');
    status.role='status';
    const say=(s,bad=false)=>{status.textContent=s;status.classList.toggle('bad',bad)};
    if(data.truncated)add(p,'div','note','内容较多，部分结果已省略。缩小选区可继续提取。');
    if(images.some(i=>i.mode!=='网页图'))add(p,'div','note','部分图片受跨域或尺寸限制，实际来源见图片页。');
    const options=[['shot','截图'],['rows','表格',rows.length],['images','图片',images.length],
      ['links','链接',links.length],['text','文字',text?null:0]].filter(o=>o[2]!==0);
    let current='shot';
    const write=async (type,item)=>{
      try{
        if(!navigator.clipboard?.write)throw Error('请在 HTTPS 网页使用剪贴板，或直接保存。');
        const formats={};
        if(type==='shot'||type==='images')formats['image/png']=png(item||shot);
        else{
          const raw=type==='rows'?engine.tsv(rows):type==='links'?engine.md(links):text;
          formats['text/plain']=new Blob([raw],{type:'text/plain'});
          if(type==='rows')formats['text/html']=new Blob([engine.html(rows)],{type:'text/html'});
        }
        await navigator.clipboard.write([new ClipboardItem(formats)]);
        say('已复制，可以切换窗口粘贴。');
      }catch(e){say(e.message||'复制失败，请保存文件。',true)}
    };
    function select(name){
      current=name;preview.replaceChildren();bottom.replaceChildren();preview.scrollTop=preview.scrollLeft=0;
      for(const b of tabs.children)b.setAttribute('aria-pressed',String(b.dataset.name===name));
      if(name==='shot'){
        const img=add(preview,'img','shot');img.src=shot;img.alt='选区截图';
      }else if(name==='images'){
        const g=add(preview,'div','gallery');
        images.forEach(item=>{
          const b=btn(g,'',()=>write('images',item.data));
          const img=add(b,'img');img.src=item.data;img.alt=item.name;
          add(b,'small','',item.mode);b.title='复制 '+item.name;
        });
      }else if(name==='rows'){
        const table=add(preview,'table');
        for(const r of rows){const tr=add(table,'tr');for(const s of r){const td=add(tr,'td','',s);td.title=s}}
      }else add(preview,'pre','',name==='links'?engine.md(links):text);
      const smart=btn(bottom,'智能粘贴',async()=>{
        smart.disabled=true;
        try{
          const packet={shot,rows:rows.map(r=>r.map(engine.safe)),text:text||engine.md(links),images:images.map(i=>i.data)};
          if(JSON.stringify(packet).length>24000000)throw Error('选区数据过大，请缩小选区或单独导出。');
          const res=await msg({action:'smart',packet});
          if(res.missing){say('未连接 Windows 助手。请在「帮助」中查看安装方法，也可直接复制或保存。',true);return}
          if(!res.ok)throw Error(res.error||'无法启用智能粘贴。');
          say('已就绪。10 分钟内切换到目标窗口后按 Ctrl+V。重新复制或退出托盘即可结束。');
        }catch(e){say(e.message,true)}finally{smart.disabled=false}
      },'primary');
      const labels={shot:'截图',rows:'表格',links:'Markdown',text:'文字'};
      if(name!=='images')btn(bottom,'复制'+labels[name],()=>write(name));
      if(name==='links')btn(bottom,'复制网址',async()=>{
        try {await navigator.clipboard.writeText(links.map(a=>a[1]).join('\n'));say('已复制网址。')}
        catch{say('复制失败，请使用保存。',true)}
      });
      const ext={shot:'png',rows:'csv',images:'zip',links:'md',text:'txt'}[name];
      btn(bottom,'保存 '+ext.toUpperCase(),async()=>{
        try{
          const blob=name==='shot'?png(shot):name==='images'?await omniZip(images.map(i=>({name:i.name,blob:png(i.data)}))):
           new Blob([name==='rows'?engine.csv(rows):name==='links'?engine.md(links):text],{type:'text/plain;charset=utf-8'});
          download(blob,'OmniCopy-'+Date.now()+'.'+ext);
          say('已请求下载，请查看浏览器下载记录。');
        }catch(e){say(e.message,true)}
      });
      say(name==='images'?'点选图片单独复制，也可打包保存全部图片。':'智能粘贴需安装 Windows 助手。直接复制和保存可独立使用。');
    }
    for(const [id,label,count] of options){
      const b=btn(tabs,label+(count?' '+count:''),()=>select(id));b.dataset.name=id;
    }
    select(current);
    tabs.firstElementChild.focus({preventScroll:true});
    listen(bg,'click',e=>{if(e.target===bg)close()});
    listen(p,'keydown',e=>{
      if(e.key==='Tab'){
        const buttons=[...p.querySelectorAll('button:enabled')],i=buttons.indexOf(root.activeElement);
        if(e.shiftKey && i===0){e.preventDefault();buttons.at(-1).focus()}
        if(!e.shiftKey && i===buttons.length-1){e.preventDefault();buttons[0].focus()}
      }
    });
  }
})();

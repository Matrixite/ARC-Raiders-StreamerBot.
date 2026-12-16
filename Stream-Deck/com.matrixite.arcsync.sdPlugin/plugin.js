const http = require('node:http');
const crypto = require('node:crypto');
const TOKEN = "REPLACE_WITH_LOCAL_BRIDGE_TOKEN";
const PORT = 18743, ACTION = 'com.matrixite.arcsync.sync', REFRESH = 'com.matrixite.arcsync.refresh';
const ACTION_NAMES=['ARC Tracker MCP + OBS Overlay C#','ARC Raiders - Weapon Overlay'];
const REFRESH_GAP_MS=10000;
const lastQueued=new Map();
let completion=null, refreshRunning=false, refreshNotice=null;
const refreshContexts=new Set(), refreshTitles=new Map();
const arg = name => process.argv[process.argv.indexOf(name)+1];
let ws, pending = null, bridgeReady = false, snapshot = null, notice = null;
const contexts = new Set(), titles = new Map();
function send(event,context,payload) {
  if(ws?.readyState!==WebSocket.OPEN)return;
  ws.send(JSON.stringify({event,context,...(payload?{payload}:{})}));
}
function fresh(){return snapshot && Date.now()-snapshot.seen < 15000;}
function display(){
  if(!bridgeReady)return 'BRIDGE\nERROR';
  if(pending)return 'SYNC\nWAIT';
  if(notice && Date.now()<notice.until && (!fresh() || !['cooldown','busy'].includes(snapshot.state)))return notice.text;
  if(!fresh())return 'OPEN\nSTASH';
  if(snapshot.state==='ready')return 'ARC SYNC\nREADY';
  if(snapshot.state==='cooldown'){
    const s=Math.max(0,Math.ceil((snapshot.deadline-Date.now())/1000));
    if(s===0)return 'CHECKING\nWAIT';
    return 'SYNC IN\n'+(snapshot.approx?'~':'')+String(Math.floor(s/60)).padStart(2,'0')+':'+String(s%60).padStart(2,'0');
  }
  return {busy:'SYNC\nBUSY',missing:'NO SYNC\nBUTTON',ambiguous:'CHECK\nPAGE'}[snapshot.state]||'WAIT\nSITE';
}
function render(){const value=display();for(const ctx of contexts){if(titles.get(ctx)!==value){send('setTitle',ctx,{title:value,target:0});titles.set(ctx,value);}}
  const label=refreshRunning?'OBS\nREFRESHING':refreshNotice&&Date.now()<refreshNotice.until?refreshNotice.text:'REFRESH\nOVERLAYS';
  for(const ctx of refreshContexts){if(refreshTitles.get(ctx)!==label){send('setTitle',ctx,{title:label,target:0});refreshTitles.set(ctx,label);}}
}
function doAction(name){return new Promise((resolve,reject)=>{
  const body=JSON.stringify({action:{name},args:{source:'ARC Tracker Sync V3.1'}});
  const req=http.request({hostname:'127.0.0.1',port:7474,path:'/DoAction',method:'POST',headers:{'Content-Type':'application/json','Content-Length':Buffer.byteLength(body)},timeout:5000},res=>{res.resume();res.on('end',()=>res.statusCode===204?resolve():reject(Error('HTTP '+res.statusCode)));});
  req.on('timeout',()=>req.destroy(Error('timeout')));req.on('error',reject);req.end(body);
});}
async function refreshOverlays(){
  if(refreshRunning)return {ok:true,skipped:true,message:'Overlay refresh already running; duplicate ignored'};
  refreshRunning=true;render();const results=[];
  try{for(const name of ACTION_NAMES){
      if(lastQueued.has(name)&&Date.now()-lastQueued.get(name)<REFRESH_GAP_MS){results.push({name,ok:true,skipped:true});continue;}
      try{await doAction(name);lastQueued.set(name,Date.now());results.push({name,ok:true});}catch(e){results.push({name,ok:false,error:e.message});}}
    const allSkipped=results.every(x=>x.skipped===true);
    const ok=results.every(x=>x.ok);refreshNotice={text:ok?(allSkipped?'OBS\nRECENT':'OBS\nQUEUED'):'OBS\nERROR',until:Date.now()+3500};
    console.log('ARC Overlay refresh:',JSON.stringify(results));return {ok,skipped:allSkipped,message:ok?(allSkipped?'Recent refresh; duplicate ignored':'Overlay actions requested (recent duplicates skipped)'):'Overlay refresh failed; check HTTP server/action names',results};
  }finally{refreshRunning=false;render();}
}
function updateState(input){
  if(!input||!['ready','cooldown','busy','missing','ambiguous','unknown'].includes(input.state))throw Error('Invalid state');
  const now=Date.now(), s=input.seconds, prev=snapshot;
  let deadline=0;
  if(input.state==='cooldown'){
    if(!Number.isInteger(s)||s<0||s>86400)throw Error('Invalid seconds');
    deadline=now+s*1000;
    // Repeated identical text must not restart the timer. A changed reading is authoritative.
    if(prev?.state==='cooldown'&&prev.seconds===s&&now-prev.seen<15000)deadline=prev.deadline;
  }
  snapshot={state:input.state,seconds:s,approx:input.approx===true,deadline,seen:now};
  render();
}
function finish(status){
  if(!pending)return;
  const {ctx,timer}=pending;clearTimeout(timer);pending=null;
  const labels={clicked:'SYNC\nCLICKED',disabled:'WAIT /\nBUSY',missing:'NO SYNC\nBUTTON',ambiguous:'CHECK\nPAGE',error:'SYNC\nERROR',timeout:'OPEN\nSTASH'};
  notice={text:labels[status]||'SYNC\nERROR',until:Date.now()+1800};
  if(contexts.has(ctx))send(status==='clicked'?'showOk':'showAlert',ctx);
  render();console.log('ARC Sync:',status);
}
function requestSync(ctx){
  if(!bridgeReady||pending||!fresh()||snapshot.state!=='ready'){send('showAlert',ctx);render();return;}
  completion=null;notice=null;pending={id:crypto.randomUUID(),ctx,claimed:false,timer:setTimeout(()=>finish('timeout'),30000)};render();
}
function authorised(req){if(TOKEN==="REPLACE_WITH_LOCAL_BRIDGE_TOKEN")return false;const a=Buffer.from(req.headers.authorization||'');const b=Buffer.from('Bearer '+TOKEN);return a.length===b.length&&crypto.timingSafeEqual(a,b);}
function json(res,status,obj){res.writeHead(status,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(obj));}
function readJson(req,res,fn){let body='';req.on('data',chunk=>{body+=chunk;if(body.length>4096)req.destroy();});req.on('end',()=>{try{fn(JSON.parse(body));}catch{json(res,400,{error:'invalid payload'});}});}
const server=http.createServer((req,res)=>{
  if(!authorised(req))return json(res,403,{error:'forbidden'});
  if(req.method==='POST'&&req.url==='/poll')return readJson(req,res,state=>{
    updateState(state);
    if(!pending||pending.claimed)return json(res,200,{id:null});
    if(state.state!=='ready'){finish('disabled');return json(res,200,{id:null});}
    pending.claimed=true;json(res,200,{id:pending.id});
  });
  if(req.method==='POST'&&req.url==='/result')return readJson(req,res,result=>{
    if(!pending||!pending.claimed||result.id!==pending.id)return json(res,409,{error:'expired'});
    if(!['clicked','disabled','missing','ambiguous','error'].includes(result.status))return json(res,400,{error:'invalid status'});
    if(result.state)updateState(result.state);
    // Avoid immediately reusing a stale READY reading after clicking.
    if(result.status==='clicked'&&snapshot?.state==='ready')updateState({state:'busy'});
    if(result.status==='clicked')completion={id:pending.id,expires:Date.now()+120000,used:false};
    finish(result.status);json(res,200,{ok:true});
  });
  if(req.method==='POST'&&req.url==='/complete')return readJson(req,res,result=>{
    if(!completion||completion.used||completion.id!==result.id||Date.now()>completion.expires)return json(res,409,{error:'expired or already handled'});
    if(result.status!=='confirmed'&&result.status!=='unconfirmed')return json(res,400,{error:'invalid completion'});
    completion.used=true;
    if(result.status==='unconfirmed')return json(res,200,{ok:false,message:'Sync completion not detected; use Refresh Overlays key'});
    refreshOverlays().then(value=>json(res,200,value)).catch(()=>json(res,200,{ok:false,message:'Overlay refresh failed'}));
  });
  json(res,404,{error:'not found; install bridge v3'});
});
server.on('error',err=>{bridgeReady=false;console.error('ARC Sync bridge:',err.code);render();});
server.listen(PORT,'127.0.0.1',()=>{bridgeReady=true;render();console.log('ARC Sync bridge ready');});
setInterval(render,250);
if(process.argv.includes('-port')){
  ws=new WebSocket('ws://127.0.0.1:'+arg('-port'));
  ws.addEventListener('open',()=>ws.send(JSON.stringify({event:arg('-registerEvent'),uuid:arg('-pluginUUID')})));
  ws.addEventListener('message',e=>{try{const msg=JSON.parse(e.data);if(msg.action===REFRESH){
      if(msg.event==='willAppear'){refreshContexts.add(msg.context);refreshTitles.delete(msg.context);render();}
      if(msg.event==='willDisappear'){refreshContexts.delete(msg.context);refreshTitles.delete(msg.context);}
      if(msg.event==='keyDown'){refreshContexts.add(msg.context);if(refreshRunning){send('showAlert',msg.context);return;}refreshOverlays().then(r=>send(r.ok?'showOk':'showAlert',msg.context));}
      return;
    }if(msg.action!==ACTION)return;
    if(msg.event==='willAppear'){contexts.add(msg.context);titles.delete(msg.context);render();}
    if(msg.event==='willDisappear'){contexts.delete(msg.context);titles.delete(msg.context);}
    if(msg.event==='keyDown'){contexts.add(msg.context);requestSync(msg.context);}
  }catch(err){console.error('ARC Sync event:',err.message);}});
  ws.addEventListener('close',()=>{server.close();process.exit(0);});
  ws.addEventListener('error',()=>console.error('Stream Deck connection error'));
}

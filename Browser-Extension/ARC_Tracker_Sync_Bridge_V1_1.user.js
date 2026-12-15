// ==UserScript==
// @name         Matrixite ARC Tracker Sync Bridge
// @namespace    com.matrixite.arcsync
// @version      1.1.0
// @description  Clicks the existing Sync now control only on request from your Stream Deck.
// @match        https://arctracker.io/stash*
// @grant        GM_xmlhttpRequest
// @grant        GM_registerMenuCommand
// @connect      127.0.0.1
// @run-at       document-idle
// @noframes
// ==/UserScript==
(function(){
  'use strict';
  if(location.origin!=='https://arctracker.io'||!/^\/stash\/?$/.test(location.pathname))return;
  const TOKEN='YOUR_TOKEN';
  const BASE='http://127.0.0.1:18743';
  let busy=false;
  let lastResult='No button press received yet';
  let status='Starting…';
  let panel=null;
  function render(){
    if(!panel){
      panel=document.createElement('div');
      panel.style.cssText='position:fixed;bottom:12px;right:12px;z-index:2147483647;max-width:380px;padding:10px 14px;background:#142224;color:#f4e9cb;border:1px solid #e6bf63;border-radius:8px;font:13px/1.5 Arial,sans-serif;white-space:pre-wrap;box-shadow:0 2px 10px #0008;pointer-events:none';
      document.body.appendChild(panel);
    }
    panel.textContent='ARC Sync Bridge v1.1\n'+status+'\n'+lastResult;
  }
  function report(value){status=value;render();}
  GM_registerMenuCommand('Show ARC Sync diagnostics',()=>render());
  render();
  const sleep=ms=>new Promise(r=>setTimeout(r,ms));
  function request(method,path,data){return new Promise((resolve,reject)=>{
    GM_xmlhttpRequest({method,url:BASE+path,headers:{Authorization:'Bearer '+TOKEN,'Content-Type':'application/json'},anonymous:true,timeout:2500,
      ...(data?{data:JSON.stringify(data)}:{}),onload:r=>{try{if(r.status!==200)throw Error('HTTP '+r.status);resolve(JSON.parse(r.responseText));}catch(e){reject(e);}},onerror:()=>reject(Error("Connection failed")),ontimeout:()=>reject(Error("Connection timed out")),onabort:()=>reject(Error("Request aborted"))});
  });}
  const normal=s=>String(s||'').replace(/\s+/g,' ').trim().toLowerCase();
  function matches(el){return [el.getAttribute('aria-label'),el.innerText,el.getAttribute('title'),el.value].some(t=>normal(t)==='sync now');}
  function visible(el){const st=getComputedStyle(el);return el.getClientRects().length>0&&st.display!=='none'&&st.visibility!=='hidden'&&!el.closest('[hidden],[inert]');}
  async function clickSync(){
    // Only exact, visible website controls. Never use a generic text click or guessed API endpoint.
    for(let attempt=0;attempt<4;attempt++){
      if(location.origin!=='https://arctracker.io'||!/^\/stash\/?$/.test(location.pathname))return 'missing';
      const found=[...document.querySelectorAll('button,[role="button"],input[type="button"],input[type="submit"]')].filter(e=>visible(e)&&matches(e));
      if(found.length>1)return 'ambiguous';
      if(found.length===1){const b=found[0];if(b.disabled||b.matches(':disabled')||b.closest('[aria-disabled="true"]'))return 'disabled';b.click();return 'clicked';}
      if(attempt<3)await sleep(500);
    }
    return 'missing';
  }
  async function poll(){
    if(busy)return;busy=true;
    try{
      const job=await request('GET','/claim');
      report('CONNECTED to Stream Deck');
      if(!job.id)return;
      lastResult='Sync request received…';render();
      let result='error';
      try{result=await clickSync();}catch(e){console.warn('[ARC Sync]',e);}
      const labels={clicked:'Sync now clicked (not completion)',disabled:'Sync button disabled / busy',missing:'Sync now button NOT FOUND',ambiguous:'Multiple Sync now buttons found',error:'Error clicking Sync now'};
      lastResult=labels[result]||result;render();
      await request('POST','/result',{id:job.id,status:result});
      console.info('[ARC Sync]',result);
    }catch(e){report('NOT CONNECTED: '+(e && e.message ? e.message : 'Unknown request error'));}
    finally{busy=false;}
  }
  setInterval(poll,1500);poll();
})();
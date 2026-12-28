// Only handles Codex's named local thread navigation after a native notification.
// No notification body, message text, account data or conversation IDs on disk.
import {execFile} from 'node:child_process';
import {randomUUID} from 'node:crypto';
import {join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {createInterface} from 'node:readline';
import {promisify} from 'node:util';
import {owned,pageSocket} from './guard-session.mjs';

export function isNotice(data) {
    const t=data?.notificationThread;
    return data?.type==='navigate-to-route' && t?.hostId==='local' &&
        typeof t.conversationId==='string' &&
        /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(t.conversationId) &&
        data.path==='/local/'+t.conversationId && data.state==null &&
        !data.threadSelection && !data.replace && !data.persistForReload;
}

export function parseFrame(line) {
    try {
        if(typeof line!=='string'||line.length>4096)return null;
        const frame=JSON.parse(line),{panes,generation}=frame;
        if(!Number.isInteger(generation)||generation<0||!Array.isArray(panes)||!panes.length||panes.length>3)return null;
        if(new Set(panes.map(p=>p.hwnd)).size!==panes.length ||new Set(panes.map(p=>p.slot)).size!==panes.length)return null;
        for(const p of panes){
            if(![p.slot,p.hwnd,p.x,p.y,p.w,p.h,p.dpi].every(Number.isSafeInteger)||
               p.slot<0||p.slot>2||p.hwnd<=0||p.dpi<48||p.dpi>960||
               ![p.shown,p.blank,p.busy].every(x=>typeof x==='boolean'))return null;
        }
        return frame;
    }catch{return null}
}
export function choose(rows,id,source) {
    const ordered=rows.slice().sort((a,b)=>a.slot-b.slot);
    const same=ordered.filter(p=>p.id===id);
    if(same.length)return same.find(p=>p.slot===source)||same.find(p=>p.shown)||same[0];
    const visible=ordered.filter(p=>p.shown);
    const empty=visible.find(p=>!p.busy && p.blank && p.empty && !p.id);
    if(empty)return empty;
    const last=visible.at(-1);
    return last && !last.busy ? last : undefined;
}

// Match an owned window to its renderer. A remembered pair is useful when
// minimizing or collapsing a pane. Never pair by CDP enumeration order.
export function locate(panes,pages,previous) {
    const result=new Map(),used=new Set();
    const near=(a,b)=>Math.abs(a-b)<=4;
    const fits=(p,q,scale)=>near(q.w*scale,p.w)&&near(q.h*scale,p.h);
    function bind(p,q){if(q&&!used.has(q.id)){result.set(p.hwnd,q.id);used.add(q.id)}}
    for(const p of panes.slice().sort((a,b)=>Number(b.shown)-Number(a.shown))){
        if(p.w<80||p.h<80)continue;
        const scale=p.dpi/96;
        const options=pages.filter(q=>fits(p,q,scale)&&near(q.x*scale,p.x)&&near(q.y*scale,p.y));
        if(options.length===1&&(!previous.has(p.hwnd)||p.shown||previous.get(p.hwnd)===options[0].id))bind(p,options[0]);
    }
    // Mixed DPI desktops can offset the screen origin. Require an unambiguous
    // match of all three widths, heights and relative positions in that case.
    if(pages.length===3 && panes.length===3 && panes.every(p=>p.shown&&p.w>=80&&p.h>=80)){
        const a=panes.slice().sort((l,r)=>l.x-r.x),b=pages.slice().sort((l,r)=>l.x-r.x);
        const s=a[0].dpi/96;
        if(a.every((p,i)=>p.dpi===a[0].dpi && fits(p,b[i],s) &&
            near((b[i].x-b[0].x)*s,p.x-a[0].x) && near((b[i].y-b[0].y)*s,p.y-a[0].y) &&
            (!i||b[i].x>=b[i-1].x+b[i-1].w-3) &&
            (!result.has(p.hwnd)||result.get(p.hwnd)===b[i].id)))a.forEach((p,i)=>bind(p,b[i]));
    }
    for(const p of panes){
        if(result.has(p.hwnd))continue;
        const old=pages.find(q=>q.id===previous.get(p.hwnd));
        if(old && (!p.shown||p.frozen))bind(p,old);
    }
    return result;
}

// This function is serialized into each verified, attached main view.
export function install(binding,accept) {
    const key=Symbol.for('codex-columns.notification.v1');
    const old=window[key];
    if(old?.binding===binding){old.renew();return true}
    old?.dispose();
    const pending=new Map();
    // Chromium processes listeners on Window.dispatchEvent in registration
    // order even for capture listeners. Intercept this one synthetic event
    // before dispatch so the original pane never opens the chat in parallel.
    const descriptor=Object.getOwnPropertyDescriptor(window,'dispatchEvent');
    const original=window.dispatchEvent;
    let serial=0,expires=0,lastId=null,lastSeen=0,expiry;
    function native(data){
        const ev=new MessageEvent('message',{data,origin:location.origin,source:window});
        Reflect.apply(original,window,[ev]);
    }
    function end(seq,fallback){
        const hit=pending.get(seq);
        if(!hit)return false;
        clearTimeout(hit.timer);pending.delete(seq);
        if(fallback)native(hit.data);
        return true;
    }
    function dispatch(e){
        if(this!==window||!(e instanceof MessageEvent)||e.type!=='message'||Date.now()>expires||
           e.source!==window||e.origin!==location.origin||e.isTrusted||!accept(e.data)||
           typeof window[binding]!=='function')return Reflect.apply(original,this,arguments);
        const seq=++serial,data=e.data;
        const timer=setTimeout(()=>end(seq,true),3500);
        pending.set(seq,{timer,data});
        try{
            window[binding](JSON.stringify({seq,id:data.notificationThread.conversationId}));
            return true;
        } catch {end(seq,false);return Reflect.apply(original,this,arguments)}
    }
    function snapshot(){
        const page=document.querySelector('[data-app-shell-active-page="true"]')||document;
        const host=page.querySelector('.thread-scroll-container[data-mcp-app-scroll-host]');
        const id=host?.closest('[data-conversation-id]')?.dataset.conversationId ||
            host?.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId ||
            host?.querySelector('[data-chatgpt-selection-conversation-id]')?.dataset.chatgptSelectionConversationId ||
            page.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId;
        let actual=/^[\da-f-]{36}$/i.test(id||'')?id:null;
        if(actual){lastId=actual;lastSeen=Date.now()}
        else if(host?.closest('[inert]') && Date.now()-lastSeen<30000)actual=lastId;
        const editor=page.querySelector('[data-codex-composer][contenteditable="true"]');
        const area=editor?.closest('[data-codex-composer-root]')||page;
        // Send only presence flags. Neither typed content nor attachments leave the view.
        const empty=!!editor && !actual && !id && !page.querySelector('[data-turn-key]') &&
            !editor.closest('[hidden],[inert],[aria-hidden="true"]') &&
            !editor.textContent.trim() && !editor.querySelector('img,[contenteditable="false"]') &&
            !area.querySelector('[data-composer-attachment-pill],[data-attachment-thumbnail-source],'+
                '[data-appshot-attachment],[data-annotation-attachment],[data-attachment-transition-target],'+
                '[data-composer-attachments]:not([hidden]):not([inert]):not(:empty),'+
                '[data-visible-attachments]:not([data-visible-attachments="0"]):not([data-visible-attachments="false"]),'+
                'input[type="file"][data-uploading]');
        return {id:actual,empty};
    }
    const api={binding,snapshot,end,
        renew(){
            expires=Date.now()+6500;
            clearTimeout(expiry);expiry=setTimeout(()=>api.dispose(),6900);
        },
        valid(seq,id){return pending.get(seq)?.data.notificationThread.conversationId===id && Date.now()<=expires},
        deliver(id,expected,empty){
            if(Date.now()>expires)return false;
            const view=snapshot();
            if(view.id===id)return true;
            if(view.id!==expected||empty&&!view.empty)return false;
            const data={type:'navigate-to-route',path:'/local/'+id,notificationThread:{hostId:'local',conversationId:id}};
            if(!accept(data))return false;
            native(data);return true;
        },
        dispose(){
            clearTimeout(expiry);expires=0;
            if(window.dispatchEvent===dispatch){
                if(descriptor)Object.defineProperty(window,'dispatchEvent',descriptor);
                else delete window.dispatchEvent;
            }
            for(const seq of [...pending.keys()])end(seq,true);
            if(window[key]===api)delete window[key];
        }};
    Object.defineProperty(window,'dispatchEvent',{configurable:true,writable:true,value:dispatch});
    window[key]=api;api.renew();
    return true;
}


const key='window[Symbol.for("codex-columns.notification.v1")]';
const serialize=JSON.stringify;
const validId=id=>typeof id==='string' && /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(id);
const wait=ms=>new Promise(resolve=>setTimeout(resolve,ms));
const exec=promisify(execFile);
const tick=()=>performance.now();

export class Controller {
    constructor(focus) {
        this.focus=focus;this.mapping=new Map();this.clients=new Map();
        this.frame=null;this.at=0;this.queue=Promise.resolve();this.reserved=new Map();
    }
    update(frame){
        if(!frame || frame.generation!==this.frame?.generation){
            this.mapping.clear();this.reserved.clear();
        }
        if(frame){
            const active=new Set(frame.panes.map(p=>p.hwnd));
            for(const handle of this.mapping.keys())if(!active.has(handle))this.mapping.delete(handle);
        }
        this.frame=frame;this.at=tick();
    }
    recent(){return this.frame && tick()-this.at<2800}
    async synchronize(){
        const frame=this.frame;
        if(!this.recent())return;
        const clients=[...this.clients.values()];
        const pages=(await Promise.all(clients.map(async peer=>{
            try{
                const box=await peer.evaluate('({x:screenX,y:screenY,w:outerWidth,h:outerHeight})');
                if([box?.x,box?.y,box?.w,box?.h].every(Number.isFinite))return {...box,id:peer.id};
            }catch{}
        }))).filter(Boolean);
        if(!this.recent() || frame.generation!==this.frame.generation ||
           frame.panes.some(p=>!this.frame.panes.some(q=>q.slot===p.slot&&q.hwnd===p.hwnd)))return;
        this.mapping=locate(this.frame.panes,pages,this.mapping);
        const assigned=new Set(this.mapping.values());
        await Promise.all(clients.map(async p=>{
            if(assigned.has(p.id))await p.renew();
            else await p.disarm();
        }));
    }
    enqueue(origin,seq,id){
        const frame=this.frame;
        const started=tick();
        this.queue=this.queue.then(async()=>{
            let ok=false;
            try{
                if(!this.recent() || !frame || frame.generation!==this.frame.generation || tick()-started>1500)return;
                const ticket=frame.generation;
                const rows=await Promise.all(this.frame.panes.map(async pane=>{
                    const page=this.clients.get(this.mapping.get(pane.hwnd));
                    if(!page)return {...pane,busy:true};
                    const view=await page.evaluate(key+'?.snapshot()');
                    if(!view || view.id!=null && !validId(view.id))return {...pane,busy:true};
                    const held=this.reserved.get(page.id);
                    const reserved=held && tick()<held.until && held.id!==view.id;
                    if(!reserved)this.reserved.delete(page.id);
                    return {...pane,page,id:reserved?held.id:view.id,observed:view.id,
                        empty:!reserved && view.empty===true};
                }));
                const first=rows.find(row=>row.page===origin);
                if(!first)return;
                const target=choose(rows,id,first.slot);
                if(!target?.page || target.busy && target.id!==id || tick()-started>2000)return;
                if(!await origin.evaluate(key+'?.valid('+seq+','+serialize(id)+')'))return;
                if(!this.recent() || this.frame.generation!==ticket || tick()-started>2200)return;
                const current=this.frame.panes.find(p=>p.hwnd===target.hwnd && p.slot===target.slot);
                if(!current || this.mapping.get(current.hwnd)!==target.page.id ||
                   current.shown!==target.shown || current.busy && target.id!==id)return;
                if(target.id!==id) {
                    const args=[id,target.observed??null,!!(target.empty&&target.blank)];
                    const accepted=await target.page.evaluate(key+'?.deliver(...'+serialize(args)+')');
                    if(!accepted)return;
                    const hold={id,until:tick()+2300};
                    this.reserved.set(target.page.id,hold);
                    setTimeout(()=>{if(this.reserved.get(target.page.id)===hold)this.reserved.delete(target.page.id)},2400).unref?.();
                }
                ok=true;
                // The desktop also activates the original notification owner.
                // Allow its activation to finish before focusing the chosen pane.
                if(this.frame?.generation===ticket)this.focus(target.slot,target.hwnd,ticket);
            }catch{}finally{
                try{await origin.evaluate(key+'?.end('+seq+','+(!ok)+')')}catch{}
            }
        }).catch(()=>{});
        return this.queue;
    }
}
export class Peer {
    constructor(address,controller) {
        this.id=address;this.seq=0;this.pending=new Map();this.controller=controller;
        this.binding='__columnNotice_'+randomUUID().replaceAll('-','');
        this.socket=new WebSocket(address);
        this.attached=false;this.registered=false;
        this.socket.onmessage=event=>this.receive(event.data);
        this.socket.onerror=()=>this.socket.close();
        this.socket.onclose=()=>{
            for(const op of this.pending.values())op.fail();
            this.pending.clear();
        };
    }
    receive(raw){
        let e;try{e=JSON.parse(raw)}catch{return}
        if(e.method==='Runtime.bindingCalled' && e.params?.name===this.binding && this.attached){
            if(typeof e.params.payload!=='string'||e.params.payload.length>160)return;
            let request;try{request=JSON.parse(e.params.payload)}catch{return}
            if(!Number.isSafeInteger(request?.seq)||request.seq<1||!validId(request?.id))return;
            this.controller.enqueue(this,request.seq,request.id);return;
        }
        const op=this.pending.get(e.id);
        if(!op)return;
        if(e.error||e.result?.exceptionDetails)op.fail();else op.done(e.result);
    }
    send(method,params){
        return new Promise((resolve,reject)=>{
            if(this.socket.readyState!==1)return reject(Error('closed'));
            const id=++this.seq;
            const finish=()=>{clearTimeout(timer);this.pending.delete(id)};
            const fail=()=>{finish();reject(Error('unavailable'))};
            const timer=setTimeout(fail,850);
            this.pending.set(id,{fail,done:data=>{finish();resolve(data)}});
            this.socket.send(serialize({id,method,params}));
        });
    }
    async evaluate(expression){
        const out=await this.send('Runtime.evaluate',{expression,returnByValue:true});
        return out?.result?.value;
    }
    async renew(){
        try{
            if(!this.registered){
                await this.send('Runtime.addBinding',{name:this.binding});
                this.registered=true;
            }
            if(this.attached && await this.evaluate(key+'?.binding==='+serialize(this.binding)+' && ('+key+'.renew(),true)'))return;
            const code='self===top && location.href.startsWith("app://-/index.html") && !!document.body && ('+
                install.toString()+')('+serialize(this.binding)+','+isNotice.toString()+')';
            this.attached=await this.evaluate(code)===true;
        }catch{}
    }
    async disarm(){
        if(!this.attached)return;
        this.attached=false;
        try{await this.evaluate(key+'?.binding==='+serialize(this.binding)+' && '+key+'.dispose()')}catch{}
    }
    async stop(){
        await this.disarm();this.socket.close();
    }
}

export async function run(port,pid){
    if(!Number.isInteger(port)||port<1024||port>65535||!Number.isSafeInteger(pid)||pid<1)return;
    const controller=new Controller((slot,handle,generation)=>process.stdout.write('focus '+slot+' '+handle+' '+generation+'\n'));
    const input=createInterface({input:process.stdin,terminal:false});
    let done=false;
    input.on('line',line=>controller.update(parseFrame(line)));
    input.on('close',()=>{done=true;controller.update(null)});
    process.on('SIGTERM',()=>{done=true;controller.update(null)});
    try{
        while(!done){
            try{
                if(!controller.recent()){await wait(180);continue}
                const {stdout}=await exec(join(process.env.SystemRoot,'System32','netstat.exe'),['-ano','-p','TCP'],{windowsHide:true,timeout:3500});
                if(done||!owned(stdout,port,pid))break;
                const response=await fetch('http://127.0.0.1:'+port+'/json/list',
                    {redirect:'error',signal:AbortSignal.timeout(1800)});
                if(!response.ok)throw Error('not available');
                const addresses=new Set((await response.json()).map(p=>pageSocket(p,port)).filter(Boolean));
                for(const [address,peer] of controller.clients) {
                    if(!addresses.has(address)||peer.socket.readyState>=2) {
                        controller.clients.delete(address);await peer.stop();
                    }
                }
                let added=false;
                for(const addr of addresses)if(!controller.clients.has(addr)){
                    controller.clients.set(addr,new Peer(addr,controller));added=true;
                }
                if(added)await wait(120);
                if(!done)await controller.synchronize();
            }catch{}
            await wait(2200);
        }
    }finally{
        controller.update(null);
        await Promise.all([...controller.clients.values()].map(p=>p.stop()));
        input.close();process.stdin.pause();
    }
}
if(process.argv[1] && pathToFileURL(resolve(process.argv[1])).href===import.meta.url)
    await run(Number(process.argv[2]),Number(process.argv[3]));

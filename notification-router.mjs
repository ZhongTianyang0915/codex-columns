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
        if(typeof line!=='string'||line.length>8192)return null;
        const frame=JSON.parse(line),{panes,generation}=frame;
        if(!Number.isInteger(generation)||generation<0||generation>2147483647||
           !Array.isArray(panes)||!panes.length||panes.length>24)return null;
        if(new Set(panes.map(p=>p.hwnd)).size!==panes.length ||new Set(panes.map(p=>p.slot)).size!==panes.length)return null;
        // An already running single-window host can restart its Node worker
        // after the new files are installed and before the host restarts.
        const legacy=panes.every(p=>!Object.hasOwn(p,'stamp')&&!Object.hasOwn(p,'rightmost'));
        const last=legacy ? Math.max(...panes.filter(p=>p.shown).map(p=>p.slot)) : -1;
        for(const p of panes){
            if(legacy){
                if(p.slot>=3)return null;
                p.stamp=generation+1;
                p.rightmost=p.shown&&p.slot===last;
            }
            if(![p.slot,p.stamp,p.hwnd,p.x,p.y,p.w,p.h,p.dpi].every(Number.isSafeInteger)||
               p.slot<0||p.slot>=24||p.stamp<1||p.hwnd<=0||p.dpi<48||p.dpi>960||
               ![p.shown,p.rightmost,p.blank,p.busy].every(x=>typeof x==='boolean')||p.rightmost&&!p.shown)return null;
        }
        return frame;
    }catch{return null}
}
export function choose(rows,id,source) {
    const ordered=rows.slice().sort((a,b)=>a.slot-b.slot);
    const window=Math.floor(source/3);
    const local=p=>Math.floor(p.slot/3)===window;
    const same=ordered.filter(p=>p.id===id);
    if(same.length)return same.find(p=>p.slot===source)||same.find(p=>local(p)&&p.shown)||
        same.find(local)||same.find(p=>p.shown)||same[0];
    const visible=ordered.filter(p=>p.shown);
    const blanks=visible.filter(p=>!p.busy && p.blank && p.empty && !p.id);
    const empty=blanks.find(local)||blanks[0];
    if(empty)return empty;
    const last=visible.filter(local).at(-1);
    return last?.rightmost && !last.busy && last.canOverwrite ? last : undefined;
}

// Match an owned window to its renderer. A remembered pair is useful when
// minimizing or collapsing a pane. Never pair by CDP enumeration order.
export function locate(panes,pages,previous) {
    const result=new Map(),used=new Set();
    const near=(a,b)=>Math.abs(a-b)<=4;
    const fits=(p,q,scale)=>near(q.w*scale,p.w)&&near(q.h*scale,p.h);
    function bind(p,q){if(q&&!used.has(q.id)){result.set(p.hwnd,q.id);used.add(q.id)}}
    const matches=p=>{
        if(p.w<80||p.h<80||p.frozen)return [];
        const scale=p.dpi/96;
        return pages.filter(q=>fits(p,q,scale)&&near(q.x*scale,p.x)&&near(q.y*scale,p.y));
    };
    const shown=panes.filter(p=>p.shown&&!p.frozen),hidden=panes.filter(p=>!shown.includes(p));
    const possible=new Map(panes.map(p=>[p,matches(p)]));
    const claimed=(group,q)=>group.filter(p=>!result.has(p.hwnd)&&possible.get(p).includes(q)).length;
    // Keep a previously verified HWND/renderer pair while its renderer still
    // fits, even if a second window moves onto the same screen coordinates.
    for(const p of panes){
        const old=pages.find(q=>q.id===previous.get(p.hwnd));
        const options=possible.get(p);
        if(!old)continue;
        const noAbsoluteMatch=options.length===0 && claimed(shown,old)===0;
        if(options.includes(old) || noAbsoluteMatch&&(hidden.includes(p)||fits(p,old,p.dpi/96)))bind(p,old);
    }
    for(const p of shown){
        if(result.has(p.hwnd))continue;
        const options=possible.get(p).filter(q=>!used.has(q.id));
        if(options.length===1 && claimed(shown,options[0])===1)bind(p,options[0]);
    }
    // Mixed-DPI monitors can disagree on absolute screen coordinates. Match a
    // whole window with two or three visible panes by a common translation,
    // preserving known pairs and
    // declining any relative match that another window could also claim.
    const groups=new Map();
    for(const p of shown){
        const index=Math.floor(p.slot/3);
        if(!groups.has(index))groups.set(index,[]);
        groups.get(index).push(p);
    }
    const proposals=[];
    for(const group of groups.values()){
        if(group.length<2 || group.every(p=>result.has(p.hwnd)) ||
           group.some(p=>p.dpi!==group[0].dpi || p.w<80 || p.h<80))continue;
        group.sort((a,b)=>a.x-b.x);
        if(group.some((p,i)=>i>0&&p.x<group[i-1].x+group[i-1].w-4))continue;
        const start=group[0],scale=start.dpi/96;
        const candidates=group.map(p=>pages.filter(q=>fits(p,q,scale) &&
            (result.has(p.hwnd) ? result.get(p.hwnd)===q.id : !used.has(q.id))));
        const matches=[];
        for(const anchor of candidates[0]){
            const rows=candidates.slice(1).map((options,i)=>options.filter(q=>
                near((q.x-anchor.x)*scale,group[i+1].x-start.x)&&
                near((q.y-anchor.y)*scale,group[i+1].y-start.y)));
            if(rows.every(row=>row.length>0))matches.push([[anchor],...rows]);
        }
        if(matches.length)proposals.push({group,matches});
    }
    for(const proposal of proposals){
        const {group,matches}=proposal;
        if(matches.length!==1 || matches[0].some(row=>row.length!==1))continue;
        const panesForPages=matches[0].map(row=>row[0]);
        if(proposals.some(other=>other!==proposal && other.matches.some(match=>
            match.some(row=>row.some(q=>panesForPages.includes(q))))))continue;
        group.forEach((p,i)=>bind(p,panesForPages[i]));
    }
    for(const p of hidden){
        if(result.has(p.hwnd))continue;
        const options=possible.get(p).filter(q=>!used.has(q.id));
        if(options.length===1 && claimed(shown,options[0])===0 && claimed(hidden,options[0])===1 &&
           (!previous.has(p.hwnd)||previous.get(p.hwnd)===options[0].id))bind(p,options[0]);
    }
    return result;
}

// Preload dispatches can run in a separate JavaScript world. Forward only
// a validated local notification ID to the paired main-world handler.
// A synchronous acknowledgement prevents both worlds from navigating.
export function installRelay(binding,accept) {
    const key=Symbol.for('codex-columns.notification-relay.v1');
    const old=window[key];
    if(old?.binding===binding && old.renew())return true;
    old?.dispose();
    const original=window.dispatchEvent;
    const descriptor=Object.getOwnPropertyDescriptor(window,'dispatchEvent');
    let expiry,expires=0;
    function dispatch(event){
        if(this===window && event instanceof MessageEvent && event.type==='message' &&
           !event.isTrusted && event.source===window && event.origin===location.origin &&
           Date.now()<=expires && accept(event.data)){
            const ask=new MessageEvent(binding,{source:window,origin:location.origin,cancelable:true,
                data:event.data.notificationThread.conversationId});
            if(!Reflect.apply(original,window,[ask]))return true;
        }
        return Reflect.apply(original,this,arguments);
    }
    const api={binding,renew(){
        if(window.dispatchEvent!==dispatch)return false;
        expires=Date.now()+6500;clearTimeout(expiry);expiry=setTimeout(api.dispose,6900);return true;
    },dispose(){
        expires=0;clearTimeout(expiry);
        if(window.dispatchEvent===dispatch){
            if(descriptor)Object.defineProperty(window,'dispatchEvent',descriptor);
            else delete window.dispatchEvent;
        }
        if(window[key]===api)delete window[key];
    }};
    Object.defineProperty(window,'dispatchEvent',{configurable:true,writable:true,value:dispatch});
    window[key]=api;return api.renew();
}


// This function is serialized into each verified, attached main view.
export function install(binding,lease,accept) {
    const key=Symbol.for('codex-columns.notification.v1');
    const old=window[key];
    if(old?.binding===binding){old.renew();return true}
    old?.dispose();
    const pending=new Map();
    const counters={direct:0,captured:0,delivered:0};
    const descriptor=Object.getOwnPropertyDescriptor(window,'dispatchEvent');
    const original=window.dispatchEvent;
    let serial=0,expires=0,lastId=null,lastSeen=0,expiry;
    function native(data){
        const ev=new MessageEvent('message',{data,origin:location.origin,source:window});
        counters.delivered++;
        Reflect.apply(original,window,[ev]);
    }
    function end(seq){
        const hit=pending.get(seq);
        if(!hit)return false;
        clearTimeout(hit.timer);pending.delete(seq);
        return true;
    }
    function supported(e){
        return e instanceof MessageEvent && e.type==='message' && !e.isTrusted &&
            e.source===window && e.origin===location.origin && Date.now()<=expires &&
            typeof window[binding]==='function' && accept(e.data);
    }
    function route(e){
        const seq=++serial,data=e.data;
        const timer=setTimeout(()=>end(seq),3500);
        pending.set(seq,{timer,data});
        try{window[binding](JSON.stringify({seq,lease,id:data.notificationThread.conversationId}))}
        catch{end(seq)}
    }
    function dispatch(e){
        if(this!==window || !supported(e))return Reflect.apply(original,this,arguments);
        counters.direct++;route(e);
        return true;
    }
    function fromPreload(e){
        if(e.target!==window || e.source!==window || e.origin!==location.origin ||
           e.isTrusted || !e.cancelable || Date.now()>expires || typeof e.data!=='string' ||
           typeof window[binding]!=='function')return;
        const data={type:'navigate-to-route',path:'/local/'+e.data,
            notificationThread:{conversationId:e.data,hostId:'local'}};
        if(!accept(data))return;
        e.preventDefault();counters.captured++;route({data});
    }
    function snapshot(){
        const page=document.querySelector('[data-app-shell-active-page="true"]')||document;
        const host=page.querySelector('.thread-scroll-container[data-mcp-app-scroll-host]');
        const id=host?.closest('[data-conversation-id]')?.dataset.conversationId ||
            host?.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId ||
            host?.querySelector('[data-chatgpt-selection-conversation-id]')?.dataset.chatgptSelectionConversationId ||
            page.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId;
        const localId=value=>{
            const raw=String(value||'').replace(/^local:/,'');
            return /^[\da-f]{8}-(?:[\da-f]{4}-){3}[\da-f]{12}$/i.test(raw)?raw:null;
        };
        let actual=localId(id);
        // During layout changes the active composer may be absent. Only trust
        // one selected local sidebar row, never a hidden historical composer.
        const home=!!page.querySelector('[data-home-feed-composer]');
        if(!actual && host && !home){
            const selected=document.querySelectorAll?.('[data-app-action-sidebar-thread-selected="true"][data-app-action-sidebar-thread-host-id="local"]');
            if(selected?.length===1)actual=localId(selected[0].dataset.appActionSidebarThreadId);
        }
        if(actual){lastId=actual;lastSeen=Date.now()}
        else if(host?.closest('[inert]') && Date.now()-lastSeen<30000)actual=lastId;
        const editor=page.querySelector('[data-codex-composer][contenteditable="true"]');
        const area=editor?.closest('[data-codex-composer-root]')||page;
        // Send only presence flags. Neither typed content nor attachments leave the view.
        const canOverwrite=!!editor &&
            !editor.closest('[hidden],[inert],[aria-hidden="true"]') &&
            !editor.textContent.trim() && !editor.querySelector('img,[contenteditable="false"]') &&
            !area.querySelector('[data-composer-attachment-pill],[data-attachment-thumbnail-source],'+
                '[data-appshot-attachment],[data-annotation-attachment],[data-attachment-transition-target],'+
                '[data-composer-attachments]:not([hidden]):not([inert]):not(:empty),'+
                '[data-visible-attachments]:not([data-visible-attachments="0"]):not([data-visible-attachments="false"]),'+
                'input[type="file"][data-uploading]');
        const empty=canOverwrite && !actual && !id && !page.querySelector('[data-turn-key]');
        const unresolved=!actual && !home && (!!id || !!page.querySelector('[data-turn-key]') ||
            !!host?.closest('[inert]') || !editor);
        return {id:actual,empty,canOverwrite,home,unresolved,lease};
    }
    const api={binding,lease,snapshot,end,counters,version:2,
        renew(){
            expires=Date.now()+6500;
            clearTimeout(expiry);expiry=setTimeout(()=>api.dispose(),6900);
        },
        valid(seq,id){return pending.get(seq)?.data.notificationThread.conversationId===id && Date.now()<=expires},
        deliver(id,expected,empty){
            if(Date.now()>expires)return false;
            const view=snapshot();
            if(view.id===id)return true;
            if(view.id!==expected||!view.canOverwrite||empty&&!view.empty)return false;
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
            window.removeEventListener(binding,fromPreload,true);
            for(const seq of [...pending.keys()])end(seq);
            if(window[key]===api)delete window[key];
        }};
    Object.defineProperty(window,'dispatchEvent',{configurable:true,writable:true,value:dispatch});
    window.addEventListener(binding,fromPreload,true);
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
        this.remembered=new Map();this.revision=0;
    }
    update(frame){
        const previous=this.frame;
        const continuous=frame && this.recent();
        const same=(p,q)=>p.slot===q.slot && p.hwnd===q.hwnd && p.stamp===q.stamp;
        if(!continuous || frame.generation!==previous.generation ||
           frame.panes.length!==previous.panes.length ||
           frame.panes.some(p=>!previous.panes.some(q=>same(p,q)))){
            this.revision++;
            if(continuous){
                this.remembered=new Map([...this.remembered].filter(([hwnd])=>
                    frame.panes.some(p=>p.hwnd===hwnd && previous.panes.some(q=>same(p,q)))));
            }else this.remembered.clear();
            this.mapping=new Map();this.reserved.clear();
        }
        else if(frame.panes.some(p=>{
            const q=previous.panes.find(q=>q.slot===p.slot);
            return (p.shown&&!p.frozen || q.shown&&!q.frozen) &&
                ['shown','frozen','x','y','w','h','dpi'].some(key=>p[key]!==q[key]);
        })){
            // Windows can move onto each other between CDP geometry reads.
            this.revision++;
            this.mapping=new Map();
        }
        this.frame=frame;this.at=tick();
    }
    recent(){return this.frame && tick()-this.at<2800}
    async synchronize(){
        const revision=this.revision;
        if(!this.recent())return;
        const clients=[...this.clients.values()];
        const pages=(await Promise.all(clients.map(async peer=>{
            try{
                const box=await peer.evaluate('({x:screenX,y:screenY,w:outerWidth,h:outerHeight})');
                if([box?.x,box?.y,box?.w,box?.h].every(Number.isFinite))return {...box,id:peer.id};
            }catch{}
        }))).filter(Boolean);
        if(!this.recent() || revision!==this.revision)return;
        this.mapping=locate(this.frame.panes,pages,this.remembered);
        this.remembered=new Map(this.mapping);
        const assigned=new Set(this.mapping.values());
        await Promise.all(clients.map(async p=>{
            if(assigned.has(p.id))await p.renew();
            else await p.disarm();
        }));
    }
    enqueue(origin,seq,id,lease){
        const revision=this.revision;
        const first=this.frame?.panes.find(p=>this.mapping.get(p.hwnd)===origin.id);
        const started=tick();
        const current=(pane,page)=>this.frame?.panes.find(p=>p.slot===pane.slot && p.hwnd===pane.hwnd &&
            this.mapping.get(p.hwnd)===page.id && this.clients.get(page.id)===page);
        const valid=()=>this.recent() && revision===this.revision && current(first,origin);
        const evaluate=(page,lease,expression)=>page.evaluate(key+'?.lease==='+serialize(lease)+' && '+key+'.'+expression);
        const snapshot=async pane=>{
            const page=this.clients.get(this.mapping.get(pane.hwnd));
            if(!page)return null;
            try{
                const view=await page.evaluate(key+'?.snapshot()');
                if(view && validId(view.lease) && (view.id==null || validId(view.id)))return {page,view};
            }catch{}
            return null;
        };
        const readRows=excluded=>Promise.all(this.frame.panes.map(async pane=>{
            const state=pane.slot===excluded ? null : await snapshot(pane);
            if(!state)return {...pane,busy:true,unresolved:pane.slot!==excluded && (pane.shown || pane.busy || !pane.blank)};
            const {page,view}=state;
            const held=this.reserved.get(page.id);
            const reserved=held && tick()<held.until && held.id!==view.id;
            if(!reserved)this.reserved.delete(page.id);
            return {...pane,page,lease:view.lease,id:reserved?held.id:view.id,observed:view.id,reserved,
                unresolved:!reserved && (view.unresolved || (!view.id && !pane.blank && !view.home)),
                empty:!reserved && view.empty===true,canOverwrite:!reserved && view.canOverwrite===true};
        }));
        this.queue=this.queue.then(async()=>{
            try{
                if(!first || !valid() || tick()-started>1500)return;
                const ticket=this.frame.generation;
                let target,live,excluded=-1;
                for(let attempt=0;attempt<2;attempt++){
                    if(!valid() || tick()-started>2000)return;
                    let rows=await readRows(excluded);
                    // An unresolved pane could already own this conversation.
                    // Wait briefly for data, then decline instead of duplicating it.
                    for(const pause of [65,160,310]){
                        if(rows.some(p=>p.id===id) || !rows.some(p=>p.unresolved))break;
                        if(!valid() || tick()-started>1400)return;
                        await wait(pause);
                        if(!valid())return;
                        rows=await readRows(excluded);
                    }
                    target=choose(rows,id,first.slot);
                    if(!target?.page || target.busy && target.id!==id || tick()-started>2000)return;
                    if(target.id!==id && rows.some(p=>p.unresolved))return;
                    if(!await evaluate(origin,lease,'valid('+seq+','+serialize(id)+')'))return;
                    if(!valid() || tick()-started>2200)return;
                    live=current(target,target.page);
                    if(!live || live.shown!==target.shown || live.busy && target.id!==id)return;
                    if(target.id!==id)break;
                    // A duplicate click can arrive while a previous navigation
                    // has been accepted but has not mounted its composer yet.
                    if(target.reserved && target.id===id)return;
                    let observed=await evaluate(target.page,target.lease,'snapshot()');
                    if(observed && !observed.id && !observed.home && valid()){
                        await wait(100);
                        if(!valid())return;
                        observed=await evaluate(target.page,target.lease,'snapshot()');
                        if(observed && !observed.id && !observed.home)return;
                    }
                    if(!valid() || !current(target,target.page) || !observed || tick()-started>2200)return;
                    if(observed.id===id)break;
                    if(attempt===1)return;
                    // This pane now belongs to the user's new selection.
                    // Take one fresh look for a different eligible pane.
                    excluded=target.slot;
                }
                if(target.id!==id) {
                    const empty=!!(target.empty&&target.blank);
                    if(empty ? !live.blank : !live.rightmost)return;
                    const args=[id,target.observed??null,empty];
                    const accepted=await evaluate(target.page,target.lease,'deliver(...'+serialize(args)+')');
                    if(accepted!==true)return;
                    const hold={id,until:tick()+2300};
                    this.reserved.set(target.page.id,hold);
                    setTimeout(()=>{if(this.reserved.get(target.page.id)===hold)this.reserved.delete(target.page.id)},2400).unref?.();
                }
                // The desktop also activates the original notification owner.
                // Allow its activation to finish before focusing the chosen pane.
                if(valid() && current(target,target.page))this.focus(target.slot,target.hwnd,ticket);
            }catch{}finally{
                // Never replay a failed delivery into the original middle/left
                // pane. A declined or ambiguous operation must not switch it.
                try{await evaluate(origin,lease,'end('+seq+')')}catch{}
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
        if(this.worlds && e.method==='Runtime.executionContextCreated' && e.params?.context){
            this.worlds.push(e.params.context);return;
        }
        if(e.method==='Runtime.bindingCalled' && e.params?.name===this.binding && this.attached){
            if(typeof e.params.payload!=='string'||e.params.payload.length>200)return;
            let request;try{request=JSON.parse(e.params.payload)}catch{return}
            if(!Number.isSafeInteger(request?.seq)||request.seq<1||!validId(request?.id)||!validId(request?.lease))return;
            this.controller.enqueue(this,request.seq,request.id,request.lease);return;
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
    async preload(){
        // Match both the Electron world name and the verified page's top frame.
        // Never act on an arbitrary subframe, extension or document preview.
        const frame=(await this.send('Page.getFrameTree',{}))?.frameTree?.frame;
        if(!frame?.id || frame.parentId)return null;
        this.worlds=[];
        try{
            await this.send('Runtime.enable',{});
            const hits=this.worlds.filter(c=>c.auxData?.frameId===frame.id &&
                c.auxData.type==='isolated' && c.name==='Electron Isolated Context' && c.uniqueId);
            return hits.length===1 ? hits[0].uniqueId : null;
        }finally{
            this.worlds=null;
            await this.send('Runtime.disable',{}).catch(()=>{});
        }
    }
    async relayEval(expression){
        const result=await this.send('Runtime.evaluate',{expression,
            uniqueContextId:this.relay,returnByValue:true});
        return result?.result?.value;
    }
    async refreshRelay(){
        const symbol='window[Symbol.for("codex-columns.notification-relay.v1")]';
        const binding=serialize(this.binding);
        if(this.relay){
            try{
                if(await this.relayEval(symbol+'?.binding==='+binding+' && '+symbol+'.renew()'))return;
            }catch{}
            this.relay=null;
        }
        if(this.nextLookup>tick())return;
        this.nextLookup=tick()+12000;
        this.relay=await this.preload();
        if(!this.relay)return;
        const code='self===top && location.href.startsWith("app://-/index.html") && !!document.body && ('+
            installRelay.toString()+')('+binding+','+isNotice.toString()+')';
        if(await this.relayEval(code)!==true)this.relay=null;
    }

    async renew(){
        try{
            if(!this.registered){
                await this.send('Runtime.addBinding',{name:this.binding});
                this.registered=true;
            }
            if(this.attached && await this.evaluate(key+'?.binding==='+serialize(this.binding)+' && ('+key+'.renew(),true)')){await this.refreshRelay();return;}
            const code='self===top && location.href.startsWith("app://-/index.html") && !!document.body && ('+
                install.toString()+')('+serialize(this.binding)+','+serialize(randomUUID())+','+isNotice.toString()+')';
            this.attached=await this.evaluate(code)===true;
            if(this.attached){this.nextLookup=0;await this.refreshRelay();}
        }catch{}
    }
    async disarm(){
        if(!this.attached)return;
        this.attached=false;
        if(this.relay){
            const obj='window[Symbol.for("codex-columns.notification-relay.v1")]';
            try{await this.relayEval(obj+'?.binding==='+serialize(this.binding)+' && '+obj+'.dispose()')}catch{}
            this.relay=null;
        }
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

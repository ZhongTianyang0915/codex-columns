import assert from 'node:assert/strict';
import {choose, locate, isNotice, Controller, install, parseFrame} from './notification-router.mjs';
const id='9fc4210c-c72c-4766-85f2-f7626d20d02b';
const alt='dba88abf-ff57-447e-9dcb-016b0c0c03ab';
const notice={type:'navigate-to-route',path:'/local/'+id,notificationThread:{conversationId:id,hostId:'local'}};
assert.ok(isNotice(notice));
for(const v of [null,{}, {...notice,type:'navigate-back'}, {...notice,notificationThread:null},
 {...notice,path:'/local/'+alt},{...notice,path:'https://example.org/'+id},
 {...notice,path:'/local/'+id+'?hostId=other'}, {...notice,state:{activateTabId:'sidechat'}},
 {...notice,notificationThread:{conversationId:id,hostId:'other'}}])assert.equal(isNotice(v),false);
const panes=[0,1,2].map(i=>({slot:i,hwnd:123+i,shown:true,busy:false,blank:false,x:1275*i,y:139,w:1268,h:1949,dpi:144}));
const views=panes.map(p=>({...p,id:alt,empty:false}));
const blank=i=>({...panes[i],blank:true,id:null,empty:true});
const loc=i=>({...views[i],id});
const pick=(a,source=0)=>choose(a,id,source)?.slot;
assert.equal(pick([views[0],blank(1),loc(2)]),2);
assert.equal(pick([loc(0),blank(1),views[2]]),0);
assert.equal(pick([blank(0),blank(1),views[2]],2),0);
assert.equal(pick([views[0],blank(1),views[2]]),1);
assert.equal(pick([views[0],{...blank(1),empty:false},blank(2)]),2);
assert.equal(pick([views[0],{...blank(1),shown:false},views[2]]),2);
assert.equal(pick([blank(0),views[1],{...loc(2),shown:false}]),2);
assert.equal(pick(views),2);
assert.equal(pick([views[0],views[1],{...views[2],shown:false}]),1);
assert.equal(pick([views[0]]),0);
assert.equal(pick([views[0],loc(1),loc(2)],2),2);
assert.equal(pick([{...blank(0),busy:true},views[1],blank(2)]),2);
assert.equal(pick([{...views[0],busy:true}]),undefined);
const frame={generation:2,panes};
assert.deepEqual(parseFrame(JSON.stringify(frame)),frame);
for(const bad of [null,{}, {panes:[],generation:0},{...frame,panes:[panes[0],panes[0]]},{...frame,panes:[{...panes[0],hwnd:0}]}])
    assert.equal(parseFrame(JSON.stringify(bad)),null);
const pages=panes.map((p,i)=>({id:i+15,x:i*850,y:93,w:846,h:1300})).reverse();
const bindings=locate(panes,pages,new Map());
assert.deepEqual(panes.map(p=>bindings.get(p.hwnd)),[15,16,17]);
assert.equal(locate(panes,[...pages,{...pages[1],id:33}],new Map()).size,2);
assert.equal(locate(panes,[],bindings).size,0);
assert.equal(locate(panes,[{id:21,x:50,y:10,w:85,h:120}],new Map()).size,0);
assert.equal(locate([{...panes[0],shown:false}],pages,bindings).get(123),15);
assert.equal(locate([{...panes[0],shown:false}],pages,new Map()).get(123),15);
assert.equal(locate([{...panes[0],frozen:true,x:-32000,w:314}],pages,bindings).get(123),15);
console.log('PASS notification filtering, identity, blank, priority, hidden, busy, focus and geometry');


import vm from 'node:vm';
class DemoEvent {
    constructor(type,options){Object.assign(this,{type,isTrusted:false},options)}
}
const focus=[];
const router=new Controller((slot,hwnd,generation)=>focus.push([slot,hwnd,generation]));
const screens=[];
const api=Symbol.for('codex-columns.notification.v1');
const key='window[Symbol.for("codex-columns.notification.v1")]';
function mount(index){
    const mock={draft:'',attached:false,actions:[],id:null};
    const editor={
        closest:selector=>selector.includes('data-codex-composer-root')?{querySelector:()=>mock.attached}:null,
        querySelector:()=>null,get textContent(){return mock.draft}
    };
    const doc={
        querySelector(sel){
            if(sel.includes('data-app-shell-active-page'))return doc;
            if(sel.includes('above-composer-conversation-id')&&mock.id)return {dataset:{aboveComposerConversationId:mock.id}};
            if(sel.includes('contenteditable'))return editor;
            return null;
        }
    };
    const native=event=>{
        mock.actions.push(event.data);
        if(event.data?.notificationThread)mock.id=event.data.notificationThread.conversationId;
        return true;
    };
    const win={dispatchEvent:native};
    const context=vm.createContext({document:doc,window:win,MessageEvent:DemoEvent,location:{origin:'app://-'},setTimeout,clearTimeout});
    const peer={id:index+1,evaluate:async expr=>vm.runInContext(expr,context)};
    win.bridge=data=>{
        const {seq,id}=JSON.parse(data);
        router.enqueue(peer,seq,id);
    };
    vm.runInContext('('+install.toString()+')("bridge",'+isNotice.toString()+')',context);
    router.clients.set(peer.id,peer);
    router.mapping.set(panes[index].hwnd,peer.id);
    return Object.assign(mock,{win,native,fire:(data,source=win)=>win.dispatchEvent(new DemoEvent('message',{source,origin:'app://-',data}))});
}
router.update(frame);
for(let i=0;i<3;i++)screens.push(mount(i));
function arrange(...states){
    router.reserved.clear();focus.length=0;
    router.update({generation:2,panes:panes.map((p,i)=>({...p,blank:!states[i]}))});
    screens.forEach((s,i)=>{s.id=states[i];s.draft='';s.attached=false;s.actions=[];s.win[api].renew()});
}
async function expect(states,slot,actions){
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),states);
    assert.deepEqual(focus,[[slot,123+slot,2]]);
    assert.equal(screens.reduce((n,p)=>n+p.actions.length,0),actions);
}
try{
    arrange(alt,id,null);screens[0].fire(notice);
    await expect([alt,id,null],1,0);
    arrange(alt,null,alt);screens[0].fire(notice);
    await expect([alt,id,alt],1,1);
    arrange(alt,alt,alt);screens[0].fire(notice);
    await expect([alt,alt,id],2,1);
    arrange(null,null,alt);screens[0].draft='Unsent sample';screens[2].fire(notice);
    await expect([null,id,alt],1,1);
    arrange(null,null,alt);screens[0].attached=true;screens[2].fire(notice);
    await expect([null,id,alt],1,1);
    arrange(alt,null,alt);screens[0].fire({type:'navigate-to-route',path:'/local/'+id});
    assert.equal(screens[0].actions.length,1);assert.deepEqual(focus,[]);
    arrange(alt,null,alt);screens[0].fire(notice);router.update(null);
    await router.queue;
    assert.equal(screens[0].actions.length,1);assert.deepEqual(focus,[]);
    console.log('PASS simulated desktop notification delivery, draft protection, ordinary links and disconnected host');
} finally {
    for(const p of screens){p.win[api].dispose();assert.equal(p.win.dispatchEvent,p.native)}
}

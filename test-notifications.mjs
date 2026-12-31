import assert from 'node:assert/strict';
import {choose, locate, isNotice, Controller, install, installRelay, parseFrame} from './notification-router.mjs';
const id='9fc4210c-c72c-4766-85f2-f7626d20d02b';
const alt='dba88abf-ff57-447e-9dcb-016b0c0c03ab';
const notice={type:'navigate-to-route',path:'/local/'+id,notificationThread:{conversationId:id,hostId:'local'}};
assert.ok(isNotice(notice));
for(const v of [null,{}, {...notice,type:'navigate-back'}, {...notice,notificationThread:null},
 {...notice,path:'/local/'+alt},{...notice,path:'https://example.org/'+id},
 {...notice,path:'/local/'+id+'?hostId=other'}, {...notice,state:{activateTabId:'sidechat'}},
 {...notice,notificationThread:{conversationId:id,hostId:'other'}}])assert.equal(isNotice(v),false);
const panes=[0,1,2].map(i=>({slot:i,stamp:1,hwnd:123+i,shown:true,rightmost:i===2,busy:false,blank:false,x:1275*i,y:139,w:1268,h:1949,dpi:144}));
const views=panes.map(p=>({...p,id:alt,empty:false,canOverwrite:true}));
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
assert.equal(pick([views[0],{...views[1],rightmost:true},{...views[2],shown:false,rightmost:false}]),1);
assert.equal(pick([views[0]]),undefined);
assert.equal(pick([{...views[0],rightmost:true}]),0);
assert.equal(pick([views[0],loc(1),loc(2)],2),2);
assert.equal(pick([{...blank(0),busy:true},views[1],blank(2)]),2);
assert.equal(pick([{...views[0],busy:true}]),undefined);
const other=(p,slot)=>({...p,slot,hwnd:123+slot,x:p.x+5000});
assert.equal(pick([views[0],blank(1),other(blank(0),3)],3),3);
assert.equal(pick([views[0],blank(1),other(views[0],3)],3),1);
assert.equal(pick([loc(0),other(loc(0),3),other(views[1],4)],4),3);
assert.equal(pick([{...views[0],rightmost:true},other(views[0],3),other(views[1],4)]),0);
assert.equal(pick([views[0],{...views[2],canOverwrite:false},other(views[0],3)]),undefined);
assert.equal(pick([views[0],other(views[0],3)],9),undefined);
const frame={generation:2,panes};
assert.deepEqual(parseFrame(JSON.stringify(frame)),frame);
const legacy={generation:2,panes:panes.map(({stamp,rightmost,...rest})=>rest)};
assert.deepEqual(parseFrame(JSON.stringify(legacy)),{generation:2,panes:panes.map(p=>({...p,stamp:3}))});
assert.equal(parseFrame(JSON.stringify({generation:2,panes:[legacy.panes[0],panes[1]]})),null);
assert.equal(parseFrame(JSON.stringify({generation:2,panes:[{...legacy.panes[0],slot:3}]})),null);
const maxFrame={generation:4,panes:Array.from({length:24},(_,slot)=>other(panes[slot%3],slot))};
assert.deepEqual(parseFrame(JSON.stringify(maxFrame)),maxFrame);
assert.equal(parseFrame(JSON.stringify({generation:0,panes:[other(panes[0],24)]})),null);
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
const overlap={...panes[0],slot:3,hwnd:456};
const overlappingPages=[...pages,{...pages.find(p=>p.id===15),id:18}];
assert.equal(locate([panes[0],overlap],overlappingPages,new Map()).size,0);
assert.deepEqual([...locate([overlap,panes[0]],overlappingPages,bindings)],[[123,15],[456,18]]);
assert.equal(locate([panes[0],{...overlap,shown:false}],pages,new Map()).get(123),15);
const inset={...overlap,stamp:2,y:151,h:1937};
const insetPages=[...pages,{...pages.find(p=>p.id===15),id:18,y:101,h:1292}];
assert.deepEqual([...locate([panes[0],inset],insetPages,new Map())],[[123,15],[456,18]]);
const highDpi={...inset,slot:6,hwnd:789,dpi:192,y:1512,x:660,w:1400,h:1900};
const highDpiPage={id:19,x:330,y:756,w:700,h:950};
assert.deepEqual([...locate([panes[0],inset,highDpi],[...insetPages,highDpiPage],new Map())],
    [[123,15],[456,18],[789,19]]);
const mixedPanes=panes.concat(panes.map((p,i)=>({...other(p,i+3),dpi:192,y:1512,h:1900})));
const relativePages=mixedPanes.map((p,i)=>({id:i+40,x:(p.x-mixedPanes[i<3?0:3].x)*96/p.dpi+(i<3?-400:330),
    y:i<3?300:420,w:p.w*96/p.dpi,h:p.h*96/p.dpi})).reverse();
assert.deepEqual(mixedPanes.map(p=>locate(mixedPanes,relativePages,new Map()).get(p.hwnd)),
    [40,41,42,43,44,45]);
const split=mixedPanes.map(p=>p.slot%3===2?{...p,shown:false,rightmost:false}:{...p,rightmost:p.slot%3===1});
const splitPages=relativePages.map(q=>q.id===42||q.id===45?{...q,w:q.w+26}:q);
const splitSlots=[40,41,undefined,43,44,undefined];
let splitBindings=locate(split,splitPages,new Map());
assert.deepEqual(split.map(p=>splitBindings.get(p.hwnd)),splitSlots);
const tripleBindings=locate(mixedPanes,relativePages,new Map());
splitBindings=locate(split,relativePages,tripleBindings);
assert.deepEqual(split.map(p=>splitBindings.get(p.hwnd)),[40,41,42,43,44,45]);
assert.equal(locate(split,relativePages,new Map()).size,0);
assert.equal(locate([mixedPanes[0]],relativePages,new Map()).size,0);
assert.equal(locate([mixedPanes[0]],relativePages,tripleBindings).get(mixedPanes[0].hwnd),40);
const ambiguousPanes=panes.concat(panes.map((p,i)=>other(p,i+3)));
const ambiguousPages=relativePages.slice(3).concat(relativePages.slice(3).map(q=>({...q,id:q.id+3,x:q.x+5000})));
assert.equal(locate(ambiguousPanes,ambiguousPages,new Map()).size,0);
console.log('PASS notification filtering, identity, blank, priority, hidden, busy, focus and geometry');


import vm from 'node:vm';
class DemoEvent {
    constructor(type,options){Object.assign(this,{type,isTrusted:false,preventDefault(){if(this.cancelable)this.defaultPrevented=true}},options)}
}
const focus=[];
const router=new Controller((slot,hwnd,generation)=>focus.push([slot,hwnd,generation]));
const screens=[];
const api=Symbol.for('codex-columns.notification.v1');
const all=panes.concat(panes.map((p,i)=>({...other(p,i+3),stamp:2})));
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
    const sinks=new Set();
    const native=event=>{
        if(event.type==='bridge'){
            event.source=event.target=win;
            for(const handle of sinks)handle(event);
            return !event.defaultPrevented;
        }
        mock.actions.push(event.data);
        if(event.data?.notificationThread)mock.id=event.data.notificationThread.conversationId;
        return true;
    };
    const win={dispatchEvent:native,
        addEventListener(type,fn,capture){assert.equal(type,'bridge');assert.ok(capture);sinks.add(fn)},
        removeEventListener(type,fn){if(type==='bridge')sinks.delete(fn)}
    };
    const schedule=(callback,delay)=>{
        if(delay===3500)mock.expirePending=callback;
        return setTimeout(callback,delay);
    };
    const context=vm.createContext({document:doc,window:win,MessageEvent:DemoEvent,location:{origin:'app://-'},setTimeout:schedule,clearTimeout});
    const peer={id:index+1,evaluate:async expr=>{
        if(mock.evaluate)return mock.evaluate(expr,()=>vm.runInContext(expr,context));
        return vm.runInContext(expr,context);
    }};
    win.bridge=data=>{
        const {seq,id,lease}=JSON.parse(data);
        router.enqueue(peer,seq,id,lease);
    };
    const attach=lease=>vm.runInContext('('+install.toString()+')("bridge",'+JSON.stringify(lease)+','+
        isNotice.toString()+')',context);
    attach(alt);
    // A separate global object shares the DOM event destination but has
    // its own dispatchEvent reference, like the desktop preload.
    const isolated={dispatchEvent:native};
    const sandbox=vm.createContext({window:isolated,MessageEvent:DemoEvent,location:{origin:'app://-'},setTimeout,clearTimeout});
    vm.runInContext('('+installRelay.toString()+')("bridge",'+isNotice.toString()+')',sandbox);
    const relay=isolated[Symbol.for('codex-columns.notification-relay.v1')];
    router.clients.set(peer.id,peer);
    router.mapping.set(all[index].hwnd,peer.id);
    return Object.assign(mock,{win,native,attach,
        relay,external:data=>isolated.dispatchEvent(new DemoEvent('message',{source:isolated,origin:'app://-',data})),
        fire:(data,source=win)=>win.dispatchEvent(new DemoEvent('message',{source,origin:'app://-',data}))});
}
router.update(frame);
for(let i=0;i<3;i++)screens.push(mount(i));
function arrange(...states){
    router.reserved.clear();focus.length=0;
    router.update({generation:2,panes:all.slice(0,states.length).map((p,i)=>({...p,blank:!states[i]}))});
    all.slice(0,screens.length).forEach((p,i)=>router.mapping.set(p.hwnd,i+1));
    screens.forEach((s,i)=>{s.id=states[i];s.draft='';s.attached=false;s.actions=[];s.evaluate=null;s.win[api].renew();s.relay.renew()});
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
    arrange(alt,alt,alt);screens[2].draft='Unsent reply';screens[0].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,alt,alt]);
    assert.equal(screens[2].draft,'Unsent reply');assert.deepEqual(focus,[]);
    arrange(alt,null,alt);screens[0].fire({type:'navigate-to-route',path:'/local/'+id});
    assert.equal(screens[0].actions.length,1);assert.deepEqual(focus,[]);
    arrange(alt,null,alt);screens[0].fire(notice);router.update(null);
    await router.queue;
    assert.equal(screens[0].actions.length,0);assert.deepEqual(focus,[]);
    // A preload can dispatch in its own world, bypassing the page override.
    for(let n=0;n<2;n++){
        arrange(alt,alt,id);
        screens[1].external(notice);
        await expect([alt,alt,id],2,0);
    }
    arrange(alt,alt,id);
    screens[1].external({type:'navigate-to-route',path:'/local/'+id});
    assert.equal(screens[1].actions.length,1);
    assert.deepEqual(focus,[]);

    arrange(alt,alt,id);
    const saved=router.mapping.get(all[2].hwnd);
    router.mapping.delete(all[2].hwnd);
    screens[1].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,alt,id]);
    assert.equal(screens[1].actions.length,0);
    router.mapping.set(all[2].hwnd,saved);

    arrange(alt,alt,id);
    let failedOnce=false;
    screens[2].evaluate=(expr,run)=>{
        if(!failedOnce && expr.endsWith('?.snapshot()')){failedOnce=true;throw Error('renderer waking')}
        return run();
    };
    screens[1].fire(notice);
    await expect([alt,alt,id],2,0);

    arrange(alt,alt,id);
    screens[2].evaluate=(expr,run)=>expr.endsWith('?.snapshot()') ? {...run(),id:null,empty:false}:run();
    screens[1].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,alt,id]);
    assert.ok(screens.every(p=>!p.actions.length));

    arrange(alt,null,id);
    let delayed=true;
    screens[2].evaluate=(expr,run)=>{
        if(delayed&&expr.endsWith('.snapshot()')){delayed=false;return {...run(),id:null,empty:false}}
        return run();
    };
    screens[0].fire(notice);
    await expect([alt,null,id],2,0);

    arrange(alt,null,null);
    screens[1].evaluate=(expr,run)=>{
        const v=run();
        if(expr.includes('.deliver('))screens[1].id=null;
        return v;
    };
    screens[0].fire(notice);
    screens[2].fire(notice);
    await router.queue;
    assert.equal(screens.reduce((s,p)=>s+p.actions.length,0),1,'one delivery while the first renderer is still loading');
    assert.equal(screens[1].actions.length,1);
    assert.equal(screens[2].actions.length,0);
    assert.ok(focus.every(([slot])=>slot===1));


    arrange(alt,null,id);
    let skeleton=true;
    screens[2].evaluate=(expr,run)=>{
        if(skeleton && expr.endsWith('?.snapshot()')){
            skeleton=false;
            return {...run(),id:null,empty:true,unresolved:false};
        }
        return run();
    };
    screens[1].fire(notice);
    await expect([alt,null,id],2,0);
    for(let i=3;i<6;i++)screens.push(mount(i));
    arrange(alt,null,alt,alt,alt,null);
    router.update({generation:2,panes:router.frame.panes.map(p=>p.slot===5?{...p,shown:false,rightmost:false}:p)});
    for(let i=0;i<5;i++)router.mapping.set(all[i].hwnd,i+1);
    router.mapping.delete(all[5].hwnd);
    screens[0].fire(notice);
    await expect([alt,id,alt,alt,alt,null],1,1);
    arrange(alt,null,alt,alt,null,alt);screens[3].fire(notice);
    await expect([alt,null,alt,alt,id,alt],4,1);
    arrange(alt,alt,alt,alt,null,alt);screens[0].fire(notice);
    await expect([alt,alt,alt,alt,id,alt],4,1);
    arrange(alt,id,alt,alt,id,alt);screens[3].fire(notice);
    await expect([alt,id,alt,alt,id,alt],4,0);
    arrange(alt,null,alt,alt,id,alt);
    screens[5].evaluate=(expr,run)=>{if(expr.endsWith('?.snapshot()'))throw Error('unavailable');return run()};
    screens[0].fire(notice);
    await expect([alt,null,alt,alt,id,alt],4,0);
    arrange(alt,null,alt,alt,id,alt);
    screens[0].evaluate=(expr,run)=>{if(expr.includes('.valid('))screens[4].id=alt;return run()};
    screens[0].fire(notice);
    await expect([alt,id,alt,alt,alt,alt],1,1);
    arrange(alt,null,alt,alt,id,id);
    screens[0].evaluate=(expr,run)=>{if(expr.includes('.valid('))screens[4].id=alt;return run()};
    screens[0].fire(notice);
    await expect([alt,null,alt,alt,alt,id],5,0);
    arrange(alt,null,alt,alt,id,id);
    let validations=0;
    screens[0].evaluate=(expr,run)=>{
        if(expr.includes('.valid('))screens[4+validations++].id=alt;
        return run();
    };
    screens[0].fire(notice);
    await router.queue;
    assert.equal(validations,2);
    assert.deepEqual(screens.map(p=>p.id),[alt,null,alt,alt,alt,alt]);
    assert.deepEqual(focus,[]);
    assert.ok(screens.every(s=>s.actions.length===0));
    arrange(alt,alt,id,alt,alt,alt);
    screens[0].evaluate=(expr,run)=>{if(expr.includes('.valid('))screens[2].id=alt;return run()};
    screens[0].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,alt,alt,alt,alt,alt]);
    assert.deepEqual(focus,[]);
    assert.ok(screens.every(s=>s.actions.length===0));
    arrange(alt,null,alt,alt,alt,alt);
    router.mapping.delete(all[3].hwnd);
    screens[3].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,null,alt,alt,alt,alt]);
    assert.equal(screens[3].actions.length,0);assert.deepEqual(focus,[]);
    screens[3].win[api].dispose();
    screens[3].fire(notice);
    assert.deepEqual(screens.map(p=>p.id),[alt,null,alt,id,alt,alt]);
    assert.equal(screens[3].actions.length,1);assert.deepEqual(focus,[]);
    screens[3].attach(alt);
    arrange(alt,alt,alt,alt,alt,alt);screens[3].fire(notice);
    await expect([alt,alt,alt,alt,alt,id],5,1);
    arrange(alt,null,alt,alt,alt,alt);screens[3].fire(notice);
    router.update({generation:3,panes:router.frame.panes.map(p=>p.slot>=3?{...p,stamp:3}:p)});
    await router.queue;
    assert.equal(screens[3].actions.length,0);assert.equal(screens[1].actions.length,0);assert.deepEqual(focus,[]);
    arrange(alt,null,alt,alt,alt,alt);screens[0].fire(notice);
    router.update({generation:3,panes:router.frame.panes.filter(p=>p.slot>=3)});
    await router.queue;
    assert.equal(screens[0].actions.length,0);assert.equal(screens[5].actions.length,0);assert.deepEqual(focus,[]);
    arrange(alt,null,alt,alt,alt,alt);
    screens[0].win[api].dispose();screens[0].attach(id);screens[0].fire(notice);
    screens[0].win[api].dispose();screens[0].attach(alt);
    screens[0].id=alt;screens[0].fire(notice);
    await expect([alt,id,alt,alt,alt,alt],1,1);
    async function declined(oldHost=false){
        arrange(...Array(oldHost?3:6).fill(alt));
        if(oldHost){
            router.update(parseFrame(JSON.stringify(legacy)));
            panes.forEach((p,i)=>router.mapping.set(p.hwnd,i+1));
        }
        screens[2].evaluate=(expr,run)=>{
            if(!expr.includes('.deliver('))return run();

            return false;
        };
        screens[0].fire(notice);
        await router.queue;
        assert.equal(screens[0].id,alt);
        assert.equal(screens[0].actions.length,0);
        assert.equal(screens[2].actions.length,0);
        assert.deepEqual(focus,[]);
    }
    await declined();
    await declined(true);
    // A temporarily unavailable destination must not be replayed at the source.
    arrange(alt,alt,id,alt,alt,alt);
    let ready=false;
    screens[2].evaluate=(expr,run)=>{
        if(expr.endsWith('?.snapshot()')&&!ready){
            ready=true;return {...run(),id:null,empty:false,canOverwrite:true};
        }
        if(expr.includes('.deliver('))return false;
        return run();
    };
    screens[1].fire(notice);
    await expect([alt,alt,id,alt,alt,alt],2,0);
    arrange(alt,alt,alt,alt,alt,alt);
    screens[2].evaluate=(expr,run)=>{
        const answer=run();
        if(expr.includes('.deliver('))throw Error('reply lost');
        return answer;
    };
    screens[0].fire(notice);
    await router.queue;
    assert.deepEqual(screens.map(p=>p.id),[alt,alt,id,alt,alt,alt]);
    assert.equal(screens[0].actions.length,0);assert.equal(screens[2].actions.length,1);
    arrange(alt,null,alt,alt,alt,alt);
    screens[0].fire(notice);screens[0].expirePending();
    await router.queue;
    assert.equal(screens[0].actions.length,0);
    assert.equal(screens[1].actions.length,0);assert.deepEqual(focus,[]);
    arrange(alt,alt,id,alt,alt,alt);
    screens[1].win[api].dispose();screens[1].external(notice);
    assert.equal(screens[1].actions.length,1,'relay defers to native after main hook is removed');
    console.log('PASS two repeat clicks from a separate preload, transient IDs, no replay or duplicate delivery');
    console.log('PASS simulated desktop notification delivery, multiple windows, draft protection, ordinary links and stale origins');
} finally {
    for(const p of screens){p.win[api]?.dispose();p.relay.dispose();assert.equal(p.win.dispatchEvent,p.native)}
}

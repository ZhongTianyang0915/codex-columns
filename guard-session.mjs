// Windows only. Attach only to this launcher's own Store process on loopback.
import {execFile,spawn} from 'node:child_process';
import {promisify} from 'node:util';
import {createServer} from 'node:net';
import {dirname,join,resolve} from 'node:path';
import {pathToFileURL} from 'node:url';
import {readFile} from 'node:fs/promises';
import {setTimeout as wait} from 'node:timers/promises';
const exec=promisify(execFile);
const local='127.0.0.1';
const guard=await readFile(new URL('./scroll-guard.js',import.meta.url),'utf8');

export function pageSocket(page,port) {
    try {
        const app=new URL(page.url), ws=new URL(page.webSocketDebuggerUrl);
        if (page.type!=='page' || app.protocol!=='app:' || app.host!=='-' ||
            app.pathname!=='/index.html' || (app.searchParams.get('initialRoute')||'/')!=='/' ||
            !/^[\w-]+$/.test(page.id) ||
            ws.href!=='ws://'+local+':'+port+'/devtools/page/'+page.id) return null;
        return ws.href;
    } catch {return null}
}
export function owned(list,port,pid) {
    const rows=list.split(/\r?\n/).map(line=>line.trim().split(/\s+/))
        .filter(r=>r[0]==='TCP' && r[1]?.endsWith(':'+port) &&
            (r[2]==='0.0.0.0:0'||r[2]==='[::]:0'));
    return rows.length===1 && rows[0][1]===local+':'+port && Number(rows[0].at(-1))===pid;
}
export function expression(matrix='',intro=false) {
    return '(()=>{if(self!==top || location.protocol!=="app:" || location.host!=="-" || '+
        'location.pathname!=="/index.html" || (new URLSearchParams(location.search).get("initialRoute")||"/")!=="/" || !document.body)return false;\n'+
        guard+'\n'+(matrix?'globalThis.__localMatrixSkipIntro='+(!intro)+';if(!('+matrix+'))return false;\n':'')+
        'return !!window[Symbol.for("codex-columns.scroll-guard.v1")]})()';
}
function attach(address,code,matrix) {
    const socket=new WebSocket(address);
    let pending=false;
    const check='!!window[Symbol.for("codex-columns.scroll-guard.v1")]'+
        (matrix?' && !!document.getElementById("local-codex-matrix-controls")':'');
    let timer;
    const send=(id,expression)=>{
        if(socket.readyState!==1 || pending)return;
        pending=true;
        timer=setTimeout(()=>socket.close(),5000);
        socket.send(JSON.stringify({id,method:'Runtime.evaluate',params:{expression,returnByValue:true}}));
    };
    socket.onopen=()=>send(1,code);
    socket.onmessage=e=>{
        let m;
        try {m=JSON.parse(e.data)}catch{return}
        if(m.id!==1 && m.id!==2)return;
        clearTimeout(timer);pending=false;
        if(m.id===2 && m.result?.result?.value!==true)send(1,code);
    };
    socket.onerror=()=>socket.close();
    return {socket,check:()=>send(2,check)};
}
export async function runGuard(executable,matrix='',intro=false) {
    if (!/^[a-z]:\\Program Files\\WindowsApps\\OpenAI\.Codex_[\w.~-]+\\app\\ChatGPT\.exe$/i.test(executable))
        throw Error('Expected the installed Codex Store executable');
    const code=expression(matrix,intro);
    const port=await new Promise((ok,fail)=>{
        const server=createServer();
        server.once('error',fail);
        server.listen(0,local,()=>{
            const n=server.address().port;
            server.close(err=>err?fail(err):ok(n));
        });
    });
    const child=spawn(executable,['--remote-debugging-address='+local,'--remote-debugging-port='+port],
        {cwd:dirname(executable),stdio:'ignore',windowsHide:true});
    let stopped=false;
    child.once('exit',()=>{stopped=true});
    child.once('error',()=>{stopped=true;process.exitCode=1});
    const pages=new Map();
    try {
        while(!stopped) {
            try {
                const {stdout}=await exec(join(process.env.SystemRoot,'System32','netstat.exe'),
                    ['-ano','-p','TCP'],{windowsHide:true,timeout:3500});
                if (stopped) break;
                if (owned(stdout,port,child.pid)) {
                    const response=await fetch('http://'+local+':'+port+'/json/list',
                        {redirect:'error',signal:AbortSignal.timeout(1600)});
                    const list=await response.json();
                    if (stopped) break;
                    const active=new Set(list.map(p=>pageSocket(p,port)).filter(Boolean));
                    for(const [url,page] of pages) {
                        if(!active.has(url)||page.socket.readyState>=2) {
                            page.socket.close();pages.delete(url);
                        }
                    }
                    for(const url of active) {
                        if(!pages.has(url)) pages.set(url,attach(url,code,!!matrix));
                        else pages.get(url).check();
                    }
                }
            } catch { /* A window or its listener can disappear while enumerating. */ }
            await wait(pages.size?3000:1200);
        }
    } finally {for (const page of pages.values())page.socket.close()}
}
if(process.argv[1] && pathToFileURL(resolve(process.argv[1])).href===import.meta.url)
    await runGuard(process.argv[2]||'');

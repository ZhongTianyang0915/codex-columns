import assert from 'node:assert/strict';
import {readFileSync,existsSync} from 'node:fs';
import {owned,pageSocket,expression} from './guard-session.mjs';
const port=21420;
const url='ws://127.0.0.1:21420/devtools/page/abc';
const mock={url:'app://-/index.html?initialRoute=%2F',id:'abc',type:'page',webSocketDebuggerUrl:url};
assert.equal(pageSocket(mock,port),url);
for(const other of [{type:'iframe'},{url:'https://example.org/index.html'},
    {url:'app://-/index.html?initialRoute=/settings'},{id:'def'},
    ...[url.replace('127.0.0.1','example.org'),url+'?x',url.replace('21420','1234')].map(webSocketDebuggerUrl=>({webSocketDebuggerUrl}))])
    assert.equal(pageSocket({...mock,...other},port),null);
const listing=' TCP 127.0.0.1:21420 0.0.0.0:0 LISTENING 456';
assert.equal(owned(listing,port,456),true);
assert.equal(owned(listing,port,654),false);
assert.equal(owned(listing.replace('127.0.0.1','0.0.0.0'),port,456),false);
assert.equal(owned(listing+'\n'+listing,port,456),false);
const effect=new URL('./matrix-effect.js',import.meta.url);
const fn=new Function('self','top','location','document','return '+expression(existsSync(effect)?readFileSync(effect,'utf8'):''));
assert.equal(fn(0,0,new URL('https://example.org/index.html'),{}),false);
assert.equal(fn(1,0,new URL('app://-/index.html'),{}),false);
console.log('Guard session target, ownership, script and frame checks passed.');

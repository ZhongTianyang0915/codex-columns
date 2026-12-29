import assert from 'node:assert/strict';
import {mkdtempSync,readFileSync,writeFileSync,rmSync,existsSync} from 'node:fs';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {spawnSync} from 'node:child_process';
import {pathToFileURL} from 'node:url';

const edge = process.env.EDGE_PATH || join(process.env['ProgramFiles(x86)'],'Microsoft','Edge','Application','msedge.exe');
const profile = mkdtempSync(join(tmpdir(),'columns-scroll-'));
const file = join(profile,'test.html');
const script = new URL('./scroll-guard.js',import.meta.url);
const source = existsSync(script) ? readFileSync(script,'utf8') : '';
async function exercise(){
  const wait = ms=>new Promise(resolve=>setTimeout(resolve,ms));
  const failures=[];
  let checks=0;
  function check(value,name){checks++; if(!value)failures.push(name)}
  function make(id){
    const box=document.createElement('div');
    box.className='thread-scroll-container';
    box.dataset.mcpAppScrollHost='true';
    box.dataset.conversationId=id;
    box.style.cssText='width:360px;height:310px;overflow:auto;overflow-anchor:none';
    for(let i=0;i<50;i++){
      const turn=document.createElement('div');
      turn.dataset.turnKey=id+'-'+i;
      turn.style.height='120px';
      turn.innerHTML='<p style="margin:0;height:60px">row</p><p style="margin:0;height:60px">row</p>';
      box.append(turn);
    }
    document.body.append(box);
    return box;
  }
  const a=make('a'), b=make('b'), c=make('c');
  const unrelated=make('other');
  unrelated.className='preview';
  unrelated.removeAttribute('data-mcp-app-scroll-host');
  const bottom=el=>el.scrollHeight-el.clientHeight-el.scrollTop<=2;
  a.scrollTop=5690;b.scrollTop=2430;c.scrollTop=5690;unrelated.scrollTop=5690;
  install();install();
  await wait(250);
  function jump(el,width,top){el.style.width=width+'px';el.scrollTop=top}
  jump(a,240,620);
  b.children[1].style.height='240px';jump(b,240,340);
  jump(unrelated,240,321);
  await wait(280);
  check(bottom(a),'bottom after opening');
  check(b.scrollTop===2550,'turn offset after reflow');
  check(c.scrollTop===5690,'other pane untouched');
  check(unrelated.scrollTop===321,'preview untouched');
  jump(a,360,1100);setTimeout(()=>{a.scrollTop=440},150);
  await wait(580);
  check(bottom(a),'delayed second jump on close');
  jump(c,270,215);
  await wait(65);
  c.dispatchEvent(new WheelEvent('wheel',{deltaY:-300,bubbles:true}));
  c.scrollTop=2010;
  await wait(330);
  check(c.scrollTop===2010,'manual wheel wins');
  b.style.display='none';await wait(110);
  b.scrollTop=0;b.style.display='block';b.scrollTop=105;
  await wait(350);
  check(b.scrollTop===2550,'return from hidden tab');
  a.dataset.conversationId='new-chat';
  jump(a,260,530);
  await wait(310);
  check(a.scrollTop===530,'no transfer to another conversation');
  await wait(1200);
  b.scrollTop=1720;await wait(220);
  check(b.scrollTop===1720,'not locked outside transition');
  jump(b,288,88);await wait(65);
  b.dispatchEvent(new KeyboardEvent('keydown',{key:'PageUp',bubbles:true}));
  b.scrollTop=484;await wait(390);
  check(b.scrollTop===484,'keyboard navigation wins');
  const d=make('d');d.scrollTop=5690;await wait(350);
  jump(d,280,890);await wait(300);
  check(bottom(d),'later pane');
  const e=make('e');e.scrollTop=5690;
  const link=document.createElement('a');link.href='https://example.invalid/preview';link.onclick=ev=>{ev.preventDefault();e.scrollTop=821};
  e.lastChild.prepend(link);await wait(180);link.click();await wait(310);
  check(bottom(e),'same-width preview');
  const f=make('f');f.scrollTop=5690;await wait(180);
  f.remove();await wait(120);
  const recreated=make('f');recreated.scrollTop=241;await wait(320);
  check(bottom(recreated),'same conversation remounted');
  const g=make('g');g.scrollTop=5690;await wait(180);
  g.setAttribute('inert','');await wait(80);
  g.removeAttribute('inert');g.scrollTop=341;await wait(280);
  check(bottom(g),'inert panel returns');
  const h=make('h');h.scrollTop=5690;await wait(160);
  h.replaceChildren(...Array.from(h.children).map((node,i)=>{
    const clone=node.cloneNode(true);clone.dataset.turnKey='other-'+i;return clone}));
  h.dataset.conversationId='switched';jump(h,210,421);await wait(320);
  check(h.scrollTop===421,'new thread during transition');
  const i=make('i');i.scrollTop=5690;
  const open=document.createElement('a');open.href='https://example.invalid/file';
  open.onclick=ev=>ev.preventDefault();i.lastChild.prepend(open);
  const close=document.createElement('button');close.setAttribute('aria-label','Close preview');
  document.body.append(close);await wait(250);open.click();await wait(1200);
  i.scrollTop=321;i.dispatchEvent(new Event('scroll'));await wait(180);
  close.click();await wait(300);
  check(bottom(i),'reopen checkpoint on close after delayed preview jump');
  open.click();await wait(100);
  i.dispatchEvent(new WheelEvent('wheel',{bubbles:true}));i.scrollTop=1550;
  i.dispatchEvent(new Event('scroll'));await wait(230);close.click();await wait(120);
  check(i.scrollTop===1550,'do not revive a cancelled checkpoint');
  // Narrow panels temporarily remove the composer (and therefore its thread ID).
  const narrow=make('narrow');
  delete narrow.dataset.conversationId;
  const composer=document.createElement('div');
  composer.dataset.aboveComposerConversationId='narrow';
  narrow.append(composer);narrow.scrollTop=5690;await wait(180);
  narrow.setAttribute('inert','');composer.remove();narrow.style.width='0px';await wait(220);
  narrow.removeAttribute('inert');narrow.style.width='220px';narrow.scrollTop=312;
  await wait(70);narrow.append(composer);await wait(410);
  check(bottom(narrow),'keep bookmark while composer ID is temporarily missing');
  narrow.setAttribute('inert','');composer.remove();await wait(120);
  composer.dataset.aboveComposerConversationId='unrelated';
  narrow.append(composer);narrow.removeAttribute('inert');narrow.scrollTop=123;await wait(350);
  check(narrow.scrollTop===123,'new composer ID must discard previous bookmark');
  // Narrow previews unmount parts of the transcript in several independent tasks.
  const slow=make('slow');
  delete slow.dataset.conversationId;
  const input=document.createElement('div');
  input.dataset.aboveComposerConversationId='slow';
  slow.append(input);
  const openFile=document.createElement('span');
  openFile.setAttribute('role','button');
  openFile.setAttribute('data-file-reference','');
  openFile.setAttribute('data-inline-mention-interactive','');
  slow.children[26].append(openFile);
  slow.scrollTop=3077;
  await wait(200);
  const press=el=>el.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,pointerType:'mouse',button:0}));
  press(openFile);
  openFile.click();
  slow.setAttribute('inert','');
  input.remove();slow.scrollTop=0;
  await wait(1400);
  const dismiss=document.createElement('button');
  dismiss.setAttribute('aria-label','Close notes.txt');document.body.append(dismiss);
  dismiss.click();slow.removeAttribute('inert');
  await wait(1650);
  slow.append(input);
  await wait(240);
  check(slow.scrollTop===3077,'restore history when ID returns well after closing');
  slow.scrollTop=0;slow.dispatchEvent(new Event('scroll'));await wait(220);
  check(slow.scrollTop===3077,'second reset after close');
  slow.dispatchEvent(new WheelEvent('wheel',{bubbles:true,deltaY:-50}));
  slow.scrollTop=1560;await wait(230);
  check(slow.scrollTop===1560,'delayed recovery respects manual scroll');

  const late=make('late');
  const doc=document.createElement('a');doc.href='https://example.invalid/report';
  doc.onclick=ev=>ev.preventDefault();late.lastChild.prepend(doc);
  late.scrollTop=5690;await wait(180);
  press(doc);doc.click();await wait(1320);
  late.scrollTop=0;late.dispatchEvent(new Event('scroll'));await wait(230);
  check(bottom(late),'late same-width reset before closing');
  dismiss.click();await wait(1450);late.scrollTop=0;
  late.dispatchEvent(new Event('scroll'));await wait(240);
  check(bottom(late),'late same-width reset after closing');

  const pressHost=make('press');
  const file=document.createElement('span');file.setAttribute('data-markdown-sandbox-href','local.txt');
  pressHost.children[30].prepend(file);pressHost.scrollTop=3581;await wait(200);
  press(file);pressHost.scrollTop=0;file.click();await wait(260);
  check(pressHost.scrollTop===3581,'save before pointerdown changes scrollTop');
  pressHost.dispatchEvent(new KeyboardEvent('keydown',{key:'Home',bubbles:true}));
  pressHost.scrollTop=0;await wait(250);
  check(pressHost.scrollTop===0,'Home cancels pending file restores');

  const old=make('async');
  old.scrollTop=2456;await wait(180);
  const inline=document.createElement('span');inline.dataset.inlineMentionInteractive='true';
  old.children[21].append(inline);press(inline);inline.click();
  old.remove();await wait(120);
  const fresh=old.cloneNode(false);
  delete fresh.dataset.conversationId;
  document.body.append(fresh);await wait(150);
  fresh.append(...[...old.children].slice(0,8));await wait(170);
  fresh.dataset.conversationId='async';await wait(180);
  fresh.append(...old.children);await wait(280);
  check(fresh.scrollTop===2456,'remount starts empty and renders old turn later');
  fresh.dataset.conversationId='different';fresh.scrollTop=111;
  await wait(240);
  check(fresh.scrollTop===111,'delayed work stops on conversation change');

  const guardOnly=make('other-reader');guardOnly.scrollTop=2120;await wait(180);
  const link2=document.createElement('span');link2.dataset.fileReference='';
  guardOnly.children[18].prepend(link2);press(link2);link2.click();
  guardOnly.dispatchEvent(new WheelEvent('wheel',{bubbles:true}));
  guardOnly.scrollTop=1010;await wait(160);dismiss.click();await wait(220);
  check(guardOnly.scrollTop===1010,'cancelled preview cannot restore on another close');

  const stale=make('stale');stale.scrollTop=2500;await wait(180);
  stale.remove();await wait(60);
  const stranger=make('stranger');stranger.dataset.conversationId='stale';
  stranger.scrollTop=120;await wait(150);stranger.dataset.conversationId='stranger';await wait(160);
  check(stranger.scrollTop===120,'a stale ID alone cannot move unrelated turns');

  const article=make('article');
  const body=article.children[9];body.style.height='auto';
  body.replaceChildren(...Array.from({length:36},()=>{
    const node=document.createElement('p');node.style.cssText='margin:0;height:45px';return node;
  }));
  article.scrollTop=1810;await wait(160);
  const ref=document.createElement('span');ref.dataset.fileReference='';
  body.children[17].append(ref);press(ref);ref.click();
  const originalY=body.children[16].getBoundingClientRect().top-article.getBoundingClientRect().top;
  const rebuilt=article.cloneNode(true);article.remove();await wait(80);
  const contents=rebuilt.children[9], rest=[...contents.children].slice(10);
  for(const node of rest) node.remove();
  document.body.append(rebuilt);await wait(1600);
  contents.firstChild.style.height='265px';contents.append(...rest);await wait(320);
  check(Math.abs(contents.children[16].getBoundingClientRect().top-rebuilt.getBoundingClientRect().top-originalY)<1,
    'remounted long reply retains the paragraph after earlier blocks grow');
  rebuilt.dispatchEvent(new WheelEvent('wheel',{bubbles:true}));await wait(160);

  const unrelatedClose=document.createElement('button');
  unrelatedClose.setAttribute('aria-label','Close application settings');document.body.append(unrelatedClose);
  const reader=make('reader');reader.scrollTop=3500;await wait(180);
  const button=document.createElement('span');button.dataset.fileReference='';
  reader.children[30].prepend(button);button.click();await wait(3400);
  reader.scrollTop=555;reader.dispatchEvent(new Event('scroll'));await wait(160);
  unrelatedClose.click();await wait(185);
  check(reader.scrollTop===555,'closing unrelated settings does not replay a preview');

  const slowId=make('eventual');
  delete slowId.dataset.conversationId;
  const composer2=document.createElement('div');
  composer2.dataset.aboveComposerConversationId='eventual';
  slowId.append(composer2);slowId.scrollTop=3555;await wait(200);
  slowId.setAttribute('inert','');composer2.remove();slowId.scrollTop=0;await wait(100);
  slowId.removeAttribute('inert');await wait(3600);slowId.append(composer2);await wait(180);
  check(slowId.scrollTop===3555,'late composer after passive wait');
  slowId.dispatchEvent(new Event('touchstart',{bubbles:true}));slowId.scrollTop=512;await wait(300);
  check(slowId.scrollTop===512,'touch scrolling cancels pending recovery');

  const touch=make('touch-file'),touchLink=document.createElement('span');
  touchLink.dataset.fileReference='';touch.children[25].prepend(touchLink);
  touch.scrollTop=2976;await wait(160);
  touchLink.dispatchEvent(new PointerEvent('pointerdown',{bubbles:true,pointerType:'touch'}));
  touch.scrollTop=0;touchLink.dispatchEvent(new Event('touchstart',{bubbles:true}));
  touchLink.click();await wait(190);
  check(touch.scrollTop===2976,'a touch tap keeps the pre-focus position');
  touchLink.dispatchEvent(new Event('touchmove',{bubbles:true}));touch.scrollTop=2340;
  await wait(280);
  check(touch.scrollTop===2340,'a touch drag cancels a pending preview reset');
  const otherSurface=document.createElement('section');
  otherSurface.dataset.appShellPageSurface='true';document.body.append(otherSurface);
  const closeTab=document.createElement('button');closeTab.setAttribute('role','tab');
  otherSurface.append(closeTab);closeTab.click();await wait(150);
  check(reader.scrollTop===555,'tabs in another page surface cannot replay a bookmark');

  document.getElementById('results').textContent=JSON.stringify({checks,failures});
}
try {
  writeFileSync(file,'<!DOCTYPE html><meta charset=utf-8><pre id="results"></pre><script>function install(){'+source+'\n}\n('+exercise+')().catch(e=>document.getElementById("results").textContent=e.message)</script>');
  const p=spawnSync(edge,['--headless=new','--disable-gpu','--no-first-run','--disable-background-networking',
    '--no-default-browser-check','--user-data-dir='+profile,'--virtual-time-budget=50000','--dump-dom',pathToFileURL(file).href],
    {encoding:'utf8',windowsHide:true,timeout:30000});
  assert.equal(p.status,0,p.error?.message||p.stderr.slice(-300));
  const result=p.stdout.match(/<pre id="results">([^<]+)<\/pre>/)?.[1];
  assert.ok(result,'no result from Edge');
  const report=JSON.parse(result);
  console.log(report);
  assert.deepEqual(report.failures,[]);
}finally{rmSync(profile,{recursive:true,force:true,maxRetries:5,retryDelay:180})}

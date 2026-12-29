// One controller per document. No message text, persistent storage or network access.
(() => {
    const key = Symbol.for('codex-columns.scroll-guard.v1');
    if (window[key] || window !== window.top || !document.body) return;
    const host = '.thread-scroll-container[data-mcp-app-scroll-host]';
    const turn = '[data-turn-key]';
    const blocks = 'p,li,pre,table,h1,h2,h3,[data-user-message-bubble]';
    const fileLink = 'a[href]:not([href^="#"]),[role=link],[data-inline-mention-interactive],'+
        '[data-markdown-raw-link-label],[data-markdown-sandbox-href],[data-file-reference],[data-internal-link]';
    const panes = new Map();
    const listeners = new AbortController();
    const on = (target, type, fn) => target.addEventListener(type, fn,
        {capture:true, passive:true, signal:listeners.signal});

    // A preview can replace the host instead of resizing it. Only retain geometry briefly.
    const detached=new Map();
    function identity(el) {
        const panel = el.closest('[data-tab-id]');
        const scope=panel || el.closest('[data-app-shell-page-surface]') || el.parentElement;
        const id = el.closest('[data-conversation-id]')?.dataset.conversationId ||
            el.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId ||
            el.querySelector('[data-chatgpt-selection-conversation-id]')?.dataset.chatgptSelectionConversationId ||
            (scope?.querySelectorAll(host).length===1 ?
                scope.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId : undefined);
        return [panel?.dataset.tabId, id, location.pathname, location.hash].join('|');
    }
    function width(el) {
        return el.closest('[hidden],[inert],[aria-hidden="true"]') ? 0 : el.clientWidth;
    }
    function save(el, state) {
        if (!el.isConnected || state.hold || width(el) !== state.width || !state.width || !el.clientHeight) return;
        const rows = el.querySelectorAll(turn);
        if (!rows.length) return;
        const bottom = el.scrollHeight - el.clientHeight - el.scrollTop <= 24;
        const edge = el.getBoundingClientRect().top;
        let row = rows[rows.length-1];
        let anchor = row, blockIndex = -1;
        if (!bottom) {
            for (const item of rows) {
                if (item.getBoundingClientRect().bottom > edge + 2) {row = item; break}
            }
            anchor = row;
            const candidates=row.querySelectorAll(blocks);
            for (let i=0;i<candidates.length;i++) {
                const block=candidates[i];
                if (block.getBoundingClientRect().bottom > edge + 2) {anchor=block;blockIndex=i;break}
            }
        }
        state.witness=rows[0];
        state.saved = {id:identity(el), bottom, row:row.dataset.turnKey, anchor, blockIndex, tag:anchor.tagName,
            offset:anchor.getBoundingClientRect().top-edge, rowOffset:row.getBoundingClientRect().top-edge,
            top:el.scrollTop, extent:el.scrollHeight, width:state.width};
    }
    function release(state) {
        clearTimeout(state.sample);state.sample=0;
        for (const t of state.timers) clearTimeout(t);
        state.timers.length=0;
        clearTimeout(state.retry);state.retry=0;
        state.hold=false;state.waiting=false;
    }
    function restore(el,state) {
        const mark=state.saved;
        if (!state.hold || !mark || !el.isConnected || !width(el) || !el.clientHeight) return;
        const current=identity(el);
        state.waiting=true;
        if (current!==mark.id) {
            // A full-width preview drops the composer before the transcript.
            // Wait for its ID to return before deciding whether the chat changed.
            if (mark.id.split('|')[1] && !current.split('|')[1]) return;
            release(state);
            state.saved=null;state.preview=null;state.press=null;
            return;
        }
        const row=el.querySelector('[data-turn-key="'+CSS.escape(mark.row)+'"]');
        // A virtual list can temporarily unmount the old row. Only seek it
        // when a stable conversation ID or another retained turn matches.
        if (!row && !el.querySelector(turn)) return;
        if (!row && !mark.id.split('|')[1] && !state.witness?.isConnected) return;
        let target,waitForBlock=false;
        if (mark.bottom) target=el.scrollHeight-el.clientHeight;
        else if (row) {
            // A remounted turn can be a very long article. Re-find its paragraph
            // by structure only, without storing any of the conversation text.
            let node=mark.anchor && row.contains(mark.anchor) ? mark.anchor : null;
            if (!node && mark.blockIndex>=0) {
                const block=row.querySelectorAll(blocks)[mark.blockIndex];
                if (block?.tagName===mark.tag) node=block;
                else waitForBlock=true;
            }
            const same=!!node;
            node ||= row;
            const delta=node.getBoundingClientRect().top-el.getBoundingClientRect().top-
                (same ? mark.offset : mark.rowOffset);
            target=el.scrollTop+delta/(el.currentCSSZoom || 1);
        } else {
            target=mark.width===el.clientWidth ? mark.top : mark.top*el.scrollHeight/mark.extent;
        }
        state.waiting=waitForBlock || !row || (!mark.bottom && target>el.scrollHeight-el.clientHeight+1);
        if (Math.abs(target-el.scrollTop)>1) el.scrollTo({top:target,behavior:'instant'});
    }
    function recoverPreview(el,state) {
        const mark=state.preview;
        if (mark && performance.now()-mark.created<300000 && mark.id.split('|')[1] && !identity(el).split('|')[1]) {
            state.saved=mark;
            return true;
        }
        state.preview=null;
        if (mark && performance.now()-mark.created<300000 && mark.id===identity(el) &&
            (mark.id.split('|')[1] || el.querySelector('[data-turn-key="'+CSS.escape(mark.row)+'"]'))) {
            state.saved=mark;
            return true;
        }
        return false;
    }
    function transition(el,state) {
        release(state);
        if (!state.saved || !state.width) return;
        state.hold=true;
        restore(el,state);
        if (!state.hold) return;
        // The composer and virtualized turns can return long after a preview closes.
        // Retry once per batch of relevant changes, with a bounded passive wait.
        const settle=state.saved.created!=null ? 3200 : 1050;
        for (const delay of [32,96,205,385,680,1050,1520,2200,3200]) {
            if (delay>settle) break;
            state.timers.push(setTimeout(()=>{
                restore(el,state);
                if (delay!==settle || !state.hold) return;
                if (!state.waiting) {release(state);save(el,state);return}
                state.timers.push(setTimeout(()=>{release(state);save(el,state)},30000));
            },delay));
        }
    }
    function retry(el,state) {
        if (!state.hold || state.retry || !state.width) return;
        state.retry=setTimeout(()=>{
            state.retry=0;
            if (!state.hold) return;
            const pending=state.waiting;
            restore(el,state);
            if (pending && state.hold && !state.waiting) transition(el,state);
        },16);
    }
    function sample(el,state) {
        if (state.hold || !state.width) return;
        clearTimeout(state.sample);state.sample=0;
        state.sample=setTimeout(()=>{state.sample=0;save(el,state)},80);
    }
    function measure(el) {
        const state=panes.get(el);
        if (!state) return;
        const now=width(el);
        if (state.width!==now) {
            if (now>state.width && now>=state.preview?.width) recoverPreview(el,state);
            state.width=now;
            transition(el,state);
        } else if (!state.saved && now) save(el,state);
    }
    const resize=new ResizeObserver(entries=>{for (const {target} of entries) measure(target)});
    function takeDetached(el,state) {
        if (!state.awaitingId) return false;
        const id=identity(el);
        if (!id.split('|')[1]) return false;
        const prior=detached.get(id);
        if (!prior) {state.awaitingId=false;return false}
        // IDs can lag one render behind a conversation switch. Require both the
        // same conversation and the bookmarked turn before moving a new host.
        if (!el.querySelector('[data-turn-key="'+CSS.escape(prior.mark.row)+'"]')) return false;
        state.awaitingId=false;
        clearTimeout(prior.expires);
        detached.delete(id);
        state.saved=prior.mark;
        state.preview=prior.preview;
        transition(el,state);
        return true;
    }
    function attach(el) {
        if (panes.has(el)) return;
        const state={width:width(el),timers:[],hold:false};
        panes.set(el,state);
        resize.observe(el);
        state.styles=new MutationObserver(()=>measure(el));
        state.styles.observe(el,{attributes:true,attributeFilter:['style','class']});
        state.awaitingId=detached.size>0;
        if (!takeDetached(el,state)) save(el,state);
    }
    function manual(e) {
        if (e.type==='keydown' && (!['PageUp','PageDown','Home','End','ArrowUp','ArrowDown',' '].includes(e.key) ||
                e.target.closest?.('input,textarea,[contenteditable=true]'))) return;
        for (const [el,state] of panes) {
            if (!el.contains(e.target) && !(e.type==='keydown' && e.target===document.body)) continue;
            const file=(e.type==='touchstart' || (e.type==='pointerdown' && e.button===0)) &&
                e.target.closest?.(fileLink);
            if (e.type==='touchstart' && file && state.press?.file===file &&
                performance.now()-state.press.at<500) continue;
            state.awaitingId=false;
            state.press=null;
            state.preview=null;
            release(state);
            state.saved=null;
            if (file) {
                // Focus changes on pointerdown can scroll the transcript before click.
                save(el,state);
                if (state.saved) state.press={file,mark:state.saved,at:performance.now()};
            } else sample(el,state);
        }
    }
    for (const name of ['wheel','touchstart','touchmove','pointerdown','pointercancel','keydown']) on(document,name,manual);
    on(document,'scroll',e=>{
        const state=panes.get(e.target);
        if (!state) return;
        measure(e.target);
        if (state.hold && state.saved?.created!=null) retry(e.target,state);
        sample(e.target,state);
    });
    on(document,'click',e=>{
        const file=e.target.closest?.(fileLink);
        const target=file || e.target.closest?.('a,button,[role=tab]');
        if (!target) return;
        for (const [el,state] of panes) {
            if (!state.width) continue;
            if (el.contains(target)) {
                const press=state.press;
                state.press=null;
                release(state);
                if (file && file===press?.file && performance.now()-press.at<2500 &&
                    press.mark.id===identity(el)) state.saved=press.mark;
                else save(el,state);
                if (state.saved && file) {
                    state.saved=state.preview={...state.saved,created:performance.now()};
                    transition(el,state);
                }
            } else if (state.preview) {
                const surface=target.closest('[data-app-shell-page-surface]');
                if (surface && !surface.contains(el)) continue;
                const header=target.closest('[data-app-shell-panel-header],[role=tab],[role=tablist]');
                const close=/^(close (tab|preview|panel)|關閉(預覽|分頁|面板)|关闭(预览|标签页|面板))(?:$|\s|\()/i;
                if (!header && !close.test(target.getAttribute('aria-label')||'')) continue;
                if (!surface && [...panes.values()].filter(p=>p.preview && p.width).length>1) continue;
                if (recoverPreview(el,state)) transition(el,state);
            }
        }
    });
    const changes=new MutationObserver(records=>{
        for (const [el,state] of panes) {
            if (el.isConnected) continue;
            if (state.saved && state.saved.id.split('|')[1]) {
                const mark={...state.saved,anchor:null};
                const entry={mark,preview:state.preview && {...state.preview,anchor:null}};
                clearTimeout(detached.get(mark.id)?.expires);
                entry.expires=setTimeout(()=>detached.delete(mark.id),30000);
                detached.set(mark.id,entry);
            }
            release(state);
            state.styles.disconnect();
            resize.unobserve(el);
            panes.delete(el);
        }
        // One identity/geometry read per affected pane, even when many rows mount at once.
        const changed=new Set(), updated=new Set();
        for (const r of records) {
            if (r.type==='attributes') {
                for (const el of panes.keys()) {
                    if (r.target===el || r.target.contains(el) ||
                        (r.attributeName.endsWith('conversation-id') && el.contains(r.target))) changed.add(el);
                }
                continue;
            }
            for (const node of r.addedNodes) {
                if (node.nodeType!==1 || !node.isConnected) continue;
                if (node.matches(host)) attach(node);
                for (const el of node.querySelectorAll(host)) attach(el);
            }
            for (const el of panes.keys()) if (el.contains(r.target)) updated.add(el);
        }
        for (const el of changed) {
            const state=panes.get(el);
            if (takeDetached(el,state)) continue;
            const current=identity(el);
            if (state.saved && width(el) && state.saved.id!==current &&
                (!state.saved.id.split('|')[1] || current.split('|')[1])) {
                release(state);state.saved=null;state.preview=null;state.press=null;sample(el,state);
            }
            measure(el);
            if (state.waiting) retry(el,state);
        }
        for (const el of updated) {
            const state=panes.get(el);
            if (takeDetached(el,state)) continue;
            if (state.waiting) retry(el,state);
            else if (!state.saved && !state.sample) sample(el,state);
        }
    });
    changes.observe(document.body,{subtree:true,childList:true,attributes:true,
        attributeFilter:['inert','aria-hidden','hidden','data-conversation-id','data-tab-id',
            'data-above-composer-conversation-id','data-chatgpt-selection-conversation-id']});
    for (const el of document.querySelectorAll(host)) attach(el);
    window[key]=()=>{listeners.abort();changes.disconnect();resize.disconnect();
        for (const state of panes.values()) {release(state);state.styles.disconnect()}
        for (const mark of detached.values()) clearTimeout(mark.expires);
        detached.clear();panes.clear();delete window[key]};
    window[key].revision=2;
})();

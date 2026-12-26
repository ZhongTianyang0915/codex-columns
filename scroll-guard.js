// One controller per document. No message text, persistent storage or network access.
(() => {
    const key = Symbol.for('codex-columns.scroll-guard.v1');
    if (window[key] || window !== window.top || !document.body) return;
    const host = '.thread-scroll-container[data-mcp-app-scroll-host]';
    const turn = '[data-turn-key]';
    const panes = new Map();
    const listeners = new AbortController();
    const on = (target, type, fn) => target.addEventListener(type, fn,
        {capture:true, passive:true, signal:listeners.signal});

    // A preview can replace the host instead of resizing it. Only retain geometry briefly.
    const detached=new Map();
    function identity(el) {
        const panel = el.closest('[data-tab-id]');
        const scope=el.closest('[data-app-shell-page-surface]') || panel || el.parentElement;
        const id = el.closest('[data-conversation-id]')?.dataset.conversationId ||
            el.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId ||
            el.querySelector('[data-chatgpt-selection-conversation-id]')?.dataset.chatgptSelectionConversationId ||
            scope?.querySelector('[data-above-composer-conversation-id]')?.dataset.aboveComposerConversationId;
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
        let anchor = row;
        if (!bottom) {
            for (const item of rows) {
                if (item.getBoundingClientRect().bottom > edge + 2) {row = item; break}
            }
            anchor = row;
            for (const block of row.querySelectorAll('p,li,pre,table,h1,h2,h3,[data-user-message-bubble]')) {
                if (block.getBoundingClientRect().bottom > edge + 2) {anchor = block; break}
            }
        }
        state.witness=rows[0];
        state.saved = {id:identity(el), bottom, row:row.dataset.turnKey, anchor,
            offset:anchor.getBoundingClientRect().top-edge, rowOffset:row.getBoundingClientRect().top-edge,
            top:el.scrollTop, extent:el.scrollHeight, width:state.width};
    }
    function release(state) {
        clearTimeout(state.sample);state.sample=0;
        for (const t of state.timers) clearTimeout(t);
        state.timers.length=0;
        state.hold=false;
    }
    function restore(el,state) {
        const mark=state.saved;
        if (!state.hold || !mark || !el.isConnected || !width(el) || !el.clientHeight) return;
        const current=identity(el);
        if (current!==mark.id) {
            // A full-width preview drops the composer before the transcript.
            // Wait for its ID to return before deciding whether the chat changed.
            if (mark.id.split('|')[1] && !current.split('|')[1]) return;
            release(state);
            state.saved=null;
            return;
        }
        const row=el.querySelector('[data-turn-key="'+CSS.escape(mark.row)+'"]');
        // A virtual list can temporarily unmount the old row. Only seek it
        // when a stable conversation ID or another retained turn matches.
        if (!row && !el.querySelector(turn)) return;
        if (!row && !mark.id.split('|')[1] && !state.witness?.isConnected) return;
        let target;
        if (mark.bottom) target=el.scrollHeight-el.clientHeight;
        else if (row) {
            const same=mark.anchor && row.contains(mark.anchor);
            const node=same ? mark.anchor : row;
            const delta=node.getBoundingClientRect().top-el.getBoundingClientRect().top-
                (same ? mark.offset : mark.rowOffset);
            target=el.scrollTop+delta/(el.currentCSSZoom || 1);
        } else {
            target=mark.width===el.clientWidth ? mark.top : mark.top*el.scrollHeight/mark.extent;
        }
        if (Math.abs(target-el.scrollTop)>1) el.scrollTo({top:target,behavior:'instant'});
    }
    function recoverPreview(el,state) {
        const mark=state.preview;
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
        for (const delay of [32,96,205,385,680,1050]) {
            state.timers.push(setTimeout(()=>{
                restore(el,state);
                if (delay===1050) {release(state);save(el,state)}
            },delay));
        }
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
    function attach(el) {
        if (panes.has(el)) return;
        const state={width:width(el),timers:[],hold:false};
        panes.set(el,state);
        resize.observe(el);
        state.styles=new MutationObserver(()=>measure(el));
        state.styles.observe(el,{attributes:true,attributeFilter:['style','class']});
        const prior=detached.get(identity(el));
        if (prior && el.querySelector('[data-turn-key="'+CSS.escape(prior.row)+'"]')) {
            clearTimeout(prior.expires);
            detached.delete(prior.id);
            state.saved=prior;
            transition(el,state);
        } else save(el,state);
    }
    function manual(e) {
        if (e.type==='keydown' && (!['PageUp','PageDown','Home','End','ArrowUp','ArrowDown',' '].includes(e.key) ||
                e.target.closest?.('input,textarea,[contenteditable=true]'))) return;
        for (const [el,state] of panes) {
            if (!el.contains(e.target) && !(e.type==='keydown' && e.target===document.body)) continue;
            state.preview=null;
            release(state);
            state.saved=null;
            sample(el,state);
        }
    }
    for (const name of ['wheel','touchstart','pointerdown','keydown']) on(document,name,manual);
    on(document,'scroll',e=>{
        const state=panes.get(e.target);
        if (!state) return;
        measure(e.target);
        sample(e.target,state);
    });
    on(document,'click',e=>{
        const target=e.target.closest?.('a,button,[role=link],[role=tab],[data-inline-mention-interactive]');
        if (!target) return;
        for (const [el,state] of panes) {
            if (!state.width) continue;
            if (el.contains(target)) {
                release(state);
                save(el,state);
                if (state.saved && target.matches('a[href]:not([href^="#"]),[role=link],[data-inline-mention-interactive],[data-markdown-raw-link-label]')) {
                    state.preview={...state.saved,created:performance.now()};
                    transition(el,state);
                }
            } else if (target.matches('[role=tab]') || target.closest('[data-app-shell-panel-header]') ||
                       /^(close( tab| preview| panel)?|關閉|关闭)(?:$|\s|\()/i.test(target.getAttribute('aria-label')||'')) {
                if (!recoverPreview(el,state) && !state.hold) save(el,state);
                transition(el,state);
            }
        }
    });
    const changes=new MutationObserver(records=>{
        for (const [el,state] of panes) {
            if (el.isConnected) continue;
            if (state.saved && state.saved.id.split('|')[1]) {
                const mark={...state.saved,anchor:null};
                clearTimeout(detached.get(mark.id)?.expires);
                mark.expires=setTimeout(()=>detached.delete(mark.id),30000);
                detached.set(mark.id,mark);
            }
            release(state);
            state.styles.disconnect();
            resize.unobserve(el);
            panes.delete(el);
        }
        for (const r of records) {
            if (r.type==='attributes') {
                for (const [el,state] of panes) {
                    if (r.target===el || r.target.contains(el)) {
                        const current=identity(el);
                        if (state.saved && width(el) && state.saved.id!==current &&
                            (!state.saved.id.split('|')[1] || current.split('|')[1])) {
                            release(state);state.saved=null;state.preview=null;sample(el,state);
                        }
                        measure(el);
                    }
                }
                continue;
            }
            for (const node of r.addedNodes) {
                if (node.nodeType!==1) continue;
                if (node.matches(host)) attach(node);
                for (const el of node.querySelectorAll(host)) attach(el);
            }
            for (const [el,state] of panes) {
                if (!state.saved && !state.sample && el.contains(r.target)) sample(el,state);
            }
        }

    });
    changes.observe(document.body,{subtree:true,childList:true,attributes:true,
        attributeFilter:['inert','aria-hidden','hidden','data-conversation-id','data-tab-id']});
    for (const el of document.querySelectorAll(host)) attach(el);
    window[key]=()=>{listeners.abort();changes.disconnect();resize.disconnect();
        for (const state of panes.values()) {release(state);state.styles.disconnect()}
        for (const mark of detached.values()) clearTimeout(mark.expires);
        detached.clear();panes.clear();delete window[key]};
})();

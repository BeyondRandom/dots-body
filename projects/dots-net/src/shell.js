"use strict";
let state;
async function call(action){try{render(await window.dots.call('browser_session',{action}));}catch(e){document.querySelector('#status').textContent=e.message;}}
async function watch(tab_id,follow=false){try{render(await window.dots.watch(tab_id,follow));}catch(e){document.querySelector('#status').textContent=e.message;}}
function render(next){
 state=next;const viewed=state.tabs.find(t=>t.tab_id===state.viewer.tab_id);
 document.querySelector('#address').value=viewed?.url||'';
 document.querySelector('#control').textContent=state.manual?'▶ Resume Dot':'Ⅱ Pause Dot';
 const follow=document.querySelector('#follow');follow.textContent=state.viewer.follow_agent?'● Following Dot':'Follow Dot';follow.classList.toggle('following',state.viewer.follow_agent);
 document.querySelector('#status').textContent=viewed?.error||(viewed?.loading?'Loading…':`${viewed?.visual_buffer?.frame_count||0} buffered frames${viewed?.visual_buffer?.newest_age_ms>2000?' · capture delayed':''}`);
 const bar=document.querySelector('#dialogbar'),dialog=viewed?.dialog;bar.hidden=!dialog;if(dialog){document.querySelector('#dialogtype').textContent=dialog.type;document.querySelector('#dialogorigin').textContent=dialog.url||'';document.querySelector('#dialogmessage').textContent=dialog.message;}
 const tabs=document.querySelector('#tabs');tabs.replaceChildren();for(const tab of state.tabs){const b=document.createElement('button'),label=document.createElement('span');label.textContent=tab.title||'New tab';b.append(label);b.title=tab.url;b.className=tab.tab_id===state.viewer.tab_id?'active':'';b.setAttribute('aria-selected',String(tab.tab_id===state.viewer.tab_id));b.setAttribute('aria-label',`View ${tab.title||'New tab'}${tab.tab_id===state.active_tab_id?' · Dot is here':''}`);if(tab.tab_id===state.active_tab_id){const badge=document.createElement('em');badge.textContent='Dot';b.append(badge);}b.onclick=()=>watch(tab.tab_id);tabs.append(b);}
}
window.dots.onState(render);document.querySelector('#follow').onclick=()=>watch(null,true);document.querySelector('#control').onclick=()=>call(state?.manual?'resume':'pause');call('status');setInterval(()=>call('status'),2000);

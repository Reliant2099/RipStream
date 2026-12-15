'use strict';
const $=s=>document.querySelector(s), all=s=>Array.from(document.querySelectorAll(s));
const html=document.documentElement, pages=all('main article'), nav=all('nav a'), q=$('#query'), hits=$('#results'), dlg=$('#viewer'), pager=$('#pager'), chapters=$('#chapters');
const svg=id=>'<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><use href="#i-'+id+'"/></svg>';
const searchIndex=pages.map(p=>({p, label:p.dataset.name, h:p.querySelector('h1').textContent,
   alias:p.dataset.search, lines:[...p.querySelectorAll('p,h2,h3,li,summary,tr,figcaption,code')].map(n=>n.textContent.replace(/\s+/g,' ').trim()).filter(Boolean)}));
nav.forEach((n,i)=>{const a=n.cloneNode(true);a.querySelector('svg').remove();const num=document.createElement('b');num.textContent=String(i+1).padStart(2,'0');a.prepend(num);$('#indexlist').append(a);});
function drawer(show){
 document.body.classList.toggle('open',show);
 $('#menu').setAttribute('aria-expanded',String(show));
 $('#menu use').setAttribute('href',show?'#i-close':'#i-menu');
 if(show){const current=$('nav [aria-current]');current.focus({preventScroll:true});current.scrollIntoView({block:'nearest'});}
}
$('#menu').onclick=()=>drawer(!document.body.classList.contains('open'));
$('.cover').onclick=()=>drawer(false);
window.matchMedia('(max-width:925px)').addEventListener('change',()=>drawer(false));
let selected=-1;
function hide(clear=false){
 hits.hidden=true;q.setAttribute('aria-expanded','false');q.removeAttribute('aria-activedescendant');
 if(clear)q.value='';
 selected=-1;
}
function navigate(focus=true){
 const selectedPage=pages.find(p=>p.id===location.hash.slice(1))||pages[0];
 const i=pages.indexOf(selectedPage);
 pages.forEach(p=>p.classList.toggle('shown',p===selectedPage));
 nav.forEach((a,j)=> j===i?a.setAttribute('aria-current','page'):a.removeAttribute('aria-current'));
 if(location.hash==='#content'){ $('#content').focus();return; }
 drawer(false);hide(true);
 document.title= (i? selectedPage.dataset.name+' · ':'')+'RipStream user manual';
 pager.innerHTML=(i>0?'<a href="#'+pages[i-1].id+'">'+svg('left')+'<span><small>Previous</small>'+nav[i-1].querySelector('span').innerHTML+'</span></a>':'')
 + (i+1<pages.length?'<a class="next" href="#'+pages[i+1].id+'"><span><small>Next</small>'+nav[i+1].querySelector('span').innerHTML+'</span>'+svg('right')+'</a>':'<a class="next" href="#start">Back to overview '+svg('right')+'</a>');
 if(focus)selectedPage.querySelector('h1').focus({preventScroll:true});
 window.scrollTo(0,0);
 if(chapters.clientWidth){
    const r=nav[i].getBoundingClientRect(), box=chapters.getBoundingClientRect();
    if(r.top<box.top||r.bottom>box.bottom)chapters.scrollTop+=r.top-box.top-60;
 }
}
window.addEventListener('hashchange',()=>navigate());
document.addEventListener('click',e=>{
 const a=e.target.closest('a[href^="#"]');
 if(a&&a.hash==='#content'){e.preventDefault();$('#content').focus();return;}
 if(a&&a.hash===location.hash){e.preventDefault();navigate();}
 if(!e.target.closest('.search'))hide();
});
function rank(){
 const terms=q.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
 if(!terms.length){hide();return;}
 const score=text=>terms.reduce((n,k)=>n+(text.toLowerCase().includes(k)?1:0),0);
 const matches=[];
 for(const part of searchIndex){
   const {p,label,h,alias,lines}=part;
   if(score([label,h,alias,...lines].join(' '))!==terms.length)continue;
   let best=0, line=lines[0];
   for(const s of lines){const n=score(s);if(n>best){best=n;line=s;}}
   // Prefer a copied message over chapters that happen to contain the same words.
   const exact=terms.length>1 && lines.some(s=>s.toLowerCase().includes(terms.join(' ')));
   const value=score(label)*8+score(h)*4+score(alias)*4+best*3+(exact?terms.length*8:0);
   matches.push({p,label,h,line,value});
 }
 matches.sort((a,b)=>b.value-a.value);
 hits.replaceChildren();selected=-1;
 const count=document.createElement('p');count.className='cnt';
 count.textContent=matches.length?matches.length+(matches.length===1?' chapter':' chapters'):'No match. Try “MP3”, “playlist” or “sign in”.';
 hits.append(count);
 for(const {p,label,h,line} of matches){
   const link=document.createElement('a');link.href='#'+p.id;link.id='hit-'+p.id;link.setAttribute('role','option');link.tabIndex=-1;
   const title=document.createElement('b');title.textContent=label;
   const detail=document.createElement('small');
   const pos=Math.max(0,line.toLowerCase().indexOf(terms[0])-28);
   detail.textContent=(pos?'…':'')+line.slice(pos,pos+110)+(line.length>pos+110?'…':'');
   link.append(title,detail);
   link.addEventListener('click',()=>{
     let top=0,answer=null;
     for(const d of p.querySelectorAll('details')){const n=score(d.textContent);if(n>top){top=n;answer=d;}}
     if(answer){answer.open=true;setTimeout(()=>answer.scrollIntoView({block:'center'}),60);}
     hide(true);
   });
   hits.append(link);
 }
 hits.hidden=false;hits.scrollTop=0;q.setAttribute('aria-expanded','true');q.removeAttribute('aria-activedescendant');
}
q.onfocus=()=>{drawer(false);rank();};q.oninput=rank;
q.onkeydown=e=>{
 const options=all('#results a');
 if(e.key==='Tab'){hide();return;}
 if(hits.hidden||!options.length)return;
 if(e.key==='ArrowDown'||e.key==='ArrowUp'){
   e.preventDefault();selected=selected<0?(e.key==='ArrowDown'?0:options.length-1):(selected+(e.key==='ArrowDown'?1:-1)+options.length)%options.length;
   options.forEach((a,j)=>{a.classList.toggle('active',selected===j);a.setAttribute('aria-selected',String(selected===j));});
   q.setAttribute('aria-activedescendant',options[selected].id);options[selected].scrollIntoView({block:'nearest'});
 }
 if(e.key==='Enter'){e.preventDefault();options[Math.max(selected,0)].click();}
};
document.addEventListener('keydown',e=>{
 if(dlg.open)return;
 if((e.key==='/'&&e.target!==q)||((e.metaKey||e.ctrlKey)&&e.key.toLowerCase()==='k')){e.preventDefault();q.focus();q.select();}
 if(e.key==='Escape'){if(document.body.classList.contains('open'))$('#menu').focus();drawer(false);hide(true);q.blur();}
});
$('#theme').onclick=()=>{
 const day=html.dataset.theme!=='day';
 html.dataset.theme=day?'day':'night';
 const btn=$('#theme');
 btn.title=day?'Use dark theme':'Use light theme';btn.setAttribute('aria-label',btn.title);btn.querySelector('use').setAttribute('href',day?'#i-moon':'#i-sun');
};
const big=dlg.querySelector('img');
for(const b of all('.shot'))b.onclick=()=>{
 const pic=b.querySelector('img');big.src=pic.src;big.alt=pic.alt;$('#caption').textContent=pic.alt;
 big.classList.remove('big');dlg.showModal();dlg.scrollTo(0,0);
};
big.onclick=()=>big.classList.toggle('big');
$('#dismiss').onclick=()=>dlg.close();dlg.onclick=e=>{if(e.target===dlg)dlg.close();};
for(const block of all('pre')){
 const bar=document.createElement('div');bar.className='codehead';bar.textContent=block.dataset.label||'Terminal';
 const copy=document.createElement('button');copy.type='button';copy.className='copy';copy.innerHTML=svg('copy')+'Copy';
 copy.onclick=async()=>{
  try {await navigator.clipboard.writeText(block.textContent);copy.innerHTML=svg('check')+'Copied';}
  catch{
   const range=document.createRange();range.selectNodeContents(block);
   window.getSelection().removeAllRanges();window.getSelection().addRange(range);
   copy.textContent='Text selected · use Copy';
  }
  setTimeout(()=>copy.innerHTML=svg('copy')+'Copy',2200);
 };
 bar.append(copy);block.before(bar);
}
let closed=[];
window.addEventListener('beforeprint',()=>{if(dlg.open)dlg.close();hide();drawer(false);closed=all('details:not([open])');closed.forEach(d=>d.open=true);});
window.addEventListener('afterprint',()=>{closed.forEach(d=>d.open=false);});
$('#print').onclick=()=>window.print();
html.classList.add('js');document.body.classList.add('ready');navigate(false);


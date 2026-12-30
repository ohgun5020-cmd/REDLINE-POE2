const $=id=>document.getElementById(id),DB=JSON.parse($('db').textContent),logic=builder(DB);
const newEl=(tag,text,cls='')=>{let el=document.createElement(tag);el.textContent=text;if(cls)el.className=cls;return el};
const line=(to,t,c='',tag='p')=>to.append(newEl(tag,t,c));
const elements=ids=>ids.map($);
$('asof').textContent=DB.stamp+' 한국 시각';
$('license').textContent=DB.license;
const tabs=[...document.querySelectorAll('[data-view]')];
function view(key) {
 for(const b of tabs) {
  const active=b.dataset.view===key;$(b.dataset.view).hidden=!active;b.setAttribute('aria-pressed',String(active));
 }
}
tabs.forEach(b=>b.onclick=()=>view(b.dataset.view));
const labels={currency:'화폐 교환',unique:'고유',base:'일반 장비'};
let parsed=null,selection=null;
function renderPrice(){
 const card=$('quote'),note=$('limitations');
 card.replaceChildren();note.textContent='';$('info').classList.remove('topTier');
 $('fields').hidden=true;$('amounts').hidden=true;
 const v=selection?.v;
 if(!v){
   const hasRows=parsed?.rows.length;
   line(card,hasRows?'같은 이름의 종류를 확인하세요':$('item').value.trim()?'일치하는 품목을 찾지 못했어요':'아이템을 검색해 보세요','','h2');
   line(card,hasRows?'목록에서 옵션과 장비 종류가 맞는 항목을 고르세요. 종류에 따라 가격이 달라요.':'화폐와 고유템은 참고가를, 일반 장비는 REDLINE 보관 조건을 확인할 수 있어요.','muted');
   if(!hasRows&&$('item').value.trim())note.textContent='이름과 띄어쓰기를 확인하거나 짧은 단어로 찾아보세요. 타락 여부나 베이스가 다른 고유템의 가격은 섞지 않아요.';
   return;
 }
 line(card,v.kr+(v.baseKR?' · '+v.baseKR:'')+(v.corrupt?' · 타락':''),'','h2');
 line(card,v.en+(v.base?' · '+v.base:''),'muted','span');
 if(parsed.isRare||parsed.flags.unidentified) {
  line(card,'옵션 확인 필요','badge gold','div');
  line(card,'거래소에서 직접 비교','price','h3');
  line(card,parsed.flags.unidentified?'미확인 상태예요. 감정 여부와 등급을 맞춰 보세요.':'희귀·마법 장비는 같은 베이스라도 속성이 다르면 가격이 크게 달라요.');
  note.textContent='제작용 일반 장비 판정은 적용하지 않았어요. 같은 종류와 아이템 레벨, 주요 옵션을 맞추세요.';
  return;
 }
 if(v.kind==='base') {
   $('fields').hidden=false;
   const out=logic.evaluate(v,$('ilvl').value,$('sockets').value,$('quality').value,$('blocked').checked);
   const best=out.matched,possible=out.possible;
   const text=out.invalid?'입력값 확인':out.blocked?'타락·복제 제외':best?'REDLINE '+best.grade:out.missing.length?'조건 미확인':'일반 장비';
   line(card,text,'badge '+(best?.grade==='SSS'?'great':best?'good':'normal'),'div');
   if(best?.grade==='SSS')$('info').classList.add('topTier');
   line(card,out.invalid?'레벨·홈·품질 확인':out.blocked?'별도 시세 확인':best?best.reason:out.missing.length?'보관 후 확인':'선정 조건 미충족','price','h3');
   if(out.invalid)line(card,'아이템 레벨 1~100, 홈 수 0~6, 품질 0~40%의 정수로 입력하세요.');
   else if(out.blocked)line(card,'타락했거나 복제된 장비는 일반 제작 후보에서 제외해요.');
   else {
     if(out.missing.length)line(card,'확인할 항목　'+out.missing.join(' · '),'gold');
     if(possible) {
        const t=[possible.level?'아이템 레벨 '+possible.level+' 이상':'',possible.sockets?possible.sockets+'홈 이상':'',possible.quality?'품질 '+possible.quality+'% 이상':''].filter(Boolean);
        if(t.length)line(card,(best===possible?'해당 조건':'우선 조건')+'　'+t.join(' · '));
     }
   }
   note.textContent=(v.unlisted?'거래소 미등록 베이스예요. ':'')+'등급은 흰템 보관 조건이에요. 실제 가격은 거래소에서 같은 홈 수, 품질, 아이템 레벨로 확인하세요.';
   return;
 }
 const coins=v.kind==='currency';
 $('amounts').hidden=!coins;
 const count=coins?safeNumber($('count').value,1,50000):1;
 if(count==null){line(card,'수량은 1~50,000 사이의 정수로 입력하세요.','gold');return}
 const per=v.en==='Exalted Orb'?1:v.div*DB.rate,amount=per*count;
 let tier=levelOf(amount);
 if(!tier){line(card,'시세 자료 확인 필요','gold');return}
 if(tier[0]==='great')$('info').classList.add('topTier');
 line(card,tier[1]+' · '+(coins?'화폐거래용':tier[0]==='great'?'거래소용':tier[0]==='good'?'창고용':'옵션 확인'),'badge '+tier[0],'div');
 line(card,'약 '+formatEx(amount),'price','h3');
 if(coins)line(card,format(count)+'개 합계 · 개당 '+format(per)+' 엑잘');
 line(card,'약 '+format(amount/DB.rate)+' 신성'+(coins&&per<1?'   /   1 엑잘 ≈ '+format(1/per)+'개':''),'muted');
 if(v.en==='Regal Orb'||v.en==='Exalted Orb')line(card,'제왕은 제왕의 오브, 엑잘은 엑잘티드 오브예요.','gold');
 note.textContent=(v.thin?'거래 자료가 적어요. ':'')+(coins?'파일에 담긴 화폐 교환 참고가예요. 거래 전 게임에서 현재 교환 비율을 확인하세요.':'저장된 고유템 참고가예요. 실제 최저가와 다를 수 있어요. 거래소에서 같은 베이스와 옵션 수치를 비교하세요.');
}
function refresh(input) {
 parsed=logic.lookup(input);
 selection=parsed.auto?parsed.rows[0]:null;
 $('count').value=parsed.qty;$('ilvl').value=parsed.level;$('quality').value=parsed.quality;$('sockets').value=parsed.holes;
 $('blocked').checked=parsed.flags.corrupt||parsed.flags.mirrored;
 const matches=$('matches');matches.replaceChildren();
 if(!selection) for(const r of parsed.rows) {
   const v=r.v;
   const b=newEl('button',v.kr+(v.baseKR?' · '+v.baseKR:'')+(v.corrupt?' · 타락':''),'pick');
   b.append(newEl('small',(parsed.isRare?'베이스':labels[v.kind])+' · '+v.en+(v.base?' · '+v.base:'')));
   b.setAttribute('aria-pressed','false');
   b.onclick=()=>{selection=r;for(const a of matches.children)a.setAttribute('aria-pressed',String(a===b));renderPrice()};
   matches.append(b);
 }
 renderPrice();
}
$('item').oninput=()=>refresh($('item').value);
$('clear').onclick=()=>{$('item').value='';refresh('');$('item').focus()};
for(const b of $('examples').children)b.onclick=()=>{$('item').value=b.textContent;refresh(b.textContent)};
for(const el of elements(['count','ilvl','sockets','quality','blocked']))el.oninput=renderPrice;
for(const delta of [-1,1])$(delta===1?'plus':'minus').onclick=()=>{$('count').value=Math.min(50000,Math.max(1,(safeNumber($('count').value,1,50000)||1)+delta));renderPrice()};
let pages=[],chosen=0;
function showPage(n,nav=false){
 chosen=n;
 const dest=$('page');dest.replaceChildren();
 if(!pages[n]){line(dest,'검색 결과가 없어요. 다른 지역명이나 퀘스트 키워드를 입력하세요.');return}
 const p=pages[n].v;
 [...$('results').children].forEach((b,i)=>b.setAttribute('aria-pressed',String(n===i)));
 if(nav)$('results').children[n].scrollIntoView({block:'nearest'});
 line(dest,p.act+'장 · '+p.kr+'  /  '+p.en,'eyebrow');
 line(dest,p.goal,'','h2');line(dest,p.quest,'good');
 const steps=newEl('ol','');
 for(const t of p.route.split(/(?<=[.!?])\s+/))if(t)line(steps,t,'','li');
 dest.append(steps);
 const box=newEl('div','','tip');line(box,p.tag,'','h3');line(box,p.tip);dest.append(box);
 const a=newEl('div','','actions');
 const prev=newEl('button','← 이전'), next=newEl('button','다음 →');
 prev.disabled=chosen===0;next.disabled=chosen===pages.length-1;
 prev.onclick=()=>showPage(chosen-1,true);next.onclick=()=>showPage(chosen+1,true);
 a.append(prev,newEl('small',(n+1)+' / '+pages.length),next);dest.append(a);
}
function searchPages(){
 pages=logic.findPages($('area').value,$('act').value);
 const results=$('results');results.replaceChildren();
 $('found').textContent=pages.length+'단계';
 pages.forEach((r,i)=>{
   const v=r.v;
   const b=newEl('button',v.act+'장 · '+v.kr+'　'+v.quest,'pick');
   b.append(newEl('small',v.goal));b.onclick=()=>showPage(i);results.append(b);
 });results.scrollTop=0;showPage(0);
}
$('area').oninput=searchPages;$('act').onchange=()=>{if(!logic.findPages($('area').value,$('act').value).length)$('area').value='';searchPages()};
for(const b of $('location').children)b.onclick=()=>{$('act').value='';$('area').value=b.textContent;searchPages()};
$('item').value='제왕 12개';refresh($('item').value);$('area').value='발굴터';searchPages();
for(const field of elements(['item','area']))field.onfocus=()=>field.select();
window.addEventListener('pagehide',()=>{$('item').value='';$('area').value='';});
window.addEventListener('pageshow',e=>{if(e.persisted){refresh('');searchPages()}});

function updateOffers(){
 const summary=logic.compare($('buylist').value,$('directlist').value);
 $('buymin').textContent=summary.instant===null?'—':formatEx(summary.instant);
 $('bothmin').textContent=summary.both===null?'—':formatEx(summary.both);
 $('compareNote').textContent=summary.invalid?'가격을 읽지 못한 '+summary.invalid+'줄을 제외했어요. 예) 2엑잘, 1신성':'입력한 매물만 비교해요. 다른 장비를 볼 때 가격을 비워 주세요.';
}
$('buylist').oninput=$('directlist').oninput=updateOffers;
$('clearoffers').onclick=()=>{$('buylist').value='';$('directlist').value='';updateOffers()};
updateOffers();

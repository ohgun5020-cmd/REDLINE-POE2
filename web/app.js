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
let parsed=null,selection=null,mode='instant',rates=null,rateStamp='';
const links=createLatest(),imports=createLatest();
function fields(){
 const v=selection?.v,coin=v?.kind==='currency';
 return {
  level:coin?'':$('ilvl').value, holes:coin?'':$('sockets').value, quality:coin?'':$('quality').value,
  qty:coin?$('count').value:'1',...parsed.flags,
  blocked:v?.kind==='base'&&$('blocked').checked
 };
}
function errorForSelection(){
 const bad=elements(['ilvl','quality','count']).some(el=>el.validity.badInput);
 return parsed.error||(bad?'숫자를 확인하세요.':conditionError(fields(),selection?.v));
}
function purpose(kind,grade){
 if(kind==='currency')return '화폐거래용';
 if(grade==='great')return '거래소용';
 if(grade==='good')return '창고용';
 return kind==='unique'?'옵션 확인':'상점판매용';
}
function nameOf(v){return v.kr+(v.baseKR?' · '+v.baseKR:'')+(v.corrupt?' · 타락':'')}
function unitOf(v){
 if(v.en==='Exalted Orb')return 1;
 if(v.cat==='Currency'&&rates)return rates.get(v.en);
 return v.div*DB.rate;
}
function hasOffers(){return Boolean($('buylist').value.trim()||$('directlist').value.trim())}

function renderPrice(){
 const card=$('quote'),note=$('limitations');
 card.replaceChildren();note.textContent='';$('info').classList.remove('topTier');
 $('fields').hidden=true;$('amounts').hidden=true;
 const v=selection?.v;
 if(parsed.error){
   line(card,'조건을 확인하세요','gold','h2');
   line(card,parsed.error);
   note.textContent='검색창에서 조건을 고치면 다시 조회할 수 있어요.';
   return;
 }
 if(!v){
   const hasRows=parsed?.rows.length;
   line(card,hasRows?(parsed.uncertain?'아이템 인식 불확실':'장비 베이스를 선택하세요'):$('item').value.trim()?'일치하는 품목을 찾지 못했어요':'아이템을 검색해 보세요','','h2');
   line(card,hasRows?'목록에서 옵션과 장비 종류가 맞는 항목을 고르세요. 종류에 따라 가격이 달라요.':'화폐와 고유템은 참고가를, 일반 장비는 REDLINE 보관 조건을 확인할 수 있어요.','muted');
   if(!hasRows&&$('item').value.trim())note.textContent='이름과 띄어쓰기를 확인하거나 짧은 단어로 찾아보세요. 타락 여부나 베이스가 다른 고유템의 가격은 섞지 않아요.';
   return;
 }
 line(card,nameOf(v),'','h2');
 line(card,v.en+(v.base?' · '+v.base:''),'muted','span');
 const coins=v.kind==='currency';
 $('fields').hidden=coins;
 $('amounts').hidden=!coins;
 $('blocked').parentElement.hidden=v.kind!=='base'||parsed.flags.corrupt||parsed.flags.mirrored;
 const problem=errorForSelection();
 if(problem){
  line(card,'입력값 확인','gold badge','div');line(card,problem);
  return;
 }
 if(parsed.isRare||parsed.flags.unidentified||parsed.flags.mirrored) {
  line(card,'옵션 확인 필요','badge gold','div');
  line(card,'거래소에서 직접 비교','price','h3');
  line(card,parsed.flags.mirrored?'복제된 장비예요. 같은 조건의 매물을 직접 확인하세요.':parsed.flags.unidentified?'미확인 상태예요. 감정 여부와 등급을 맞춰 보세요.':'희귀·마법 장비는 같은 베이스라도 속성이 다르면 가격이 크게 달라요.');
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
 const count=coins?safeNumber($('count').value,1,50000):1;
 if(count==null){line(card,'수량은 1~50,000 사이의 정수로 입력하세요.','gold');return}
 const per=unitOf(v),amount=per*count;
 if(!coins&&hasOffers()){
   line(card,'직접 입력 · 매물 비교 중','good badge','div');
   note.textContent='아래에서 거래 방식별 최저가와 중앙값을 확인하세요.';
   return;
 }
 let tier=levelOf(amount);
 if(!tier){line(card,coins?'환율 미확인 · 화폐거래용':'시세 자료 확인 필요','gold');return}
 if(tier[0]==='great')$('info').classList.add('topTier');
 line(card,tier[1]+' · '+purpose(v.kind,tier[0]),'badge '+tier[0],'div');
 line(card,'약 '+formatEx(amount),'price','h3');
 const imported=rates&&v.cat==='Currency';
 line(card,imported?'선택한 환율 파일 기준':'내장 참고가 · '+DB.stamp+' KST','muted','small');
 if(coins)line(card,format(count)+'개 합계 · 개당 '+format(per)+' 엑잘');
 line(card,'약 '+format(amount/(imported?rates.get('Divine Orb'):DB.rate))+' 신성'+(coins&&per<1?'   /   1 엑잘 ≈ '+format(1/per)+'개':''),'muted');
 if(v.en==='Regal Orb'||v.en==='Exalted Orb')line(card,'제왕은 제왕의 오브, 엑잘은 엑잘티드 오브예요.','gold');
 note.textContent=(v.thin?'거래 자료가 적어요. ':'')+(coins?'거래 전 게임에서 현재 교환 비율을 확인하세요.':'저장된 고유템 참고가예요. 실제 최저가와 다를 수 있어요. 거래소에서 같은 베이스와 옵션 수치를 비교하세요.');
}
function refresh(input) {
 mode="instant";
 parsed=logic.lookup(input);
 selection=parsed.auto?parsed.rows[0]:null;
 restoreConditions();
 const matches=$('matches');matches.replaceChildren();
 if(!selection&&!parsed.error) for(const r of parsed.rows) {
   const v=r.v;
   const b=newEl('button',nameOf(v),'pick');
   b.append(newEl('small',(parsed.isRare?'베이스':labels[v.kind])+' · '+v.en+(v.base?' · '+v.base:'')));
   b.setAttribute('aria-pressed','false');
   b.onclick=()=>{if(selection===r)return;mode="instant";selection=r;restoreConditions();for(const a of matches.children)a.setAttribute('aria-pressed',String(a===b));contextChanged()};
   matches.append(b);
 }
 contextChanged();
}
$('item').oninput=()=>refresh($('item').value);
$('clear').onclick=()=>{$('item').value='';refresh('');$('item').focus()};
for(const b of $('examples').children)b.onclick=()=>{$('item').value=b.dataset.query||b.textContent;refresh($('item').value)};
for(const el of elements(['count','ilvl','sockets','quality','blocked']))el.oninput=contextChanged;
for(const delta of [-1,1])$(delta===1?'plus':'minus').onclick=()=>{$('count').value=Math.min(50000,Math.max(1,(safeNumber($('count').value,1,50000)||1)+delta));contextChanged()};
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
for(const b of $('location').children)b.onclick=()=>{$('act').value='';$('area').value=b.hasAttribute('data-all')?'':b.textContent;searchPages()};

for(const field of elements(['item','area']))field.onfocus=()=>field.select();




function restoreConditions(){
 $('count').value=parsed.qty;$('ilvl').value=parsed.level;$('quality').value=parsed.quality;$('sockets').value=parsed.holes;
 $('blocked').checked=parsed.flags.corrupt||parsed.flags.mirrored;
}
function renderComparison(id,summary,selected){
 const el=$(id+'Rows');
 $(id+'Sample').classList.toggle('selected',selected);
 el.replaceChildren();
 const lowest=newEl('strong',formatEx(summary.lowest),'minimum');
 lowest.id=id+'min';
 el.append(lowest);
 line(el,'유효 매물 '+summary.count+'건','muted','small');
 for(const [label,value] of [['2위',summary.next],['3위',summary.third],['중앙값',summary.median]]){
   const row=newEl('div','','row');
   row.append(newEl('span',label),newEl('b',formatEx(value)));
   el.append(row);
 }
 const warnings=[];
 if(summary.gap)warnings.push('가격 편차 주의');
 if(summary.insufficient)warnings.push('표본 부족');
 if(summary.unknown)warnings.push('환율 미확인 '+summary.unknown+'건');
 if(summary.invalid)warnings.push('잘못된 가격 '+summary.invalid+'건');
 if(warnings.length)line(el,warnings.join(' · '),'warning','div');
}
function updateOffers(){
 const exists=hasOffers();
 $('report').hidden=!exists;
 $('clearoffers').disabled=!exists;
 const comparison=logic.compare($('buylist').value,$('directlist').value,rates);
 const summary=comparison[mode],v=selection?.v;
 renderComparison('buy',comparison.instant,mode==='instant');
 renderComparison('both',comparison.both,mode==='both');
 const result=$('decision');
 result.replaceChildren();$('compareNote').textContent='';
 if(!exists||!v)return;
 const hold=summary.hold||parsed.isRare||parsed.flags.unidentified||parsed.flags.mirrored||fields().blocked;
 if(hold)line(result,'⚠ 시세 확인 필요 · 등급 보류','badge gold','div');
 else line(result,summary.grade[1]+' · '+purpose(v.kind,summary.grade[0]),'badge '+summary.grade[0],'div');
 const notes=[];
 if(summary.gap)notes.push('2위 가격이 최저가의 3배 이상이에요. 매물 조건과 중앙값을 함께 확인하세요.');
 if(summary.insufficient)notes.push('유효 매물이 3건 미만이에요. 같은 조건의 매물을 더 확인하세요.');
 if(!summary.count)notes.push('이 거래 방식에 비교 가능한 매물이 없어요.');
 if(summary.invalid)notes.push('한 줄에 0보다 큰 수와 화폐 이름을 적으세요.');
 if(summary.unknown)notes.push('환율을 확인하지 못한 가격은 계산에서 제외했어요.');
 if(hold&&!notes.length)notes.push('장비의 등급과 주요 옵션을 직접 확인하세요.');
 $('compareNote').textContent=notes.join(' ')||'입력한 가격 중 가장 낮은 값이에요. 중앙값은 비교용 참고가예요.';
}
function changeLink(){
 links.cancel();
 const v=selection?.v,offer=Boolean(v&&v.kind!=='currency'&&!errorForSelection());
 $('comparison').hidden=!offer;$('noComparison').hidden=offer;
 $('buylist').disabled=$('directlist').disabled=!offer;
 $('noComparison').textContent=v?.kind==='currency'?'화폐거래용 품목이에요. 장비를 검색하면 매물 가격을 비교할 수 있어요.':'장비와 검색 조건을 먼저 확인하세요.';
 $('instant').setAttribute('aria-pressed',String(mode==='instant'));
 $('both').setAttribute('aria-pressed',String(mode==='both'));
 const target=$('trade');target.removeAttribute('href');target.textContent='검색 조건 준비 중…';
 if(!offer)return;
 const spec=tradeSpec(v,fields(),mode);
 const fallBack=()=>{
   target.href=tradeHome(DB.league);target.textContent='카카오 거래소 열기 ↗';
   $('tradeNotice').textContent='조건을 자동으로 전달할 수 없어요. 거래소에서 베이스와 등급, 옵션을 직접 맞춰 주세요.';
 };
 if(!spec){fallBack();return}
 $('tradeNotice').textContent='같은 조건의 매물 가격을 아래에 한 줄씩 입력하세요. 직접 거래 칸에는 즉시 구매 매물을 제외해 주세요.';
 links.run(()=>tradeLink(DB.league,spec),url=>{
   if(!url){fallBack();return}
   target.href=url;target.textContent='카카오 거래소에서 '+(mode==='instant'?'즉시 구매':'직접 거래 포함')+' 검색 ↗';
   if(parsed.isRare)$('tradeNotice').textContent='같은 베이스와 등급으로 검색해요. 거래소에서 주요 옵션도 맞추세요.';
 },fallBack);
}
function contextChanged(){
 $('buylist').value=$('directlist').value='';
 renderPrice();changeLink();updateOffers();
}
function switchMode(next){
 if(next===mode)return;
 mode=next;changeLink();updateOffers();
}
for(const id of ['instant','both'])$(id).onclick=()=>switchMode(id);
$('buylist').oninput=$('directlist').oninput=()=>{renderPrice();updateOffers()};
$('clearoffers').onclick=()=>{$('buylist').value=$('directlist').value='';renderPrice();updateOffers()};
document.addEventListener('keydown',e=>{
 if(e.repeat||e.altKey||!e.ctrlKey||!e.shiftKey||!['ArrowLeft','ArrowRight'].includes(e.key))return;
 if(['INPUT','TEXTAREA','SELECT'].includes(e.target.tagName))return;
 const next=e.key==='ArrowRight';
 if(!$('guide').hidden&&pages.length){e.preventDefault();showPage(Math.min(pages.length-1,Math.max(0,chosen+(next?1:-1))),true)}
 else if(!$('market').hidden&&!$('comparison').hidden){e.preventDefault();switchMode(next?'both':'instant')}
});
function showRates(){
 $('rateSource').textContent=rates?'가져옴 · '+rateStamp:'내장 · '+DB.stamp;
 $('resetRates').hidden=!rates;
 for(const [name,id] of [['Divine Orb','divineRate'],['Chaos Orb','chaosRate']]){
   const v=DB.prices.find(p=>p.en===name);
   $(id).textContent=formatEx(unitOf(v));
 }
 $('comparisonSource').textContent=rates?'선택한 파일의 환율 적용':'내장 환율 적용';
}
$('rateDownload').href='https://poe.ninja/poe2/api/economy/exchange/current/overview?league='+encodeURIComponent(DB.league)+'&type=Currency';
$('rateFile').onchange=e=>{
 const file=e.target.files[0];e.target.value='';
 if(!file)return;
 imports.run(async()=>{
    if(file.size>2_000_000)throw Error('2MB 이하 JSON 파일을 선택하세요.');
    let data;
    try{data=JSON.parse(await file.text())}catch{throw Error('JSON 파일을 읽을 수 없어요.')}
    return readCurrencyFile(data,DB);
 },table=>{
    rates=table;rateStamp=new Date().toLocaleTimeString('ko-KR',{hour:'2-digit',minute:'2-digit'});
    $('rateFeedback').textContent=table.size+'개 화폐에 적용했어요. 표시된 시각은 파일을 연 시간이에요.';
    showRates();renderPrice();updateOffers();
 },err=>{$('rateFeedback').textContent=err.message+' 기존 환율을 유지해요.'});
};
$('resetRates').onclick=()=>{
 imports.cancel();rates=null;$('rateFeedback').textContent='내장 환율을 사용해요.';showRates();renderPrice();updateOffers();
};
function clearSession(){
 imports.cancel();links.cancel();rates=null;mode='instant';
 $('rateFeedback').textContent='';$('rateFile').value='';$('item').value='';$('area').value='';$('act').value='';
 $('results').replaceChildren();$('page').replaceChildren();pages=[];
 showRates();refresh('');
}
window.addEventListener('pagehide',clearSession);
window.addEventListener('pageshow',e=>{if(e.persisted){clearSession();searchPages()}});
$('item').value='전쟁광 활 82렙 3홈';$('area').value='발굴터';
showRates();refresh($('item').value);searchPages();

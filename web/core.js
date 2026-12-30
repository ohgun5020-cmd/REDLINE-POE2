'use strict';
const fold = value => String(value ?? '').normalize('NFKC').toLowerCase().replace(/[^\p{L}\p{N}]+/gu,'');
const safeNumber = (s,min,max) => /^\d+$/.test(String(s)) && +s>=min && +s<=max ? +s : null;
const format = x => x.toLocaleString('ko-KR',{maximumFractionDigits:Math.abs(x)<.1?6:2});
const formatEx = x => {
  if (!Number.isFinite(x) || x<=0) return '—';
  if (x<0.000001) return '0.000001 엑잘 미만';
  const t=[1,10].find(n=>x<n&&Math.round(x*100)/100>=n);
  return t?t+' 엑잘 미만':format(x)+' 엑잘';
};
const levelOf=x=>!Number.isFinite(x)||x<=0?null:x>=10?['great','★ 그레이트']:x>=1?['good','◆ 굿']:['normal','○ 노멀'];
const positive=x=>Number.isFinite(x)&&x>0;
const LIMITS = {
 level:[1,100,'아이템 레벨'], holes:[0,6,'홈 수'], quality:[0,40,'품질'], qty:[1,50000,'수량']
};
function conditionError(values,v){
 for(const [key,[min,max,label]] of Object.entries(LIMITS)){
  const val=values[key];
  if(val!=null&&val!==''&&safeNumber(val,min,max)===null)
    return label+'에 '+min+'~'+format(max)+' 사이의 정수를 입력하세요.';
 }
 if(v?.kind==='currency'&&[values.level,values.holes,values.quality].some(t=>t!=null&&t!=='')){
   return '교환 품목에는 장비 조건을 적용할 수 없어요. 이름과 수량만 입력하세요.';
 }
 // Only reject classes where ordinary equipment sockets cannot be applied.
 if(+values.holes>0 && /(?: Ring| Amulet| Charm| Flask| Jewel| Belt| Quiver)$/i.test(v?.base||v?.en||''))
   return '이 장비는 일반 장비 홈 검색을 지원하지 않아요. 홈 수를 비워 주세요.';
 return '';
}
function summarize(prices,invalid=0,unknown=0) {
 const sorted=prices.filter(positive).sort((a,b)=>a-b);
 invalid+=prices.length-sorted.length;
 const count=sorted.length,mid=Math.floor(count/2);
 const [lowest=null,next=null,third=null]=sorted;
 const median=count===0?null:count%2?sorted[mid]:(sorted[mid-1]+sorted[mid])/2;
 const gap=next!==null&&next>=lowest*3-Number.EPSILON*next*4;
 const insufficient=count===1||count===2;
 const hold=gap||insufficient||unknown>0||invalid>0||!count;
 return {count,lowest,next,third,median,gap,insufficient,invalid,unknown,hold,
   grade:hold?null:levelOf(lowest)};
}
function reportIssue(error) {
 const status=Number(error?.status);
 if(status===403)return '접근이 제한됐어요. 공식 사이트에서 이용 가능 여부를 확인하세요.';
 if(status===429)return '요청 한도에 도달했어요. 잠시 후 다시 시도하세요.';
 if(status>=500&&status<600)return '서버에 일시적인 문제가 있어요. 나중에 다시 확인하세요.';
 if(error?.name==='TimeoutError')return '응답이 지연돼 조회를 중단했어요.';
 if(error?.name==='AbortError')return '조회를 취소했어요.';
 return '연결에 실패했어요. 인터넷 연결과 사이트 상태를 확인하세요.';
}
function createLatest() {
 let revision=0;
 return {
   cancel(){revision++},
   async run(work,onValue,onError){
     const current=++revision;
     let result;
     try {result=await work()}catch(e){if(current===revision)onError(e);return}
     if(current===revision)onValue(result);
   }
 };
}
function tradeSpec(v,values,mode='instant') {
 if(!v||conditionError(values,v)||v.kind==='currency'||v.unlisted||values.blocked||values.unidentified) return null;
 const unique=v.kind==='unique';
 if(unique&&!v.base)return null;
 const rarity=unique?'unique':({희귀:'rare',rare:'rare',마법:'magic',magic:'magic'}[values.rarity]||'normal');
 const type={rarity:{option:rarity}},equipment={};
 if(values.level)type.ilvl={min:['rare','magic'].includes(rarity)?Math.max(1,+values.level-10):+values.level};
 if(+values.holes>0)equipment.total_augment_sockets={min:+values.holes};
 if(+values.quality>0)type.quality={min:+values.quality};
 const filters={
   misc_filters:{filters:{corrupted:{option:String(Boolean(v.corrupt||values.corrupt))},mirrored:{option:String(Boolean(values.mirrored))}}},
   type_filters:{filters:type}
 };
 if(Object.keys(equipment).length)filters.equipment_filters={filters:equipment};
 const query={status:{option:mode==='both'?'available':'securable'},type:unique?v.base:v.en,
   stats:[{type:'and',filters:[]}],filters};
 if(unique)query.name=v.en;
 return {query,sort:{price:'asc'}};
}
const tradeHome=league=>'https://poe2.kakaogames.com/trade2/search/poe2/'+encodeURIComponent(league);
async function tradeLink(league,spec) {
 if(!spec||typeof CompressionStream!=='function')return '';
 const stream=new Blob([JSON.stringify(spec.query)]).stream().pipeThrough(new CompressionStream('gzip'));
 const bytes=new Uint8Array(await new Response(stream).arrayBuffer());
 return tradeHome(league)+'/'+btoa(String.fromCharCode(...bytes)).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
}
function builder(db) {
 const aliases=new Map(Object.entries({엑잘:'exaltedorb',엑잘티드:'exaltedorb',엑자일:'exaltedorb',엑잘오브:'exaltedorb',제왕:'regalorb',리갈:'regalorb',신성:'divineorb',디바인:'divineorb',카오스:'chaosorb',소멸:'orbofannulment',바알:'vaalorb',연금:'orbofalchemy',진화:'orboftransmutation',div:'divineorb',ex:'exaltedorb',regal:'regalorb',chaos:'chaosorb',divine:'divineorb',exalted:'exaltedorb',exalt:'exaltedorb',aug:'orbofaugmentation',transmute:'orboftransmutation',c:'chaosorb',슬리버텅활:'slivertongue'}));
 const all=db.prices.filter(v=>v.kind!=='other').concat(db.bases);
 const items=all.map((v,i)=>({id:i,v,names:[fold(v.kr),fold(v.en)].filter(Boolean),base:[fold(v.baseKR),fold(v.base)].filter(Boolean)}));
 const index=new Map();
 for(const r of items) for(const n of new Set(r.names)) {
   for(const key of new Set([n,...r.base.map(b=>n+b)])){
     if(!index.has(key))index.set(key,[]);
     if(!index.get(key).includes(r))index.get(key).push(r);
   }
 }
 const nameKey=raw=>aliases.get(fold(raw))||fold(raw);
 const guides=db.guide.map((v,id)=>({id,v,area:[fold(v.kr),fold(v.en)],task:[v.quest,v.goal,...v.terms].map(fold),other:fold(v.route+' '+v.tip)}));
 function lookup(input){
  const s=String(input??'').normalize('NFKC').trim().slice(0,12000).replace(/\r\n?/g,'\n');
  const lines=s.split('\n').map(t=>t.trim()).filter(Boolean);
  const rar=fold(s.match(/^(?:희귀도|등급|아이템 등급|rarity)\s*:\s*(.+)$/im)?.[1]);
  const minfo=lines.length>1||rar!=='';
  const header=lines.slice(0,8).filter(t=>!/^(?:아이템 종류|아이템 유형|아이템 등급|아이템 클래스|등급|희귀도|item class|rarity)\s*:/i.test(t));
  const first=header.findIndex(t=>/^[-—]{4}|^(?:아이템\s*레벨|item level|품질|퀄리티|quality|홈|소켓|sockets|요구사항|요구 레벨|requirements|level|stack size)\s*:/i.test(t));
  const head=header.slice(0,first<0?3:first);
  let raw=head[0]||'';
  const flags={corrupt:/^(?:타락|corrupted)\s*$/im.test(s),mirrored:/^(?:복제됨|복제|mirrored)\s*$/im.test(s),
   unidentified:/^(?:미확인|unidentified)(?:\s+\(.+\))?\s*$/im.test(s),rarity:rar};
  const values={level:'',quality:'',holes:'',qty:''};
  let error='';
  function put(field,val){
   const [min,max,title]=LIMITS[field];
   if(safeNumber(val,min,max)===null)error ||= conditionError({[field]:val||'?'});
   else if(values[field]!==''&&+values[field]!==+val)error ||= title+' 조건이 서로 달라요. 하나만 입력하세요.';
   else values[field]=String(+val);
   return ' ';
  }
  for (const text of lines.slice(1)){
    let m;
    if((m=text.match(/^(?:아이템\s*레벨|item level|ilvl)\s*:?\s*(.*)$/i)))put('level',m[1].trim());
    if((m=text.match(/^(?:퀄리티|품질|quality)(?:\s*\([^)]+\))?\s*:\s*\+?([^%\s]*)(?:\s*%.*)?$/i)))put('quality',m[1]);
    if((m=text.match(/^(?:홈|룬 홈|소켓|sockets)\s*:\s*(.*)$/i))){
      const x=m[1].trim();
      put('holes',/^s+$/i.test(x)?x.length:/^[a-z](?:[ -]+[a-z])*$/i.test(x)?x.split(/[ -]+/).length:x);
    }
    if((m=text.match(/^(?:중첩\s*(?:개수|크기|수량)|stack size)\s*:?\s*([^/]+)\//i)))put('qty',m[1].trim().replace(/,/g,''));
  }
  if(!minfo&&!index.has(nameKey(raw))) {
   raw=raw.replace(/(?:아이템\s*레벨|item\s*level|\bilvl|\bi(?=\s*\d))\s*:?\s*([+-]?\d+(?:\.\d+)?)/gi,(_,n)=>put('level',n))
     .replace(/([+-]?\d+(?:\.\d+)?)\s*(레벨|렙|홈|소켓|sockets?\b|levels?\b|lvl\b)/gi,(_,n,key)=>put(/홈|소켓|socket/i.test(key)?'holes':'level',n))
     .replace(/(?:퀄리티|품질|quality)?\s*\+?(-?\d+(?:\.\d+)?)\s*%/gi,(_,n)=>put('quality',n)).trim();
   const tail=raw.match(/^(.*?)\s*(?:×|[xX])?\s*(-?\d{1,8})\s*개?$/);
   const front=raw.match(/^(-?\d{1,8})\s*(?:개|x|×)?\s*(.+)$/i);
   const title=tail?.[1]??front?.[2];
   if(title&&(index.get(nameKey(title))||[]).some(r=>r.v.kind==='currency')){
     raw=title;put('qty',tail?.[2]??front?.[1]);
   }
  }
  let query=nameKey(raw);
  const gem=s.match(/^(?:레벨|level)\s*:\s*(\d{1,2})\b/im)?.[1];
  if(gem&&/^(?:미가공|uncut)/i.test(query)){
    const key=/^uncut/.test(query)?query+'level'+gem:query+gem+'레벨';if(index.has(key))query=key;
  }
  let exact=index.get(query)||[],rows=[];
  const isRare=['희귀','rare','마법','magic'].includes(rar),isUnique=['고유','unique'].includes(rar);
  if(isRare) {
    const key=fold(head[1]||head[0]);
    exact=(index.get(key)||[]).filter(r=>r.v.kind==='base');
    if(!exact.length)rows=items.filter(r=>r.v.kind==='base'&&r.names.some(n=>n.length>=3&&key.includes(n))).sort((a,b)=>b.names[0].length-a.names[0].length).slice(0,4);
  } else if(isUnique)exact=exact.filter(r=>r.v.kind==='unique');
  else if(['normal','일반'].includes(rar))exact=exact.filter(r=>r.v.kind==='base');
  else if(['화폐','currency'].includes(rar))exact=exact.filter(r=>r.v.kind==='currency');
  if(exact.some(r=>r.v.kind==='unique')&&minfo) {
    const base=fold(head[1]);
    exact=exact.filter(r=>r.v.kind==='unique'&&r.v.corrupt===flags.corrupt&&(!base||r.base.includes(base)));
  }
  if(exact.length)rows=exact;
  if(!isRare&&!rows.length&&query.length>0){
    const variant=query.replace(/^slivertonge(?=$|zealotbow|runeforgedzealotbow|맹신자활|룬벼림맹신자활)/,'slivertongue');
    if(variant!==query)rows=index.get(variant)||[];
    else if(!minfo)rows=items.map(r=>[r,Math.max(...r.names.map(n=>n.startsWith(query)?4:n.includes(query)?2:0))])
      .filter(e=>e[1]>0).sort((a,b)=>b[1]-a[1]||a[0].v.kr.length-b[0].v.kr.length).map(x=>x[0]).slice(0,16);
    if(minfo)rows=rows.filter(r=>r.v.kind==='unique'&&r.v.corrupt===flags.corrupt&&(!head[1]||r.base.includes(fold(head[1]))));
  }
  if(exact.length===1)error ||= conditionError(values,exact[0].v);
  return {rows,auto:exact.length===1&&!error,query,...values,qty:values.qty||'1',flags,isRare,minfo,error,uncertain:!exact.length};
 }
 function evaluate(v,level,holes,quality,blocked) {
   const vals=[safeNumber(level,1,100),safeNumber(holes,0,6),safeNumber(quality,0,40)];
   const rules=(v.rules||[]).map(i=>db.rules[i]);
   const invalid=[level,holes,quality].some((a,i)=>a!==''&&a!=null&&vals[i]===null);
   if(blocked||invalid)return {invalid,blocked,missing:[]};
   const thresholds=r=>[r.level,r.sockets,r.quality];
   const eligible=rules.find(r=>thresholds(r).every((n,i)=>(vals[i]??0)>=n));
   const possible=rules.find(r=>thresholds(r).every((n,i)=>vals[i]==null||vals[i]>=n));
   const missing=possible?thresholds(possible).map((n,i)=>n>0&&vals[i]==null?['아이템 레벨','홈 수','품질'][i]:'').filter(Boolean):[];
   return {matched:eligible,possible:possible||rules[0],missing,invalid:false,blocked:false};
 }
 function findPages(text,act) {
   const key=fold(text);
   const eligible=guides.filter(r=>!act||r.v.act===Number(act));
   const exactZone=eligible.filter(r=>r.area.includes(key));
   if(exactZone.length)return exactZone;
   return eligible.map(r=>{
    const score=!key?1:r.area.includes(key)?10:r.area.some(n=>n.startsWith(key))?9:r.area.some(n=>n.includes(key))?8:r.task.includes(key)?7:r.task.some(t=>t.includes(key))?5:r.task.some(t=>t.length>=4&&key.includes(t))?3:r.other.includes(key)?1:0;
    return {r,score};
   }).filter(e=>e.score>0).sort((a,b)=>b.score-a.score||a.r.id-b.r.id).map(e=>e.r);
 }
 function compare(instant,direct,rateTable=null){
  function parseLines(s){
   const rows=[];
   let invalid=0,unknown=0;
   for(const line of String(s??'').split(/[\n;|]/).map(x=>x.trim()).filter(Boolean)){
    const m=line.match(/^(?:~(?:b\/o|price)\s+)?(\d{1,8}(?:\.\d{1,8})?)\s*([a-z가-힣][a-z가-힣 ’'-]{0,55}?)개?$/i);
    if(!m||+m[1]<=0){invalid++;continue}
    const cur=(index.get(nameKey(fold(m[2])==='확장'?'Orb of Augmentation':m[2]))||[]).find(a=>a.v.cat==='Currency')?.v;
    if(!cur){unknown++;continue}
    const unit=cur.en==='Exalted Orb'?1:rateTable?rateTable.get(cur.en):cur.div*db.rate;
    if(!positive(unit)){unknown++;continue}
    rows.push(+m[1]*unit);
   }
   return {rows,invalid,unknown};
  }
  const a=parseLines(instant),b=parseLines(direct);
  return {instant:summarize(a.rows,a.invalid,a.unknown),
          both:summarize(a.rows.concat(b.rows),a.invalid+b.invalid,a.unknown+b.unknown)};
 }
 return {lookup,evaluate,findPages,items,guides,compare};
}

// The offline edition accepts only named currencies in a user-selected poe.ninja export.
function readCurrencyFile(snapshot,db){
 const {core,lines,items}=snapshot??{};
 if(core?.primary!=='divine'||!positive(core.rates?.exalted)||!Array.isArray(lines)||!Array.isArray(items))
   throw new Error('poe.ninja 화폐 JSON 형식을 확인하세요.');
 const allowed=new Set(db.prices.filter(v=>v.cat==='Currency').map(v=>v.en));
 const names=new Map(items.filter(x=>x&&allowed.has(x.name)).map(x=>[x.id,x.name]));
 const table=new Map([['Exalted Orb',1],['Divine Orb',core.rates.exalted]]);
 for(const row of lines){
   const name=names.get(row?.id),value=row?.primaryValue;
   if(!name||['Exalted Orb','Divine Orb'].includes(name)||!positive(value)||!positive(value*core.rates.exalted))continue;
   if(table.has(name))throw new Error('중복된 환율이 있어요.');
   table.set(name,value*core.rates.exalted);
 }
 if(table.size<3)throw new Error('환율 자료가 부족해요.');
 return table;
}

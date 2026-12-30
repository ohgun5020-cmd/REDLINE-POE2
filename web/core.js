'use strict';
const fold = s=>String(s||'').normalize('NFKC').toLowerCase().replace(/[^\p{L}\p{N}]+/gu,'');
const safeNumber=(s,min,max)=>s!==''&&s!=null&&Number.isInteger(+s)&&+s>=min&&+s<=max?+s:null;
const format=x=>x.toLocaleString('ko-KR',{maximumFractionDigits:Math.abs(x)<.1?6:2});
const formatEx=x=>{
  const t=[1,10].find(n=>x<n&&Math.round(x*100)/100>=n);
  return t?t+' 엑잘 미만':format(x)+' 엑잘';
};
const levelOf=x=>!Number.isFinite(x)||x<=0?null:x>=10?['great','★ 그레이트']:x>=1?['good','◆ 굿']:['normal','○ 노멀'];
function builder(db) {
 const aliases=new Map(Object.entries({엑잘:'exaltedorb',엑잘티드:'exaltedorb',엑자일:'exaltedorb',엑잘오브:'exaltedorb',제왕:'regalorb',리갈:'regalorb',신성:'divineorb',디바인:'divineorb',카오스:'chaosorb',소멸:'orbofannulment',바알:'vaalorb',연금:'orbofalchemy',진화:'orboftransmutation',div:'divineorb',ex:'exaltedorb',regal:'regalorb',chaos:'chaosorb',divine:'divineorb',exalted:'exaltedorb',슬리버텅활:'slivertongue'}));
 const all=db.prices.filter(v=>v.kind!=='other').concat(db.bases);
 const items=all.map((v,i)=>({id:i,v,names:[fold(v.kr),fold(v.en)],base:[fold(v.baseKR),fold(v.base)].filter(Boolean)}));
 const index=new Map();
 for(const r of items) for(const n of new Set(r.names)) {
   if(!n)continue;
   if(!index.has(n))index.set(n,[]);
   index.get(n).push(r);
 }
 const guides=db.guide.map((v,id)=>({id,v,area:[fold(v.kr),fold(v.en)],task:[v.quest,v.goal,...v.terms].map(fold),other:fold(v.route+' '+v.tip)}));
 function lookup(input){
  const s=String(input||'').normalize('NFKC').trim().slice(0,12000);
  const lines=s.split(/\r?\n/).map(t=>t.trim()).filter(Boolean);
  const rar=fold(s.match(/^(?:희귀도|등급|아이템 등급|rarity)\s*[:：]\s*(.+)$/im)?.[1]);
  const minfo=lines.length>1||rar!=='';
  const header=lines.slice(0,7).filter(t=>!/^(?:아이템 종류|아이템 유형|아이템 등급|아이템 클래스|등급|희귀도|item class|rarity)\s*[:：]/i.test(t));
  let first=header.findIndex(t=>/^[-—]{4}/.test(t));
  const head=header.slice(0,first<0?3:first);
  let raw=(head[0]||'').trim();
  const flags={corrupt:/^(?:타락|corrupted)\s*$/im.test(s),mirrored:/^(?:복제됨|복제|mirrored)\s*$/im.test(s),
    unidentified:/^(?:미확인|unidentified)(?:\s+\(.+\))?\s*$/im.test(s),rarity:rar};
  let level=s.match(/^(?:아이템\s*레벨|item level)\s*[:：]?\s*(\d{1,3})\b/im)?.[1]||'';
  let quality=s.match(/^(?:퀄리티|품질|quality)\s*[:：]?\s*[+]?(\d{1,2})\s*%/im)?.[1]||'';
  let holes=s.match(/^(?:홈|룬 홈|소켓|sockets)\s*[:：]\s*(.+)$/im)?.[1]?.trim()||'';
  if(/^[Ss]{1,6}$/.test(holes))holes=String(holes.length);
  else if(/^[A-Za-z](?:[ -]+[A-Za-z]){0,5}$/.test(holes))holes=String(holes.split(/[ -]+/).length);
  if(!/^[0-6]$/.test(holes))holes='';
  let qty=s.match(/^(?:중첩\s*(?:개수|크기|수량)|stack size)\s*[:：]?\s*([\d,]+)\s*\//im)?.[1]?.replace(/,/g,'')||'';
  if(!minfo) {
    for(let j=0;j<3;j++){
     const m=raw.match(/\s+(?:(?:i(?:lvl)?|아이템\s*레벨)\s*(\d{1,3})|(\d{1,3})\s*(렙|레벨|홈|소켓|%))$/i);
     if(!m)break;
     if(['홈','소켓'].includes(m[3]))holes=m[2];else if(m[3]==='%')quality=m[2];else level=m[1]||m[2];
     raw=raw.slice(0,m.index).trim();
    }
    const stack=raw.match(/^(.*?)\s*(?:×|[xX]\s*)?(\d{1,5})\s*개?$/)||raw.match(/^(\d{1,5})\s*(?:개|x|×)?\s*(.+)$/i);
    if(stack){
      const title=/^\d+$/.test(stack[1])?stack[2]:stack[1];
      const count=title===stack[1]?stack[2]:stack[1];
      if((index.get(aliases.get(fold(title))||fold(title))||[]).some(r=>r.v.kind==='currency')){raw=title;qty=count}
    }
  }
  let query=aliases.get(fold(raw))||fold(raw);
  const gem=s.match(/^(?:레벨|level)\s*[:：]\s*(\d{1,2})\b/im)?.[1];
  if(gem && /^(?:미가공|uncut)/i.test(query)){
   const key=/^uncut/.test(query)?query+'level'+gem:query+gem+'레벨';if(index.has(key))query=key;
  }
  let exact=index.get(query)||[];
  const isRare=['희귀','rare','마법','magic'].includes(rar),isUnique=['고유','unique'].includes(rar);
  if(isRare) {
    const key=fold(head[1]||head[0]);
    exact=(index.get(key)||[]).filter(r=>r.v.kind==='base');
    if(!exact.length)exact=items.filter(r=>r.v.kind==='base'&&r.names.some(n=>n.length>=3&&key.endsWith(n))).sort((a,b)=>b.names[0].length-a.names[0].length).slice(0,4);
  } else if(isUnique)exact=exact.filter(r=>r.v.kind==='unique');
  else if(['normal','일반'].includes(rar))exact=exact.filter(r=>r.v.kind==='base');
  if(exact.some(r=>r.v.kind==='unique') && minfo) {
    const base=fold(head[1]);
    exact=exact.filter(r=>r.v.kind==='unique'&&r.v.corrupt===flags.corrupt&&(!base||r.base.includes(base)));
  }
  let rows=exact;
  if(!minfo&&!exact.length&&query.length>=1){
    rows=items.map(r=>[r,Math.max(...r.names.map(n=>n.startsWith(query)?4:n.includes(query)?2:0),r.base.some(b=>r.names.some(n=>n+b===query))?8:0)])
      .filter(e=>e[1]>0).sort((a,b)=>b[1]-a[1]||a[0].v.kr.length-b[0].v.kr.length).map(x=>x[0]).slice(0,16);
  }
  return {rows,auto:exact.length===1||(!minfo&&rows.length===1&&rows[0].base.some(b=>rows[0].names.some(n=>n+b===query))),query,qty:qty||'1',level,quality,holes,flags,isRare,minfo};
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
 function compare(instant,direct){
  let invalid=0;
  function parseLines(s){
   const rows=[];
   for(const line of s.split(/[\n;|]/).map(x=>x.trim()).filter(Boolean)){
    const m=line.match(/^(?:~(?:b\/o|price)\s+)?([0-9]{1,8}(?:\.\d{1,6})?)\s*([a-z가-힣][a-z가-힣 ]{0,55}?)개?$/i);
    const query=m?fold(m[2]):'';
    const cur=(index.get(aliases.get(query)||query)||[]).find(a=>a.v.cat==='Currency')?.v;
    if(!cur||+m[1]<=0){invalid++;continue}
    const unit=cur.en==='Exalted Orb'?1:cur.en==='Divine Orb'?db.rate:cur.div*db.rate;
    rows.push(+m[1]*unit);
   }
   return rows;
  }
  const a=parseLines(instant),b=parseLines(direct);
  return {instant:a.length?Math.min(...a):null,both:a.length+b.length?Math.min(...a,...b):null,invalid};
 }
 return {lookup,evaluate,findPages,items,guides,compare};
}

const {test}=require('node:test');
const assert=require('node:assert/strict');
const {logic,db,conditionError,levelOf,formatEx,summarize,createLatest,reportIssue,tradeSpec,tradeLink}=require('./engine.cjs');
const {gunzipSync}=require('node:zlib');

test('instant and all listings remain independently comparable',()=>{
 const r=logic.compare('15엑잘\n10엑잘\n12엑잘','1엑잘');
 assert.deepEqual([r.instant.lowest,r.both.lowest,r.instant.lowest],[10,1,10]);
 assert.deepEqual([r.instant.next,r.instant.third,r.instant.median],[12,15,12]);
 assert.deepEqual([r.both.count,r.both.median,r.both.gap,r.both.grade],[4,11,true,null]);
 assert.equal(r.instant.grade[0],'great');
});
test('grades are calculated before formatting',()=>{
 for(const [n,t] of [[0.99,'normal'],[1,'good'],[9.99,'good'],[10,'great']])assert.equal(levelOf(n)[0],t);
 for(const n of [0,-1,NaN,Infinity])assert.equal(levelOf(n),null);
 assert.equal(formatEx(.9999),'1 엑잘 미만');
 assert.equal(formatEx(9.999),'10 엑잘 미만');
});
test('outliers preserve true lowest, hold grade, and keep valid duplicates',()=>{
 for (const values of [[1,205],[1,205,9000],[.1,.3,1],[10,3,1]]) {
   const r=summarize(values);
   assert.ok(r.gap);assert.equal(r.grade,null);assert.equal(r.lowest,Math.min(...values));
 }
 const r=summarize([10,10,13,12]);assert.deepEqual([r.count,r.next,r.third,r.median,r.gap],[4,10,12,11,false]);
 assert.equal(summarize([1,2.9999,5]).gap,false);
});
test('no data, sparse data, unknown rates, and malformed inputs fail closed',()=>{
 assert.equal(summarize([]).lowest,null);
 for(const n of [1,2])assert.ok(summarize(Array(n).fill(3)).insufficient);
 const r=logic.compare('1엑잘;2엑잘;2엑잘','-1엑잘;0엑잘;1없는화폐;1신성',new Map());
 assert.equal(r.both.count,3);assert.equal(r.both.unknown,2);assert.equal(r.both.invalid,2);
 assert.equal(r.both.grade,null);assert.ok(r.instant.grade);
 assert.equal(logic.compare('1 divine\n~b/o 3 chaos','',new Map([['Divine Orb',20],['Chaos Orb',4]])).instant.lowest,12);
});
const queries=[
 ['전쟁광 활'],['3홈 전쟁광 활','','3'],['전쟁광 활 3홈','','3'],['82렙 전쟁광 활','82'],
 ['82레벨 전쟁광 활','82'],['82렙 3홈 전쟁광 활','82','3'],['전쟁광 활 82렙 3홈','82','3'],
 ['전쟁광활'],['전쟁광활 3홈','','3'],['Warmonger Bow'],['Warmonger Bow 3 sockets','','3'],
 ['ilvl 82 Warmonger Bow','82'],['3홈   Warmonger  Bow  ilvl 82 품질 +20%','82','3','20'],
 ['82레벨3홈전쟁광활','82','3']
];
for(const [text,level='',holes='',quality=''] of queries)test(text,()=>{
 const r=logic.lookup(text);assert.ok(r.auto);assert.equal(r.rows[0].v.en,'Warmonger Bow');
 assert.deepEqual([r.level,r.holes,r.quality],[level,holes,quality]);
});
test('Korean/English clipboard, stack, required level, gem level',()=>{
 for(const text of ['아이템 등급: 일반\n전쟁광 활\n--------\n요구사항:\n레벨: 55\n아이템 레벨: 82\n룬 홈: S S S\n품질: +20%',
 'Rarity: Normal\nWarmonger Bow\n--------\nRequirements:\nLevel: 55\nItem Level: 82\nSockets: S-S-S\nQuality: +20%']){
  const r=logic.lookup(text);assert.ok(r.auto);assert.deepEqual([r.level,r.holes,r.quality],['82','3','20']);
 }
 assert.equal(logic.lookup('전쟁광 활\n요구 레벨: 82').level,'');
 assert.equal(logic.lookup('Rarity: Currency\nExalted Orb\n--------\nStack Size: 12/20').qty,'12');
 assert.equal(logic.lookup('미가공 보조 젬\n레벨: 1').rows[0].v.en,'Uncut Support Gem (Level 1)');
});
test('unique equipment uses exact name and base, fuzzy matches require confirmation',()=>{
 for(const name of ['슬리버텅','Slivertongue','Slivertonge']){
   const r=logic.lookup(name);assert.equal(r.rows.length,2);assert.equal(r.auto,false);
 }
 for(const [kr,en] of [['맹신자 활','Zealot Bow'],['룬벼림 맹신자 활','Runeforged Zealot Bow']]){
  for(const name of ['슬리버텅 '+kr,'Slivertongue '+kr,'Slivertongue '+en,'희귀도: 고유\n슬리버텅\n'+kr+'\n--------']){
    const r=logic.lookup(name);assert.ok(r.auto);assert.equal(r.rows[0].v.base,en);
  }
 }
 assert.equal(logic.lookup('Slivertonge Zealot Bow').auto,false);
 assert.equal(logic.lookup('전쟁광').auto,false);
 assert.equal(logic.lookup('Rarity: Magic\nFurious Warmonger Bow of Power').auto,false);
 assert.equal(logic.lookup('Rarity: Unique\nSlivertongue\nWarmonger Bow\n--------').auto,false);
});
test('only valid conditions allow a trade link or evaluation',()=>{
 for(const text of ['전쟁광 활 82렙 7홈','전쟁광 활 -3홈','3.5홈 전쟁광 활','전쟁광 활 0렙','전쟁광 활 101렙',
   '전쟁광 활 82렙 81렙','전쟁광 활 41%','전쟁광 활\n홈: S S S S S S S','사파이어 반지 2홈','엑잘 3홈','제왕 0개']){
   const r=logic.lookup(text);assert.ok(r.error,text);assert.equal(r.auto,false);
 }
 const bow=logic.lookup('전쟁광 활').rows[0].v;
 for(const [lvl,holes,tier] of [[82,3,'SSS'],[81,3,'SS'],[82,2,'SS'],[83,4,'SSS']])
   assert.equal(logic.evaluate(bow,lvl,holes,'',false).matched.grade,tier);
 assert.ok(logic.evaluate(bow,82,7,'',false).invalid);
 assert.equal(tradeSpec(bow,{holes:7}),null);
 assert.ok(conditionError({level:'3e1'},bow));
});
test('currency and quantity have distinct behavior',()=>{
 for(const name of ['엑잘','제왕','신성한 오브'])assert.equal(logic.lookup(name).rows[0].v.kind,'currency');
 for(const name of ['제왕 12개','12제왕','제왕 ×12','Regal Orb x12'])assert.equal(logic.lookup(name).qty,'12');
});
test('trade link encodes only fields accepted by the search form',async()=>{
 for(const text of ['82렙 3홈 전쟁광 활','슬리버텅 맹신자 활','슬리버텅 룬벼림 맹신자 활']){
  const parsed=logic.lookup(text);
  for(const mode of ['instant','both']){
   const spec=tradeSpec(parsed.rows[0].v,parsed,mode),q=spec.query;
   assert.equal(q.status.option,mode==='instant'?'securable':'available');
   if(q.name)assert.equal(q.name,'Slivertongue');
   else assert.equal(q.filters.equipment_filters.filters.total_augment_sockets.min,3);
   const url=new URL(await tradeLink(db.league,spec));
   assert.equal(url.hostname,'poe2.kakaogames.com');
   assert.deepEqual(JSON.parse(gunzipSync(Buffer.from(url.pathname.split('/').at(-1),'base64url'))),q);
  }
 }
});
test('late responses and stale errors cannot overwrite a newer item',async()=>{
 const latest=createLatest(),seen=[],pending=[];
 const ops=['A','B','C'].map(key=>latest.run(()=>new Promise((ok,fail)=>pending.push({ok,fail,key})),v=>seen.push(v),e=>seen.push(e)));
 pending[2].ok('C');pending[0].ok('A');pending[1].fail('B');await Promise.all(ops);
 assert.deepEqual(seen,['C']);
 const d=latest.run(()=>Promise.resolve('D'),v=>seen.push(v));latest.cancel();await d;assert.deepEqual(seen,['C']);
});
test('network failures are distinct and do not trigger retries',()=>{
 const errors=[{status:403},{status:429},{status:503},{name:'TimeoutError'},{name:'AbortError'},new TypeError('offline')];
 assert.equal(new Set(errors.map(reportIssue)).size,errors.length);
});
test('campaign search and complete navigation order',()=>{
 const pages=logic.findPages('발굴터','');assert.equal(pages.length,2);
 assert.deepEqual(pages,logic.findPages('The Excavation',''));
 assert.deepEqual(pages.map(r=>r.v.quest),['탐색 · 대장간','탐색 · 무기 제련']);
 assert.ok(logic.findPages('무기 제련','').some(r=>r.id===pages[1].id));
 const all=logic.findPages('','');assert.equal(all.length,250);
 assert.deepEqual(all.map(r=>r.id),Array.from({length:250},(_,i)=>i));
 assert.deepEqual([1,2,3,4,5,6].flatMap(act=>logic.findPages('',act)),all);
});

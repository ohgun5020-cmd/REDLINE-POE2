import Foundation
import PoECore
@main struct KTest {
static func main() throws {
 let d=try DictionaryKR(URL(fileURLWithPath:"Data/ko2"))
 func run(_ rows:[String],_ c:TextColor) throws -> ParsedItem {
 let lines=rows.map{OCRLine(text:$0,color:c)}
 guard let item=d.parse(lines) else {throw CocoaError(.fileReadCorruptFile)}
 print(d.title(item),item.rarity,item.baseType ?? "-",item.mods.map{$0.text})
 return item
 }
 let a=try run(["엑잘티드 오브","중첩 개수: 7/20","마법 아이템을 희귀 아이템으로 업그레이드"],.currency)
 precondition(a.stackSize==7 && a.baseType=="Exalted Orb" && a.rarity == .currency)
 let b=try run(["헤드헌터","무거운 허리띠","아이템 레벨: 82","타락"],.unique)
 precondition(b.itemLevel==82 && b.corrupted && b.name=="Headhunter" && b.baseType=="Heavy Belt")
 let r=try run(["바람 발자취","속박된 샌들","에너지 보호막: 123","아이템 레벨: 79","이동 속도 30% 증가","생명력 최대치 +97","화염 저항 +38%","냉기 저항 +32%"],.rare)
 let q=RareQueryBuilder(data:d.data,maxEnabled:4).build(r)
 print(q.filters.map{($0.label,$0.rolled,$0.enabled)})
 precondition(r.category?.contains("armour")==true && r.mods.count==4 && q.filters.count>=3)
 let u=try run(["미가공 스킬 젬","레벨: 12"],.gem)
 precondition(u.baseType=="Uncut Skill Gem (Level 12)")
 let t=try run(["속박된 샌들","미확인 (4등급)"],.rare)
 precondition(t.unidentified && t.properties["Unidentified Tier"]=="4")
 precondition(d.parse([OCRLine(text:"아이템 창을 열어주세요")])==nil)
 print("OK")
}}

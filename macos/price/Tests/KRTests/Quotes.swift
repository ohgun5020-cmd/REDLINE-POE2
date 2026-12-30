import Foundation
import PoECore
@main struct Quotes {
 static func main() async throws {
 let d=try DictionaryKR(URL(fileURLWithPath:"Data/ko2"))
 let market=Market(URL(fileURLWithPath:".cache/qa"))
 let league=await market.current()
 print("active",league,"prices",await market.warm(league))
 for (lines,color) in [(["엑잘티드 오브","중첩 개수: 7/20"],TextColor.currency),(["신성한 오브"],.currency),(["헤드헌터","무거운 허리띠"],.unique),(["바람 발자취","속박된 샌들","에너지 보호막: 123","아이템 레벨: 79","이동 속도 30% 증가","생명력 최대치 +97","화염 저항 +38%","냉기 저항 +32%"],.rare)]{
 guard let parsed=d.parse(lines.map{OCRLine(text:$0,color:color)}) else {exit(2)}
 do {
 let c=try await market.price(parsed,dictionary:d,league:league)
 print(c.title,c.headline,c.details,c.notice,c.source,c.url != nil)
 } catch { print("quote failed",error) }
 }
 }
}

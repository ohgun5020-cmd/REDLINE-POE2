import Foundation
import PoECore
import SwiftUI

@main enum LiveRedline {
 @MainActor static func main() async throws {
    let db=try DictionaryKR(URL(fileURLWithPath:CommandLine.arguments.dropFirst().first ?? "Data/ko2"))
    let folder=FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/PoEPriceCheck KR")
    let market=Market(folder)
    let snapfile=folder.appendingPathComponent("prices-conquerorsofwraeclast/ninja-poe2.json")
    let decoder=JSONDecoder();decoder.dateDecodingStrategy = .iso8601
    let snap=try decoder.decode(NinjaSnapshot.self,from:Data(contentsOf:snapfile))
    var total=0, classified=0,matched=0
    for p in snap.prices where Game.poe2.ninjaExchangeTypes.contains(p.category) {
       total+=1
       let title=db.translated(p.name)
       guard let item=db.parse([OCRLine(text:title,color:db.data.gemNames.contains(p.name) ? .gem:.currency)]) else {print("MISS",title);continue}
       if item.baseType==p.name || db.variants(item).contains(p.name) {matched+=1}
       else {print("OTHER",title,item.baseType ?? "-")}
       let c=Market.card(for:item,title:title,band:.campaign,snap:snap,reference:p,result:nil)
       if c.currencyTrade && c.tier != nil && !c.actionText.contains("상점") { classified+=1 }
       else {print("UNCLASSIFIED",title,p.divine,c.notice)}
    }
    print("exchange",total,matched,classified);fflush(stdout)
    let checks:[(String,String,ListingScope)]=[("currency","제왕 1개",.instant),("several","제왕 12개",.instant),("variant","슬리버텅",.instant),("instant","전쟁광 활 82렙 3홈",.instant),("both","전쟁광 활 82렙 3홈",.all),("specific","슬리버텅 룬벼림 맹신자 활",.instant)]
    let model=PanelModel()
    model.league=leagueName(challenge)
    var instant:Card?
    for (name,input,scope) in checks {
        let item=db.manualLookup(input)!
        var c=try await market.price(item,dictionary:db,league:challenge,scope:scope)
        if name=="instant" {instant=c}
        if name=="both",let instant {
            c.compareWith(instant)
            precondition(c.otherMinimum != nil && c.scope == .all)
        }
        print(name,c.title,c.headline,c.actionText,c.scope?.label ?? "",c.listedPrice ?? "",c.otherMinimum ?? "",c.details,c.notice,c.source)
        if let url=c.url {print(url.absoluteString)}
        model.card=c;fflush(stdout)
        for i in (name=="instant" ? ["","sockets","quality","level","ranges","range91"]:[""]) {
            model.picker=i.isEmpty ? nil:i
            let renderer=ImageRenderer(content:PanelView(model:model));renderer.scale=1.5
            guard let img=renderer.cgImage, let bytes=NSBitmapImageRep(cgImage:img).representation(using:.png,properties:[:]) else {exit(4)}
            print(img.width,img.height,i)
            try bytes.write(to:URL(fileURLWithPath:".cache/live-\(name)\(i).png"))
        }
        if name != "variant" && !c.hasQuote {exit(3)}
        if name=="instant" {
            let next=try await market.price(item,dictionary:db,league:challenge,scope:scope)
            precondition(next.source.contains("90초"))
        }
    }
    if matched != total || classified != total {exit(6)}
 }
}

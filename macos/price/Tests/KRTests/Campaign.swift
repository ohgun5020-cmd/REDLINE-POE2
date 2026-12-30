import Foundation
import PoECore
import SwiftUI

/// Fixture-only transport. No game capture or trading account is used.
final class ListingsFixture: URLProtocol {
    static var prices: [(Double,String)]=[]
    static var searches=0
    override class func canInit(with request:URLRequest) -> Bool {true}
    override class func canonicalRequest(for request:URLRequest) -> URLRequest {request}
    override func startLoading() {
        let reply:[String:Any]
        if request.url!.path.contains("/search/") {
            Self.searches+=1
            reply=["id":"qa","total":Self.prices.count,"result":Self.prices.indices.map{String($0)}]
        } else {
            precondition(request.url!.path.contains("/fetch/"))
            let rows:[[String:Any]]=Self.prices.enumerated().map { index,value in
                ["id":"\(index)","listing":["price":["amount":value.0,"currency":value.1]]]
            }
            reply=["result":rows]
        }
        client?.urlProtocol(self,didReceive:HTTPURLResponse(url:request.url!,statusCode:200,httpVersion:nil,headerFields:nil)!,cacheStoragePolicy:.notAllowed)
        client?.urlProtocol(self,didLoad:try! JSONSerialization.data(withJSONObject:reply))
        client?.urlProtocolDidFinishLoading(self)
    }
    override func stopLoading() {}
}

@main struct CampaignTest {
    @MainActor static func main() async throws {
        let directory = URL(fileURLWithPath:CommandLine.arguments.dropFirst().first ?? "Data/ko2")
        let db = try DictionaryKR(directory)
        func parse(_ rows:[String], _ color:TextColor = .rare) -> ParsedItem {
            db.parse(rows.map{ OCRLine(text:$0,color:color) })!
        }
        let caps = PriceBand.campaign
        for (v,t) in [(0.0001,Tier.normal),(0.99999,.normal),(1,.good),(9.999,.good),(10,.great),(99999,.great)] {
            precondition(caps.classify(v)==t)
        }
        for v in [nil,0,-1,Double.nan,Double.infinity] {precondition(caps.classify(v)==nil)}
        precondition(PriceBand.balanced.classify(5) == .good && PriceBand.high.classify(10) == .good)
        precondition(exText(9.999,band:caps).contains("미만"))
        precondition(db.manualLookup("3 제왕")?.stackSize==3)
        precondition(db.manualLookup("제왕 3개")?.stackSize==3)
        precondition(db.manualLookup("제왕 3개")?.baseType=="Regal Orb")
        precondition(db.manualLookup("10 엑잘")?.baseType=="Exalted Orb")
        precondition(db.manualLookup("디바인")?.baseType=="Divine Orb")
        precondition(db.manualLookup("normal inventory") == nil)
        precondition(db.manualLookup("소지품창") == nil)
        precondition(db.manualLookup("제왕의 오브 99999999") == nil)
        for line in ["제왕의 오브 × 3","제왕 의오브","제왕의 오븐","제왕의 오브"] {
            let c = parse([line,"중첩 개수: 3/20"],.currency)
            precondition(c.stackSize==3 && c.baseType=="Regal Orb")
            precondition(ReviewKR(c).issues.isEmpty == (line != "제왕의 오븐"))
        }
        precondition(parse(["예리한 포대 활"],.magic).baseType=="Artillery Bow")
        precondition(parse(["예리한 전쟁광 활"],.magic).baseType=="Warmonger Bow")
        precondition(parse(["상위 제왕의 오브 × 2"],.currency).baseType=="Greater Regal Orb")
        precondition(parse(["완벽한 제왕의 오브"],.currency).baseType=="Perfect Regal Orb")
        precondition(!ReviewKR(parse(["제왕의 오브 × 2","중첩 개수: 3/20"],.currency)).issues.isEmpty)
        precondition(!ReviewKR(parse(["제왕의 오브","중첩 개수: ?/20"],.currency)).issues.isEmpty)
        let header=["금빛 파도","포대 활","물리 피해: 100-200"]
        let mods=["물리 피해 80% 증가","공격 속도 15% 증가","활 공격 시 화살 1개 추가 발사","모든 투사체 스킬 레벨 +3"]
        let bow=parse(header+["초당 공격 횟수 1.5"]+mods)
        let query=db.search(bow)
        let picked=query.filters.filter(\.enabled)
        precondition(picked.count==3 && picked.contains{$0.target == .equipment("pdps") && $0.rolled==225})
        precondition(picked.contains{$0.target == .stat("explicit.stat_3885405204") && $0.rolled==1})
        let groups=(query.queryJSON()["query"] as! [String:Any])["stats"] as! [[String:Any]]
        precondition(groups.count==2 && groups[1]["type"] as? String == "count")
        let alternatives=groups[1]["filters"] as! [[String:Any]]
        precondition(alternatives.contains{$0["id"] as? String == "implicit.stat_3885405204"})
        precondition(ReviewKR(bow,query).issues.isEmpty)
        let partial=parse(header+mods)
        precondition(ReviewKR(partial,db.search(partial)).issues.joined().contains("DPS"))
        let noisy=parse(header+["초당 공격 횟수: 1.5","활 공격 시 화살 ?개 추가 발사"])
        precondition(ReviewKR(noisy,db.search(noisy)).issues.joined().contains("추가 화살"))
        let quiver=parse(["바람의 시위","준비된 화살통","활 스킬로 주는 피해 40% 증가","공격 속도 15% 증가","모든 투사체 스킬 레벨 +2","공격 시 물리 피해 10-20 추가","치명타 확률 20% 증가"])
        let qs=db.search(quiver)
        let qr=ReviewKR(quiver,qs)
        precondition(qs.filters.filter(\.enabled).count==4 && qr.used.contains("활 피해") && qr.used.contains("평균 15"))
        precondition(qr.issues.joined().contains("치명타 확률"))
        let cache:[String:Any]=["league":challenge,"fetched":Date().timeIntervalSinceReferenceDate,
            "exaltedPerDivine":365.1,"chaosPerDivine":16.96,
            "currencyById":["exalted":0.002739,"regal":0.002452,"chaos":0.05897,"divine":1.0],
            "prices":[["name":"Regal Orb","divine":0.002452,"category":"Currency","corrupted":false,"volume":500]]]
        let snapshot=try JSONDecoder().decode(NinjaSnapshot.self,from:JSONSerialization.data(withJSONObject:cache))
        let ex=ExchangeKR(snapshot)
        precondition(abs(ex.inEx(3,"regal")!-2.6856756)<0.00001)
        precondition(ex.inEx(1,"exalted")==1 && ex.inEx(1,"divine")==365.1)
        precondition(ex.inEx(1,"absent")==nil && ExchangeKR(nil).inEx(1,"regal")==nil)
        let item=db.manualLookup("제왕 3개")!
        let stack=Market.card(for:item,title:db.title(item),band:caps,snap:snapshot,reference:snapshot.prices.first,result:nil)
        precondition(stack.tier == .good && stack.headline.contains("2.69") && stack.title.contains("3"))
        let cfg=URLSessionConfiguration.ephemeral
        cfg.protocolClasses=[ListingsFixture.self]
        let client=TradeClient(userAgent:"OfflineQA",session:URLSession(configuration:cfg))
        func card(_ item:ParsedItem,_ values:[(Double,String)]) async throws -> Card {
            ListingsFixture.prices=values
            let result=try await client.price(db.search(item),league:challenge,autoRelax:false,currencyRates:ex.rates)
            return Market.card(for:item,title:db.title(item),band:caps,snap:snapshot,reference:nil,result:result)
        }
        let offers=[(1.0,"chaos"),(4,"exalted"),(3,"regal")]
        let actual=try await card(bow,offers)
        precondition(actual.tier == .good && actual.headline.contains("2.69") && actual.listedPrice=="제왕의 오브 3개" && actual.details.contains("21.53"))
        precondition(actual.basis.contains("3건 중 최저가") && actual.details.contains("낮은 순  2.69 엑잘  /  4 엑잘  /  21.53 엑잘"))
        let finalOffer=try await card(bow,Array(repeating:(1.0,"divine"),count:9)+[(1.0,"regal")])
        precondition(finalOffer.tier == nil && finalOffer.notice.contains("가격 편차 주의") && finalOffer.details.contains("중앙값") && finalOffer.listedPrice=="제왕의 오브 1개" && finalOffer.basis.contains("10건"))
        let few=try await card(bow,[(1,"exalted"),(1,"exalted")])
        precondition(few.tier==nil && few.notice.contains("표본 부족"))
        let omitted=try await card(quiver,offers)
        precondition(omitted.tier==nil && omitted.notice.contains("치명타 확률"))
        let unavailable=try await card(bow,[(3,"unknown")])
        precondition(unavailable.tier==nil && unavailable.headline.contains("unknown") && unavailable.notice.contains("환율"))
        let partialRates=try await card(bow,[(1,"other"),(1,"chaos"),(4,"exalted")])
        precondition(partialRates.tier == nil && partialRates.headline == "4 엑잘" && partialRates.notice.contains("제외"))
        let absent=try await card(bow,[])
        precondition(absent.tier==nil && !absent.hasQuote)
        let great=try await card(bow,[(3,"chaos"),(5,"chaos"),(8,"chaos")])
        precondition(great.actionText=="그레이트 : 거래소용")
        precondition(finalOffer.actionText=="판단 보류")
        precondition(actual.actionText=="굿 : 창고용")
        precondition(omitted.actionText=="판단 보류")
        let model=PanelModel()
        model.league=leagueName(challenge)
        for (name,view) in [("great",great),("gap",finalOffer),("goods",actual),("omitted",omitted),("stack",stack),("unknown",unavailable)] {
            model.card=view
            let renderer=ImageRenderer(content:PanelView(model:model))
            renderer.scale=1.6
            guard let img=renderer.cgImage, let bytes=NSBitmapImageRep(cgImage:img).representation(using:.png,properties:[:]) else {exit(4)}
            precondition(img.width>500 && img.height<800)
            try bytes.write(to:URL(fileURLWithPath:".cache/kr-\(name).png"))
        }
        print("Campaign checks passed · price thresholds, correction, OCR quantities, bow DPS+arrows, quiver, league conversion, fallback, 6 panel layouts")
    }
}

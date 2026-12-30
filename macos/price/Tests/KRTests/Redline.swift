import Foundation
import PoECore
import SwiftUI

final class BaseFixture:URLProtocol {
    static var rows:[[String:Any]]=[]
    static var searches=0
    override class func canInit(with request:URLRequest)->Bool {true}
    override class func canonicalRequest(for request:URLRequest)->URLRequest{request}
    override func startLoading() {
        let reply:[String:Any]
        if request.url!.path.contains("/search/") {
            Self.searches+=1
            reply=["id":"qa","total":Self.rows.count,"result":Self.rows.indices.map{String($0)}]
        }else{
            reply=["result":Self.rows]
        }
        client?.urlProtocol(self,didReceive:HTTPURLResponse(url:request.url!,statusCode:200,httpVersion:nil,headerFields:nil)!,cacheStoragePolicy:.notAllowed)
        client?.urlProtocol(self,didLoad:try! JSONSerialization.data(withJSONObject:reply))
        client?.urlProtocolDidFinishLoading(self)
    }
    override func stopLoading(){}
}
@main struct BaseTest {
    @MainActor static func main() async throws {
        let folder=URL(fileURLWithPath:CommandLine.arguments.dropFirst().first ?? "Data/ko2")
        let db=try DictionaryKR(folder)
        func check(_ b:Bool,_ msg:String) {if !b {print("FAIL",msg);exit(1)}}
        func parse(_ input:[String],_ color:TextColor = .white)->ParsedItem {
            guard let p=db.parse(input.map{OCRLine(text:$0,color:color)}) else {print("unrecognized",input);exit(1)}
            return p
        }
        let names=Set(db.redline.rules.flatMap(\.types))
        var covered=0
        for name in names.sorted() {
            let item=parse([db.translated(name),"아이템 레벨 82"])
            check(item.baseType==name || db.variants(item).contains(name),"\(name) \(db.translated(name)) -> \(item.baseType ?? "?")")
            check(db.redline.evaluate(item) != nil,"not equipment: "+name)
            covered+=1
        }
        print("REDLINE",db.redline.rules.count,"rules",covered,"named bases")
        let gear=parse(["전쟁광 활","요구 사항: 레벨 72","아이템 레벨: 82","홈: 3","퀄리티: +25%"])
        let byMenu=db.manualLookup("전쟁광 활 82렙 3홈 25%")!
        for p in [gear,byMenu,parse(["Warmonger Bow","Item Level: 82","Sockets: 3","Quality: +25%"])] {
            let b=db.redline.evaluate(p)!
            check(b.level==82 && b.sockets==3 && b.quality==25 && b.rule?.grade=="SSS","SSS 82/3/25")
            let s=db.search(p)
            check(s.craft != nil && s.itemLevelFloor==82 && s.relaxed()==nil && s.useBaseType && s.status=="securable","strict instant only")
            let q=s.queryJSON()["query"] as! [String:Any]
            let f=q["filters"] as! [String:Any]
            let types=(f["type_filters"] as! [String:Any])["filters"] as! [String:Any]
            let eq=(f["equipment_filters"] as! [String:Any])["filters"] as! [String:Any]
            check(q["type"] as? String=="Warmonger Bow" && (types["rarity"] as? [String:String])?["option"]=="normal","exact base")
            check((types["ilvl"] as? [String:Int])?["min"]==82 && (types["quality"] as? [String:Int])?["min"]==25 && (eq["total_augment_sockets"] as? [String:Int])?["min"]==3,"thresholds")
            check(db.search(p,scope:.all).status=="available","in person option")
        }
        check(db.redline.evaluate(parse(["전쟁광 활","레벨 82","요구 사항: 레벨 82"]))?.level == nil,"required level != actual level")
        check(db.redline.evaluate(parse(["전쟁광 활","아이템 레벨 81","3홈"]))?.rule?.grade != "SSS","under 82")
        check(db.redline.evaluate(parse(["대검","아이템 레벨 82","3홈"]))?.rule?.grade == "SSS","greatsword")
        check(db.redline.evaluate(parse(["전쟁광 활","아이템 레벨 82"]))?.unknownSockets == true,"do not invent sockets")
        check(db.redline.evaluate(parse(["전쟁광 활","아이템 레벨 82","3홈","타락"]))?.rule == nil,"corruption")
        check(db.redline.evaluate(parse(["무거운 허리띠","복제됨"]))?.rule == nil,"mirrored")
        check(db.redline.evaluate(parse(["무거운 허리띠"]))?.rule?.reason=="기회의 오브용","chance base")
        check(db.redline.evaluate(parse(["특수 허리띠"]))?.rule?.grade=="SS","belt")
        check(db.redline.evaluate(parse(["전쟁광 활"],.magic)) == nil,"magic")
        check(db.redline.evaluate(parse(["전쟁광 활"],.rare)) == nil,"rare")
        check(db.redline.evaluate(parse(["헤드헌터","무거운 허리띠"],.unique)) == nil,"unique")
        check(db.redline.evaluate(parse(["태고의 칼날"]))?.canCompare == false,"unlisted")
        check(db.redline.evaluate(parse(["균열 반지","아이템 레벨 82"]))?.rule?.grade=="SS","ring")
        check(db.redline.evaluate(parse(["균열 반지","아이템 레벨 81"]))?.rule == nil,"ring below")
        for r in db.redline.rules where r.area==65 && r.grade=="A" {
            for b in r.types {
                var p=parse([b])
                p.itemLevel=r.level
                check(db.redline.evaluate(p)?.rule != nil,"boundary "+b)
                p.itemLevel=r.level-1
                check(db.redline.evaluate(p)?.rule?.grade != "A","boundary below "+b)
            }
        }
        let data:[String:Any]=["league":challenge,"fetched":Date().timeIntervalSinceReferenceDate,"exaltedPerDivine":368.5,
            "chaosPerDivine":16.74,"currencyById":["divine":1,"regal":0.002467,"exalted":0.002714,"chaos":0.05973],
            "prices":[["name":"Regal Orb","divine":0.002467,"category":"Currency","corrupted":false,"volume":100]]]
        let snap=try JSONDecoder().decode(NinjaSnapshot.self,from:JSONSerialization.data(withJSONObject:data))
        let cfg=URLSessionConfiguration.ephemeral
        cfg.protocolClasses=[BaseFixture.self]
        let trade=TradeClient(userAgent:"OfflineQA",session:URLSession(configuration:cfg))
        func row(_ price:Int,_ currency:String="exalted",_ type:String="Warmonger Bow",_ ilvl:Int=82,_ sockets:Int=3,_ quality:Int=25,_ rarity:String="Normal",_ mirrored:Bool=false)->[String:Any] {
            let item:[String:Any]=["baseType":type,"ilvl":ilvl,"sockets":Array(repeating:["type":"rune"],count:sockets),"rarity":rarity,"mirrored":mirrored,
                "properties":[["name":"[Quality]","values":[["+\(quality)%",1]]]]]
            return ["id":UUID().uuidString,"item":item,"listing":["price":["amount":price,"currency":currency]]]
        }
        func offer(_ item:ParsedItem,_ rows:[[String:Any]],_ scope:ListingScope = .instant) async throws -> Card {
            BaseFixture.rows=rows
            let r=try await trade.price(db.search(item,scope:scope),league:challenge,autoRelax:true,currencyRates:snap.currencyById)
            return Market.card(for:item,title:db.title(item),band:.campaign,snap:snap,reference:nil,result:r,white:db.redline.evaluate(item),scope:scope)
        }
        let other="Warmonger Bow"
        let offers=[row(1,"regal",other,81),row(1,"regal",other,82,2),row(1,"regal",other,82,3,21),
            row(1,"regal",other,82,3,25,"Magic"),row(1,"regal","Warbow"),row(1,"regal",other,82,3,25,"Normal",true),
            row(31,"divine"),row(31,"divine"),row(31,"divine"),row(30,"divine")]
        let rare=try await offer(gear,offers)
        check(rare.tier == .great && rare.basis.contains("4건") && rare.listedPrice=="신성한 오브 30개","6 bad rows filtered, minimum of 4")
        let cheap=try await offer(gear,[row(1,"regal")])
        check(cheap.actionText=="보관 후 확인" && cheap.tier==nil,"never vendor protected white")
        let missing=try await offer(parse(["전쟁광 활"]),[row(1,"regal")])
        check(missing.tier==nil && missing.notice.contains("홈 수"),"unknown sockets and ilvl")
        let empty=try await offer(gear,[])
        check(!empty.hasQuote && empty.tier==nil && empty.actionText=="보관 후 확인","no offers")
        check(BaseFixture.searches==4,"no auto-relaxation")
        var both=try await offer(gear,[row(30,"divine"),row(1),row(31,"divine")],.all)
        both.compareWith(rare)
        check(both.scope == .all && both.listedPrice=="엑잘티드 오브 1개" && both.otherMinimum=="즉시 구매 최저가   신성한 오브 30개","same item, both scopes")
        var back=rare
        back.compareWith(both)
        check(back.otherMinimum=="두 방식 중 최저가   엑잘티드 오브 1개","reverse scope")
        var different=missing
        different.compareWith(both)
        check(different.otherMinimum==nil,"never cross conditions")
        var noOffers=empty
        noOffers.compareWith(both)
        check(noOffers.otherMinimum==nil,"no stale quote")
        check(ListingScope.all.label.contains("즉시 구매") && ListingScope.all.label.contains("직접 거래") && ListingScope.instant.label.hasSuffix("만"),"truthful scope labels")
        let orb=db.manualLookup("제왕 1개")!
        let single=Market.card(for:orb,title:db.title(orb),band:.campaign,snap:snap,reference:snap.prices.first,result:nil)
        check(single.actionText=="노멀 : 화폐거래용" && single.headline.contains("0.91") && single.details.contains("1엑잘"),"cheap currency")
        let stack=db.manualLookup("제왕 12개")!
        let dozen=Market.card(for:stack,title:db.title(stack),band:.campaign,snap:snap,reference:snap.prices.first,result:nil)
        check(dozen.actionText=="그레이트 : 화폐거래용" && dozen.details.contains("개당"),"currency stack")
        let s1=parse(["슬리버텅","맹신자 활"],.unique), s2=parse(["슬리버텅","룬벼림 맹신자 활"],.unique)
        check(s1.baseType=="Zealot Bow" && s2.baseType=="Runeforged Zealot Bow" && db.title(s2).contains("룬벼림"),"unique variant")
        let unknown=try await Market(folder).price(db.manualLookup("슬리버텅")!,dictionary:db,league:challenge)
        check(unknown.tier==nil && unknown.variants.count==2 && !unknown.hasQuote,"unknown variant does not query a mixed minimum")
        let m=PanelModel()
        m.league=leagueName(challenge)
        check(single.scope==nil && single.listedPrice==nil && dozen.scope==nil,"currencies never show equipment filters")
        var direct=Card(title:"POE 2",headline:"아이템 이름을 읽지 못했어요",details:"소지품이나 창고에서 아이템 설명이 전부 뜨면 Ctrl + D를 누르세요. 아래에서 이름을 직접 입력해도 돼요.",busy:false)
        direct.canSearchByName=true
        for (name,c) in [("redline",rare),("both",both),("back",back),("manual",direct),("empty",empty),("protect",cheap),("white",missing),("currency",single),("ex-stack",dozen),("variant",unknown)] {
            m.card=c
            let renderer=ImageRenderer(content:PanelView(model:m));renderer.scale=1.5
            guard let img=renderer.cgImage,let bytes=NSBitmapImageRep(cgImage:img).representation(using:.png,properties:[:]) else{exit(2)}
            print(name,img.width,img.height,c.actionText,c.headline)
            check(img.width>500 && img.width<600 && img.height<850,"layout "+name)
            try bytes.write(to:URL(fileURLWithPath:".cache/kr-\(name).png"))
        }
        print("Base and exchange QA OK")
    }
}

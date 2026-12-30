import Foundation
import PoECore

let challenge = "Conquerors of Wraeclast"
func leagueName(_ en: String) -> String {
    [challenge:"레이클라스트의 정복자들","HC "+challenge:"정복자들 · 하드코어","Standard":"스탠다드","Hardcore":"하드코어","Early Access":"얼리 액세스","HC Early Access":"얼리 액세스 · 하드코어"][en] ?? en
}

func amount(_ n: Double) -> String {
    if n>0 && n<0.0001 {return "0.0001 미만"}
    return n.formatted(.number.precision(.fractionLength(0...(n<0.1 ? 4 : 2))))
}
/// Don't round a near-threshold price up to the next grade in the panel.
func exText(_ n:Double, band:PriceBand) -> String {
    for limit in [band.limits.good,band.limits.great] where n < limit && (n*100).rounded()/100 >= limit {
        return "\(Int(limit)) 엑잘 미만"
    }
    return amount(n)+" 엑잘"
}

actor Market {
    private let root: URL
    private let session: URLSession
    private var clients = [String:NinjaClient]()
    private let trade: TradeClient
    private static let agent = "PoEPriceCheckKR/1.4 (personal macOS price check based on github.com/FuzzySideUp/PoEPriceCheck)"
    init(_ root: URL) {
        self.root = root
        let cfg = URLSessionConfiguration.ephemeral
        cfg.httpCookieStorage = nil
        cfg.httpShouldSetCookies = false
        cfg.urlCache = nil
        cfg.urlCredentialStorage = nil
        cfg.timeoutIntervalForResource = 25
        session = URLSession(configuration:cfg)
        trade = TradeClient(userAgent:Self.agent,session:session)
    }
    private func client(_ league:String) -> NinjaClient {
        if let saved = clients[league] { return saved }
        let n = NinjaClient(cacheDirectory:root.appendingPathComponent("prices-"+compactName(league)),userAgent:Self.agent,session:session)
        clients[league] = n
        return n
    }
    func current() async -> String {
        (try? await client(challenge).currentLeague()) ?? challenge
    }
    func warm(_ league:String) async -> Int {
        (try? await client(league).ensure(league:league).prices.count) ?? 0
    }

    private var recent = [Data:(at:Date,result:TradeResult)]()
    // Repeated checks of the same equipment reuse public listings briefly in
    // memory. No item image, text, request or listing is saved to disk.
    private func listings(_ item: ParsedItem, search:RareSearch?, league:String, rates:[String:Double],scope:ListingScope) async throws -> (TradeResult,Bool) {
        var key:[String:Any]=["league":league,"status":scope.rawValue]
        if let search {key["query"]=search.queryJSON()}
        else {
            key["name"]=item.name ?? ""
            key["type"]=item.baseType ?? ""
            key["corrupted"]=item.corrupted
            key["gemLevel"]=item.gemLevel ?? 0
        }
        let data=try JSONSerialization.data(withJSONObject:key,options:.sortedKeys)
        let now=Date()
        recent=recent.filter {now.timeIntervalSince($0.value.at)<90}
        if let hit=recent[data] {return (hit.result,true)}
        let blocked=await trade.remainingDelay()
        if blocked>15 {throw PriceError.rateLimited(blocked)}
        let result:TradeResult
        if let search {
            let comparable=search.filters.contains(where:\.enabled) && !item.unidentified
            result=try await trade.price(search,league:league,autoRelax:comparable,target:4,maxSearches:2,currencyRates:rates)
        } else {
            result=try await trade.priceByName(name:item.name,type:item.baseType,gemLevel:item.gemLevel,
                corrupted:item.corrupted,league:league,status:scope.rawValue,currencyRates:rates)
        }
        if recent.count>=32,let oldest=recent.min(by:{$0.value.at<$1.value.at}) {recent[oldest.key]=nil}
        recent[data]=(Date(),result)
        return (result,false)
    }

    func price(_ item:ParsedItem, dictionary:DictionaryKR, league:String, band:PriceBand = .campaign,scope:ListingScope = .instant) async throws -> Card {
        let white=dictionary.redline.evaluate(item)
        let ambiguous=item.properties["Ambiguous type"] != nil
        let variants=dictionary.variants(item).map{(id:$0,name:ambiguous ? $0:dictionary.translated($0))}
        if !variants.isEmpty && (item.baseType==nil || ambiguous) {
            var choice=Card(title:dictionary.title(item),headline:"장비 종류를 골라 주세요",details:"같은 이름이라도 베이스에 따라 가격이 달라요.",rarity:item.rarity,busy:false)
            choice.variants=variants;choice.basis="이름만 인식"
            if item.rarity != .currency {choice.scope=scope}
            if ambiguous {
                choice.headline="같은 한글 이름이 여럿이에요"
                choice.details="영문 이름을 확인하고 위에서 종류를 고르세요."
            }
            return choice
        }
        if let white,!white.canCompare {
            var local=Card(title:dictionary.title(item),headline:"같은 장비가 시세표에 없어요",notice:white.hint,rarity:item.rarity,busy:false)
            local.basis="거래소 미등록";local.white=white
            return local
        }
        let n = client(league)
        let snapshot = try? await n.ensure(league:league)
        let snap = snapshot?.league == league ? snapshot:nil
        try Task.checkCancellation()
        let key = item.name ?? item.baseType ?? ""
        let lookup = await n.lookup(name:key,baseType:item.baseType,corrupted:item.corrupted)
        let exchange=ExchangeKR(snap)
        let useSnapshot = white == nil && snap != nil && lookup?.corrupted == item.corrupted &&
            (lookup?.baseType == nil || lookup?.baseType == item.baseType) &&
            (item.rarity == .unique || lookup?.baseType == nil)
        let reference=useSnapshot && (lookup?.divine ?? 0)>0 ? lookup:nil
        let byName=item.rarity == .unique || item.rarity == .gem ||
            (white == nil && item.category == nil && item.rarity != .rare && item.rarity != .magic)
        let search = byName ? nil : dictionary.search(item,scope:scope)
        var tradeResult:TradeResult?
        var cached=false
        var warning:String?
        if (reference == nil || item.rarity == .unique) && item.rarity != .currency {
            do {
                try Task.checkCancellation()
                (tradeResult,cached)=try await listings(item,search:search,league:league,rates:exchange.rates,scope:scope)
            } catch {
                try Task.checkCancellation()
                if reference == nil && white == nil {throw error}
                if case PriceError.rateLimited(let seconds)=error {
                    warning="거래소 조회 제한 · 약 \(max(1,Int(ceil(seconds))))초 뒤 다시 확인하세요."
                } else {warning="거래소에 연결할 수 없어 최저가를 확인하지 못했어요."}
            }
        }
        try Task.checkCancellation()
        var card=Self.card(for:item,title:dictionary.title(item),band:band,snap:snap,reference:reference,
                         result:tradeResult,cached:cached,warning:warning,white:white,scope:scope)
        if !card.currencyTrade && item.rarity != .currency && (tradeResult != nil || white != nil || item.rarity == .unique) {card.scope=scope}
        card.variants=variants
        return card
    }

    nonisolated static func card(for item:ParsedItem,title:String,band:PriceBand,snap:NinjaSnapshot?,
                                 reference:NinjaPrice?,result:TradeResult?,cached:Bool=false,warning:String?=nil,white:WhiteBase?=nil,
                                 scope:ListingScope = .instant) -> Card {
        let exchange=ExchangeKR(snap)
        var card=Card(title:title,headline:"비교할 매물이 없어요",rarity:item.rarity,busy:false)
        card.white=white
        let review=ReviewKR(item,result?.search)
        card.used=review.used
        var problems=review.issues
        var notes=[String]()
        var details=[String]()
        var basis="최저가"
        let all = (result?.listings ?? []).filter { $0.amount > 0 && $0.amount.isFinite }
        let listings = all.filter { row in
            if let white {return white.accepts(row)}
            if item.rarity == .unique {
                if let b=item.baseType,let returned=row.baseType,b != returned {return false}
                if let name=item.name,let other=row.uniqueName,!other.isEmpty && other != name {return false}
            }
            return true
        }
        if all.count>listings.count {notes.append("조건이 다른 \(all.count-listings.count)건 제외")}
        if let white {
            if white.needsCheck {problems.append(white.hint)}
            else if !white.hint.isEmpty {notes.append(white.hint)}
            if warning != nil {card.headline="거래소 시세 확인 필요"}
        }
        // Server order can mix currencies with different exchange rates. Sort
        // the whole fetched page by the unrounded local conversion, not just the first three.
        let ranked: [(row:TradeListing,ex:Double)] = listings.compactMap { row in
            guard let v=exchange.inEx(row.amount,row.currency) else {return nil}
            return (row,v)
        }.sorted { $0.ex < $1.ex }
        let fallback = listings.isEmpty ? reference:nil
        var ex:Double?
        let age=snap.map{max(0,Int(Date().timeIntervalSince($0.fetched)/60))}
        if let p=fallback, p.divine.isFinite, p.divine>0 {
            card.currencyTrade=Game.poe2.ninjaExchangeTypes.contains(p.category) && p.baseType==nil && item.rarity != .unique
            let q=max(1,item.stackSize ?? 1)
            if q>1 {card.title += "  × \(q)"}
            let total=p.divine*Double(q)
            let per=item.baseType=="Exalted Orb" ? 1 : exchange.inEx(p.divine,"divine")
            ex=per.map{$0*Double(q)}
            card.hasQuote=true
            basis=q>1 ? "\(q)개 합계" : (card.currencyTrade ? "1개 기준":"참고 시세")
            card.headline=ex.map{"약 "+exText($0,band:band)} ?? "\(amount(total)) 신성"
            if q>1,let per {details.append("개당 약 "+exText(per,band:band))}
            if card.currencyTrade,let per,per>0 && per<1 {
                let count=1/per
                if count.isFinite && count<1_000_000 {details.append("1엑잘 ≈ \(amount(count))개")}
            }
            if total>=0.01 && ex != nil {details.append("약 \(amount(total)) 신성")}
            if item.baseType=="Regal Orb" {details.append("제왕은 제왕의 오브 · 엑잘은 엑잘티드 오브")}
            if let snap {
                let time=snap.fetched.formatted(date:.omitted,time:.shortened)
                card.source="poe.ninja  ·  \(time) 조회"
            }
            if card.currencyTrade {notes.append("화폐 교환 참고가 · 즉시 체결가와 다를 수 있어요.")}
            if p.isThin {notes.append("거래량이 적어요.")}
            if item.rarity == .unique {notes.append("고유 아이템은 옵션 수치도 비교하세요.")}
        } else if item.rarity == .currency {
            card.headline="시세 자료가 없어요"
            details.append(snap == nil ? "현재 리그의 환율을 불러오지 못했어요.":"선택한 리그에 이 화폐의 시세가 없어요.")
        }
        if let result {
            card.url=result.webURL
            if item.rarity != .currency && !card.currencyTrade {card.scope=scope}
            if fallback == nil {
                card.source="거래소  ·  검색 \(result.total)건"+(cached ? "  ·  최근 90초":"")
                var description = item.rarity == .unique ? "동일 고유 아이템":"같은 종류"
                if let search=result.search {
                    let count=search.filters.filter(\.enabled).count
                    description = count==0 ? "같은 기본 장비":"유사 장비 · 조건 \(count)개"
                    if item.unidentified {description+=" · 미확인 \(search.unidentifiedTier ?? 1)등급 이상"}
                    if !search.relaxNotes.isEmpty {description+=" · 조건 완화"}
                } else if let gem=item.gemLevel {description+=" · \(gem)레벨 이상"}
                if let white {description=white.criteria}
                if let lowest=ranked.first {
                    card.hasQuote=true
                    let row=lowest.row
                    ex=lowest.ex
                    basis="비교 \(ranked.count)건 중 최저가"
                    card.headline=(row.currency=="exalted" ? "" : "약 ")+exText(lowest.ex,band:band)
                    card.listedPrice=ExchangeKR.asking(row.amount,row.currency)
                    var signature:[String:Any]=["league":result.league,"name":item.name ?? "","base":item.baseType ?? "",
                                                "gemLevel":item.gemLevel ?? 0,"corrupted":item.corrupted]
                    if var q=result.search {
                        q.status=""
                        signature["query"]=q.queryJSON()
                    }
                    card.matchingSearch=try? JSONSerialization.data(withJSONObject:signature,options:.sortedKeys)
                    let sample=ComparisonSample(ranked.map{$0.ex})
                    if sample.few {problems.append("표본 부족 · \(ranked.count)건만 확인되어 등급을 보류해요.")}
                    if sample.gap {
                        problems.append("시세 확인 필요 · 가격 편차 주의. 2위가 최저가의 3배 이상이에요.")
                    }
                    if let median=sample.median {details.append("참고 중앙값 "+exText(median,band:band))}
                    if ranked.count < listings.count {
                        problems.append("환율이 없는 \(listings.count-ranked.count)건은 비교에서 제외했어요.")
                    }
                    if item.rarity == .unique {notes.append("고유 아이템은 옵션 수치도 비교하세요.")}
                } else if let first=listings.first {
                    // No common reference currency. Never compare raw amounts of different currencies.
                    let same=listings.allSatisfy{$0.currency == first.currency}
                    let best=same ? listings.min(by:{$0.amount < $1.amount})! : first
                    card.hasQuote=true
                    basis=same ? "같은 화폐 \(listings.count)건 중 최저가":"화폐가 달라 비교 불가"
                    card.headline=same ? ExchangeKR.asking(best.amount,best.currency) : "환율 확인 필요"
                    if same {card.listedPrice=card.headline}
                    if !same {details.append(listings.prefix(3).map{ExchangeKR.asking($0.amount,$0.currency)}.joined(separator:" / "))}
                }
                details.append(description)
                if ranked.count>1 {
                    details.append("낮은 순  "+ranked.prefix(3).map{exText($0.ex,band:band)}.joined(separator:"  /  "))
                }
            } else if item.rarity == .unique {
                problems.append("거래소 비교 매물이 없어 참고 시세만 표시해요.")
            }
        }
        if warning != nil && item.rarity == .unique {problems.append("거래소 최저가를 확인하지 못했어요.")}
        if let age,age>20 && (fallback != nil || ranked.contains(where:{$0.row.currency != "exalted"})) {
            notes.append("환율 갱신 \(age)분 전")
            if age>=120 {problems.append("오래된 환율이라 가격 등급을 보류해요.")}
        }
        if card.hasQuote && ex == nil {problems.append("엑잘 환율이 없어 원래 가격만 표시해요.")}
        if let warning {notes.append(warning)}
        card.basis=card.hasQuote ? "\(band.label) · \(basis)" : "시세 확인 필요"
        if problems.isEmpty {card.tier=band.classify(ex)}
        if let white,white.protect && card.tier == .normal {card.tier=nil}
        if white?.needsCheck == true && card.hasQuote {card.basis="참고용 · "+basis}
        if white != nil && ranked.isEmpty && !card.hasQuote && warning == nil {card.headline="조건에 맞는 매물이 없어요"}
        card.details=details.joined(separator:"\n")
        card.notice=(problems+notes).joined(separator:"\n")
        return card
    }
}

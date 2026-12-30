import Foundation
import PoECore

enum Tier: String {
    case great = "그레이트", good = "굿", normal = "노멀"
}

enum PriceBand: Int, CaseIterable {
    case campaign, balanced, high
    var limits: (good:Double,great:Double) {
        switch self {
        case .campaign: return (1,10)
        case .balanced: return (5,50)
        case .high: return (10,100)
        }
    }
    var label: String { ["캠페인","균형","고가 위주"][rawValue] }
    var title: String { "\(label)  ·  굿 \(Int(limits.good))  /  그레이트 \(Int(limits.great)) 엑잘 이상" }
    func classify(_ ex:Double?) -> Tier? {
        guard let ex, ex.isFinite, ex > 0 else {return nil}
        if ex >= limits.great {return .great}
        return ex >= limits.good ? .good : .normal
    }
}

/// All entries in a single result share one league and exchange snapshot.
struct ExchangeKR {
    let rates: [String:Double]
    let exPerDiv: Double?
    init(_ snapshot:NinjaSnapshot?) {
        self.init(rates:snapshot?.currencyById ?? [:],exaltedPerDivine:snapshot?.exaltedPerDivine)
    }
    init(rates:[String:Double],exaltedPerDivine:Double?) {
        var values = rates.filter { $0.value > 0 && $0.value.isFinite }
        values["divine"]=1
        let rate = exaltedPerDivine.flatMap { $0.isFinite && $0 > 0 ? $0 : nil } ?? values["exalted"].map { 1 / $0 }
        if let rate, rate.isFinite, rate > 0 {
            values["exalted"]=1/rate
            exPerDiv=rate
        } else { exPerDiv=nil }
        self.rates=values
    }
    func inEx(_ n:Double, _ id:String) -> Double? {
        guard n.isFinite, n>0 else {return nil}
        if id == "exalted" {return n}
        guard let rate=exPerDiv, let value=rates[id] else {return nil}
        let total=n*value*rate
        return total.isFinite && total>0 ? total:nil
    }
    static let units: [String:String] = [
        "divine":"신성한 오브","exalted":"엑잘티드 오브","regal":"제왕의 오브","chaos":"카오스 오브",
        "alch":"연금술의 오브","mirror":"칼란드라의 거울","annul":"소멸의 오브","vaal":"바알 오브",
        "aug":"확장의 오브","transmute":"진화의 오브","chance":"기회의 오브","artificers":"숙련공의 오브",
        "gcp":"세공사의 프리즘","wisdom":"감정 주문서","bauble":"유리직공의 방울",
        "greater-regal-orb":"상위 제왕의 오브","perfect-regal-orb":"완벽한 제왕의 오브",
        "greater-exalted-orb":"상위 엑잘티드 오브","perfect-exalted-orb":"완벽한 엑잘티드 오브",
        "greater-chaos-orb":"상위 카오스 오브","perfect-chaos-orb":"완벽한 카오스 오브"
    ]
    static func asking(_ n:Double,_ currency:String) -> String {
        "\(units[currency] ?? currency) \(amount(n))개"
    }
}

private extension StatFilter {
    var bonus: String? {
        switch target {
        case let .equipment(id):
            return ["pdps":"물리 DPS","edps":"원소 DPS","dps":"DPS","spirit":"정신력",
                    "ar":"방어도","ev":"회피","es":"보호막"][id]
        case .stat: break
        }
        let name = label.lowercased()
        let labels = [
            ("additional arrow","추가 화살"),("additional projectile","추가 투사체"),
            ("to level of all projectile","투사체 레벨"),("to level of all","스킬 레벨"),
            ("damage with bow skills","활 피해"),("physical damage to attacks","공격 물리 피해"),
            ("fire damage to attacks","공격 화염 피해"),("cold damage to attacks","공격 냉기 피해"),
            ("lightning damage to attacks","공격 번개 피해"),("chaos damage to attacks","공격 카오스 피해"),
            ("attack speed","공격 속도"),("movement speed","이동 속도"),
            ("total maximum life","생명력"),("total elemental resistance","원소 저항"),
            ("chaos resistance","카오스 저항"),("critical hit chance","치명타 확률"),
            ("critical damage bonus","치명타 피해"),("to spirit","정신력"),
            ("projectile damage","투사체 피해"),("spell damage","주문 피해"),("cast speed","시전 속도")
        ]
        return labels.first(where:{name.contains($0.0)})?.1
    }
    var important: Bool {
        guard let bonus else {return false}
        if case .equipment = target {return weight>=8}
        return weight >= 6 || bonus.contains("피해")
    }
    var displayKR: String? {
        guard let bonus else {return nil}
        let suffix=label.contains("%") ? "%":""
        let prefix=label.contains("# to #") ? "평균 ":""
        return bonus+" "+prefix+StatFilter.fmt(rolled)+suffix
    }
}

extension DictionaryKR {
    func search(_ item:ParsedItem,scope:ListingScope = .instant) -> RareSearch {
        var query=RareQueryBuilder(data:data,margin:0.10,maxEnabled:4,status:scope.rawValue).build(item)
        if let white=redline.evaluate(item) {
            query.useBaseType=true;query.filters=[];query.margin=0
            query.useItemLevel=white.level != nil
            query.craft=RareSearch.CraftBase(quality:white.quality,sockets:white.sockets,
                                               corrupted:white.corrupted,mirrored:white.mirrored)
            return query
        }
        if item.unidentified {
            query.useBaseType=true
            query.filters=[]
            return query
        }
        for i in query.filters.indices {
            let f=query.filters[i]
            switch f.bonus {
            case "추가 화살", "추가 투사체":
                query.filters[i].weight=13
                // Identical tooltip text can describe implicit or explicit arrows.
                // Search alternative sources as a single OR condition, never all at once.
                if case .stat(let id)=f.target, let text=f.sources.first,
                   let match=data.matchStat(text),match.score == 1 {
                    let ids=match.stats.map(\.id).filter { $0 != id && $0.split(separator:".").last == id.split(separator:".").last }
                    query.alternatives[id]=Array(Set(ids)).sorted()
                }
            case "투사체 레벨", "스킬 레벨": query.filters[i].weight=12
            case "활 피해": query.filters[i].weight=10
            case "공격 속도": query.filters[i].weight=9
            case "공격 물리 피해","공격 화염 피해","공격 냉기 피해","공격 번개 피해","공격 카오스 피해":
                query.filters[i].weight=8
            default: break
            }
        }
        query.filters.sort { $0.weight == $1.weight ? $0.label < $1.label : $0.weight > $1.weight }
        for i in query.filters.indices {
            query.filters[i].enabled = (i<4 && query.filters[i].weight>=5) || (i==0 && query.filters[i].weight>=2)
        }
        if !query.filters.contains(where:\.enabled) {query.useBaseType=true}
        return query
    }
}

struct ReviewKR {
    var used = ""
    var issues = [String]()
    init(_ item:ParsedItem, _ search:RareSearch? = nil) {
        let p=item.properties
        if p["Name corrected"] != nil {issues.append("이름을 자동 보정했어요. 원래 이름을 확인하세요.")}
        if p["Stack mismatch"] != nil {issues.append("이름과 중첩 칸의 수량이 달라요. 수량을 확인하세요.")}
        if p["Stack row"] != nil && item.stackSize == nil {issues.append("묶음 수량을 못 읽어 1개 가격만 표시해요.")}
        if p["Single label"] != nil {issues.append("이름표만 보였어요. 소지품에서 설명창을 띄워 주세요.")}
        if item.unidentified {issues.append("미확인 장비라 옵션을 비교할 수 없어요.");return}
        guard let search else {return}
        if search.craft != nil {return}
        let enabled = search.filters.filter(\.enabled)
        let usedNames=enabled.compactMap(\.displayKR)
        if !usedNames.isEmpty {used="반영한 옵션  "+usedNames.joined(separator:" · ")}
        var missed=Set(p.keys.filter{$0.hasPrefix("Missed ")}.map {String($0.dropFirst(7))})
        for f in search.filters where !f.enabled && f.important {
            if let option=f.bonus {missed.insert(option)}
        }
        if ["weapon.bow","weapon.crossbow"].contains(item.category ?? "") &&
            !enabled.contains(where:{($0.bonus ?? "").hasSuffix("DPS")}) {missed.insert("무기 DPS")}
        for m in item.mods {
            let t=m.text.lowercased()
            if t.contains("additional arrow") && !enabled.contains(where:{$0.bonus=="추가 화살"}) {missed.insert("추가 화살")}
            if t.contains("damage with bow skills") && !enabled.contains(where:{$0.bonus=="활 피해"}) {missed.insert("활 피해")}
        }
        if !missed.isEmpty {issues.append("비교에서 빠짐  "+missed.sorted().joined(separator:" · "))}
        if enabled.isEmpty && p["Single label"] == nil {issues.append("같은 기본 장비의 호가만 확인했어요.")}
    }
}

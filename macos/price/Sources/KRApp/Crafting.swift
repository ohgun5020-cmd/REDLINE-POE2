import Foundation
import PoECore

enum ListingScope:String,CaseIterable {
    case instant="securable"
    case all="available"
    var label:String {self == .instant ? "즉시 구매만":"즉시 구매 + 직접 거래"}
    var summary:String {self == .instant ? "판매자 응답 없이 구매":"귓속말로 거래할 매물도 포함"}
    var explanation:String {
        self == .instant ? "판매자에게 연락하지 않고 상인에게 살 수 있는 매물만 비교해요."
                         : "즉시 구매 매물과 판매자에게 귓속말을 보내 만나서 거래하는 매물을 함께 비교해요."
    }
    var minimumTitle:String {self == .instant ? "즉시 구매 최저가":"두 방식 중 최저가"}
}
enum PriceChoice {
    case scope(ListingScope), quality(Int?), sockets(Int?), level(Int?), type(String)
}

// The class and base lists are compiled offline from the user's REDLINE filter.
// A tag is a reason to keep an item for inspection, never a fabricated market price.
struct Redline: Decodable {
    struct Rule: Decodable {
        let grade, reason:String
        let kinds,types:Set<String>
        let level,quality,sockets,area:Int
        func includes(_ base:String,_ kind:String)->Bool {
            (types.isEmpty || types.contains(base)) && (kinds.isEmpty || kinds.contains(kind))
        }
    }
    let rules:[Rule]
    let classes:[String:String]
    let unlisted:[String:String]
    init(folder:URL) throws {
        self=try JSONDecoder().decode(Self.self,from:Data(contentsOf:folder.appendingPathComponent("redline.json")))
        guard !rules.isEmpty,!classes.isEmpty else {throw CocoaError(.fileReadCorruptFile)}
    }
    func evaluate(_ item:ParsedItem)->WhiteBase? {
        guard item.rarity == .normal,!item.unidentified,let b=item.baseType,
              let kind=classes[b] ?? (unlisted[b] != nil ? "Other":nil) else {return nil}
        let candidates=rules.filter{$0.includes(b,kind)}
        let sockets=item.properties["Augment sockets"].flatMap(Int.init)
        let mirrored=item.properties["Mirrored"] != nil
        let isCraftable = !item.corrupted && !mirrored
        let rule=candidates.first {
            isCraftable && (item.itemLevel ?? 0) >= $0.level &&
            (item.quality ?? 0) >= $0.quality && (sockets ?? 0) >= $0.sockets
        }
        let extra=candidates.filter{$0.sockets>0}.map(\.sockets).min()
        let levelHint=candidates.compactMap { r->Int? in
            guard r.level>0, r.quality <= (item.quality ?? 0),
                  (sockets ?? r.sockets)>=r.sockets else{return nil}
            return r.level
        }.min()
        let hint = isCraftable && item.itemLevel == nil ? levelHint:nil
        return WhiteBase(base:b,rule:rule,level:item.itemLevel,quality:item.quality,sockets:sockets,
                         socketThreshold:extra,levelHint:hint,canCompare:unlisted[b]==nil,
                         corrupted:item.corrupted,mirrored:mirrored,canQuality:candidates.contains{$0.quality>0},
                         qualityUnclear:item.properties["Unknown Quality"] != nil)
    }
}

struct WhiteBase {
    let base:String
    let rule:Redline.Rule?
    let level,quality,sockets,socketThreshold,levelHint:Int?
    let canCompare,corrupted,mirrored,canQuality,qualityUnclear:Bool
    var unknownSockets:Bool {socketThreshold != nil && sockets==nil && !mirrored && !corrupted}
    var needsCheck:Bool {levelHint != nil || unknownSockets || qualityUnclear || !canCompare}
    var protect:Bool {rule != nil || needsCheck || mirrored || corrupted}
    var label:String {
        if let rule {return "REDLINE \(rule.grade)  ·  \(rule.reason)"}
        if !canCompare {return "REDLINE  ·  거래소 미등록 베이스"}
        if corrupted || mirrored {return "일반 장비  ·  "+(mirrored ? "복제됨":"타락")}
        if let levelHint {return "REDLINE  ·  레벨 \(levelHint)부터 확인"}
        if unknownSockets,let n=socketThreshold {return "홈 확인  ·  \(n)홈 이상 제작 후보"}
        return "동일 베이스  ·  일반 등급"
    }
    var criteria:String {
        var parts = ["일반"]
        if let level {parts.append("아이템 레벨 \(level)↑")} else {parts.append("레벨 미지정")}
        if let sockets,sockets>0 {parts.append("\(sockets)홈↑")}
        if let quality,quality>0 {parts.append("품질 \(quality)%↑")}
        if corrupted {parts.append("타락")}
        if mirrored {parts.append("복제")}
        return parts.joined(separator:" · ")
    }
    var hint:String {
        var clues=[String]()
        if levelHint != nil {clues.append("아이템 레벨")}
        if unknownSockets {clues.append("홈 수")}
        if qualityUnclear {clues.append("품질")}
        if !canCompare {return "거래소에서 같은 베이스를 확인할 수 없어요. 보관 후 확인하세요."}
        if !clues.isEmpty {return "미확인 조건  " + clues.joined(separator:" · ") + "\n위에서 선택하면 조건에 맞춰 다시 검색해요."}
        if rule != nil {return "제작용 흰템이에요. 팔기 전 같은 조건의 매물을 확인하세요."}
        if corrupted || mirrored {return "타락·복제 장비는 일반 제작 추천에서 제외해요."}
        return ""
    }
    func accepts(_ row:TradeListing)->Bool {
        guard row.baseType==base, row.rarity?.lowercased()=="normal",
              (row.corrupted ?? false)==corrupted, (row.mirrored ?? false)==mirrored else {return false}
        if let level,(row.itemLevel ?? 0)<level {return false}
        if let quality,(row.quality ?? 0)<quality {return false}
        if let sockets,(row.socketCount ?? 0)<sockets {return false}
        return true
    }
}

extension DictionaryKR {
    func readWhiteSpec(_ input:String)->ParsedItem? {
        guard let terms=EquipmentTerms.parse(input),
              var item=parse([OCRLine(text:terms.title,color:.white)]),redline.evaluate(item) != nil else{return nil}
        if let sockets=terms.sockets, sockets>0, let base=item.baseType,
           [" Ring"," Amulet"," Charm"," Flask"," Jewel"," Belt"," Quiver"].contains(where:base.hasSuffix) {return nil}
        item.itemLevel=terms.level
        item.quality=terms.quality
        if let sockets=terms.sockets {item.properties["Augment sockets"]=String(sockets)}
        return item
    }
}

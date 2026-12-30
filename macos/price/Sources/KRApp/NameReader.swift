import Foundation
import PoECore

/// Only canonical game identifiers are sent to the market. Do not log OCR text.
struct NameReader {
    let names, unique: [String:String]
    private let currency: Set<String>
    private let bases: [(key:String, value:String)]
    private let spellings: [Int:[Spelling]]
    private struct Spelling {
        let syllables: [Character]
        let id: String
        let isCurrency: Bool
        let jamo: [Unicode.Scalar]
    }

    init(_ table: DictionaryKR.Table, data: GameData) {
        func index(_ dictionary: [String:String]) -> [String:String] {
            var result = [String:String]()
            for (en, ko) in dictionary.sorted(by: { $0.key < $1.key }) where !ko.isEmpty {
                for title in [ko, en] { result[compactName(title)] = en }
            }
            return result
        }
        names = index(table.names)
        unique = index(table.unique)
        currency = data.currencyNames
        let equipment = data.baseCategories.filter {
            ["armour.", "weapon.", "accessory.", "jewel.", "flask."].contains(where: $0.value.hasPrefix)
        }
        bases = names.filter { $0.key.count >= 2 && equipment[$0.value] != nil }
            .map { ($0.key, $0.value) }.sorted { $0.0.count > $1.0.count }
        var byLength = [Int:[Spelling]]()
        for (en, kr) in table.names where data.currencyNames.contains(en) || equipment[en] != nil {
            let key = compactName(kr)
            guard key.count >= 4, key.first?.isASCII == false else {continue}
            byLength[key.count, default:[]].append(Spelling(syllables:Array(key), id:en, isCurrency:data.currencyNames.contains(en),
                jamo:Array(key.decomposedStringWithCanonicalMapping.unicodeScalars)))
        }
        spellings = byLength
    }

    struct Hit {
        let row: Int
        let id: String
        var quantity: Int?
        var corrected = false
    }

    /// Accept exactly one jamo edit, never the nearest of several possible names.
    private static func near(_ x:[Unicode.Scalar], _ y:[Unicode.Scalar]) -> Bool {
        if x.count == y.count { return zip(x,y).lazy.filter { $0 != $1 }.prefix(2).count == 1 }
        if abs(x.count - y.count) != 1 { return false }
        let (a,b) = x.count < y.count ? (x,y) : (y,x)
        var n = 0
        while n<a.count && a[n]==b[n] { n += 1 }
        return a[n...].elementsEqual(b[(n+1)...])
    }

    /// A short base such as 포대 활 must be a whole word or an unambiguous suffix.
    /// Matching the longest base prevents e.g. an upgraded base collapsing to its short form.
    private func contained(_ text: String) -> String? {
        let key = compactName(text)
        guard key.count <= 50, !text.contains("%"), !key.contains(where:\.isNumber) else {return nil}
        let words = text.split { !$0.isLetter }.map { compactName(String($0)) }
        let suffixes = Set(words.indices.map { words[$0...].joined() })
        var result: String?
        var size = 0
        for (k, id) in bases {
            if size > 0 && k.count < size {break}
            guard key.contains(k) else {continue}
            let boundary = words.contains(k) || suffixes.contains(k)
            guard boundary || (k.count >= 3 && key.hasSuffix(k)) || (k.count >= 4 && key.hasPrefix(k)) else {continue}
            if let result, result != id {return nil}
            result = id
            size = k.count
        }
        return result
    }

    private static let stackTitle = try! NSRegularExpression(pattern:
        #"^(?:(?:[xX×]\s*)?(\d{1,5})\s*(?:개|[xX×])?\s*)?([^\d]+?)(?:\s*(?:[xX×]\s*)?(\d{1,5})\s*개?)?$"#)
    static func parts(_ text:String) -> (String,Int?) {
        let ns = text as NSString
        guard let m = stackTitle.firstMatch(in:text,range:NSRange(location:0,length:ns.length)) else {return (text,nil)}
        let digits = [1,3].compactMap { i -> Int? in
            guard m.range(at:i).location != NSNotFound else {return nil}
            return Int(ns.substring(with:m.range(at:i)))
        }
        guard digits.count == 1, let n = digits.first, (1...50000).contains(n) else {return (text,nil)}
        return (ns.substring(with:m.range(at:2)),n)
    }

    func resolve(_ rows: [(String,TextColor)]) -> Hit? {
        let head = rows.prefix(5)
        for (i,row) in head.enumerated() {
            if let id = names[compactName(row.0)] {return Hit(row:i,id:id)}
            let (text,n) = Self.parts(row.0)
            if let n, let id = names[compactName(text)], currency.contains(id) {
                return Hit(row:i,id:id,quantity:n)
            }
        }
        for (i,row) in head.prefix(3).enumerated() where row.1 == .magic || row.1 == .rare {
            if let id = contained(row.0) {return Hit(row:i,id:id)}
        }
        let stackHint = rows.contains { $0.0.contains("중첩") || $0.0.lowercased().contains("stack size") }
        for (i,row) in head.prefix(2).enumerated() {
            let (text, count) = Self.parts(row.0)
            let key = compactName(text)
            let isCurrency = row.1 == .currency || stackHint
            guard isCurrency || [.magic,.rare,.white].contains(row.1),
                let candidates = spellings[key.count], key.count <= 25 else {continue}
            let chars = Array(key), jamos = Array(key.decomposedStringWithCanonicalMapping.unicodeScalars)
            let hits = candidates.filter { candidate in
                candidate.isCurrency == isCurrency &&
                zip(chars,candidate.syllables).lazy.filter { $0 != $1 }.prefix(2).count == 1 &&
                Self.near(jamos,candidate.jamo)
            }
            if hits.count == 1 {
                return Hit(row:i,id:hits[0].id,quantity:isCurrency ? count:nil,corrected:true)
            }
        }
        return nil
    }
}

extension DictionaryKR {
    func manualLookup(_ s:String) -> ParsedItem? {
        if let gear=readWhiteSpec(s) {return gear}
        if EquipmentTerms.includesCondition(s) && !compactName(s).hasPrefix("미가공") && !compactName(s).hasPrefix("uncut") {return nil}
        if let v=s.range(of:" ") {
            let first=String(s[..<v.lowerBound])
            let second=String(s[v.upperBound...])
            if let u=parse([OCRLine(text:first),OCRLine(text:second)]),u.rarity == .unique,u.baseType != nil,
               compactName(translated(u.baseType!))==compactName(second) || compactName(u.baseType!)==compactName(second) {return u}
        }
        let (text,n) = NameReader.parts(TextUtil.clean(s))
        let aliases = ["엑잘":"Exalted Orb","엑잘티드":"Exalted Orb","엑잘오브":"Exalted Orb","ex":"Exalted Orb",
                       "제왕":"Regal Orb","리갈":"Regal Orb","regal":"Regal Orb",
                       "신성":"Divine Orb","디바인":"Divine Orb","딥":"Divine Orb","div":"Divine Orb",
                       "카오스":"Chaos Orb","카옵":"Chaos Orb","바알":"Vaal Orb","소멸":"Orb of Annulment",
                       "연금":"Orb of Alchemy","진화":"Orb of Transmutation","확장":"Orb of Augmentation"]
        if let canonical = aliases[compactName(text)] {
            var item = parse([OCRLine(text:canonical)])
            item?.stackSize = n
            return item
        }
        return parse([OCRLine(text:s)])
    }
}

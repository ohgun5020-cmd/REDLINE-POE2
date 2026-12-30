import Foundation

struct EquipmentTerms {
    let title: String
    let level: Int?
    let quality: Int?
    let sockets: Int?

    private static let matcher = try! NSRegularExpression(
        pattern: #"(?i)(?:아이템\s*레벨|item\s*level|\bilvl|\bi(?=\s*\d))\s*:?\s*([+-]?\d+(?:\.\d+)?)|([+-]?\d+(?:\.\d+)?)\s*(레벨|렙|홈|소켓|sockets?\b|levels?\b|lvl\b)|(?:퀄리티|품질|quality)?\s*\+?(-?\d+(?:\.\d+)?)\s*%"#)

    static func parse(_ input: String) -> EquipmentTerms? {
        guard input.count <= 512 else { return nil }
        let text = input.precomposedStringWithCompatibilityMapping as NSString
        let range = NSRange(location: 0, length: text.length)
        let matches = matcher.matches(in: text as String, range: range)
        guard !matches.isEmpty else { return nil }
        var quality: Int?, level: Int?, sockets: Int?
        for m in matches {
            func part(_ index: Int) -> String {
                let r=m.range(at: index)
                return r.location == NSNotFound ? "" : text.substring(with: r).lowercased()
            }
            let raw = part(1)+part(2)+part(4)
            guard raw.allSatisfy(\.isNumber), let n = Int(raw) else { return nil }
            if !part(4).isEmpty {
                guard (0...40).contains(n), quality == nil || quality == n else {return nil}
                quality=n
            } else if ["홈","소켓","sockets","socket"].contains(part(3)) {
                guard (0...6).contains(n), sockets == nil || sockets == n else {return nil}
                sockets=n
            } else {
                guard (1...100).contains(n), level == nil || level == n else {return nil}
                level=n
            }
        }
        let name=matcher.stringByReplacingMatches(in:text as String,range:range,withTemplate:" ")
            .split(whereSeparator:\.isWhitespace).joined(separator:" ")
        guard !name.isEmpty else {return nil}
        return EquipmentTerms(title:name,level:level,quality:quality,sockets:sockets)
    }

    static func includesCondition(_ input: String) -> Bool {
        let s=input.precomposedStringWithCompatibilityMapping
        return matcher.firstMatch(in:s,range:NSRange(s.startIndex...,in:s)) != nil
    }
}

struct ComparisonSample {
    let sorted: [Double]
    init(_ values: [Double]) {sorted=values.filter{$0.isFinite && $0>0}.sorted()}
    var few: Bool {sorted.count<3}
    var gap: Bool {sorted.count>1 && sorted[1] >= sorted[0]*3 - sorted[1].ulp*4}
    var median: Double? {
        let n=sorted.count, i=n/2
        guard n>0 else {return nil}
        return n%2==1 ? sorted[i] : sorted[i-1]+(sorted[i]-sorted[i-1])/2
    }
}

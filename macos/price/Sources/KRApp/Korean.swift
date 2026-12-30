import Foundation
import PoECore

func compactName(_ s: String) -> String {
    String(s.precomposedStringWithCompatibilityMapping.lowercased().filter { $0.isLetter || $0.isNumber })
}

/// The menu and network code only see game data identifiers. OCR strings stay in memory.
final class DictionaryKR: @unchecked Sendable {
    struct Table: Decodable {
        var names: [String:String]
        var unique: [String:String]
        var stats: [String:String]
    }
    let data: GameData
    let redline:Redline
    private let table: Table
    private let stats: [String:String]
    private let reader: NameReader
    private let alternatives:[String:[String]]
    static func modKey(_ s: String) -> String {
        TextUtil.templateKey(s.precomposedStringWithCompatibilityMapping).replacingOccurrences(of:" ", with:"")
    }
    init(_ folder: URL) throws {
        data = try GameData(directory:folder)
        redline=try Redline(folder:folder)
        var local=try JSONDecoder().decode(Table.self, from:Data(contentsOf:folder.appendingPathComponent("korean.json")))
        local.names.merge(redline.unlisted,uniquingKeysWith:{a,_ in a})
        table=local
        alternatives=Dictionary(grouping:local.names.keys,by:{compactName(local.names[$0]!)}).filter{$0.value.count>1}.mapValues{$0.sorted()}
        reader = NameReader(table,data:data)
        stats = Dictionary(table.stats.sorted(by: {$0.key<$1.key}).map { (Self.modKey($0.key), $0.value) }, uniquingKeysWith:{a,_ in a})
    }

    func translated(_ base:String)->String {table.names[base] ?? base}
    func variants(_ item:ParsedItem)->[String] {
        if let key=item.properties["Ambiguous type"] {return alternatives[key] ?? []}
        guard item.rarity == .unique,let u=item.name,let choices=data.uniqueBases[u] else{return []}
        let options=Array(Set(choices)).sorted()
        return options.count>1 ? options:[]
    }
    func title(_ item: ParsedItem) -> String {
        if let u = item.name, item.rarity == .unique {
            let title=table.unique[u] ?? u
            if let b=item.baseType, !variants(item).isEmpty {return title + " · " + translated(b)}
            return title
        }
        guard let b = item.baseType else { return "아이템" }
        let title = table.names[b] ?? b
        if item.unidentified { return "미확인 · " + title }
        if item.rarity == .rare { return "희귀 · " + title }
        return title
    }

    private func mod(_ s: String, color:TextColor) -> ModLine? {
        let numbers = TextUtil.numbers(in:s.replacingOccurrences(of:#"(?<=\d)\s*-\s*(?=\d)"#,with:"~",options:.regularExpression))
        guard !numbers.isEmpty, numbers.count <= 5, numbers.allSatisfy({ abs($0) < 10_000_000 }) else { return nil }
        let kind: ModKind
        switch color {
        case .desecrated: kind = .desecrated
        case .fractured: kind = .fractured
        case .enchant: kind = .enchant
        default: kind = .explicit
        }
        let normalized = s.replacingOccurrences(of:"～",with:"~")
        let t = stats[Self.modKey(normalized)] ?? stats[Self.modKey(normalized.replacingOccurrences(of:#"(?<=\d)\s*-\s*(?=\d)"#,with:"~",options:.regularExpression))]
        guard let template = t else {
            guard s.first(where:\.isLetter)?.isASCII == true,
                let exact = data.matchStat(s), exact.score == 1 else {return nil}
            return ModLine(text:s,kind:kind,values:numbers)
        }
        let parts = template.components(separatedBy:"#")
        guard parts.count == numbers.count+1 else { return nil }
        var result = parts[0]
        for (i,n) in numbers.enumerated() { result += StatFilter.fmt(n) + parts[i+1] }
        return ModLine(text:result,kind:kind,values:numbers)
    }

    private let properties = ["에너지보호막":"Energy Shield","방어도":"Armour","회피":"Evasion Rating","회피수치":"Evasion Rating","정신력":"Spirit","초당공격횟수":"Attacks per Second","물리피해":"Physical Damage","원소피해":"Elemental Damage","화염피해":"Fire Damage","냉기피해":"Cold Damage","번개피해":"Lightning Damage","카오스피해":"Chaos Damage"]

    private func isOptionText(_ key:String) -> Bool {
        !["요구","아이템레벨","레벨","설명","능력치","스킬을","재사용","소모"].contains(where:key.hasPrefix)
    }
    private func addUnread(_ type:String, to item: inout ParsedItem) {
        item.properties["Missed " + type] = "yes"
    }
    static func importantKorean(_ s:String) -> String? {
        if s.contains("화살") && (s.contains("발사") || s.contains("추가")) {return "추가 화살"}
        if s.contains("스킬레벨") {return "스킬 레벨"}
        if s.contains("활스킬") && s.contains("피해") {return "활 피해"}
        if s.contains("공격시") && s.contains("피해") {return "공격 피해"}
        if s.contains("이동속도") {return "이동 속도"}
        if s.contains("공격속도") {return "공격 속도"}
        if s.contains("생명력최대치") {return "생명력"}
        if s.contains("저항") && !s.contains("관통") {return "저항"}
        return nil
    }

    /// The separator is often dropped by Vision. A property must end in a number
    /// or damage range so that a modifier cannot turn into a weapon property.
    private func property(_ s:String) -> (String,String)? {
        guard let split = s.firstIndex(where:\.isNumber) else {return nil}
        let label = compactName(String(s[..<split]))
        guard let name = properties[label] ?? properties.values.first(where:{compactName($0)==label}) else {return nil}
        var value = String(s[split...]).replacingOccurrences(of:"~",with:"-")
        guard value.allSatisfy({$0.isNumber || " .,–-".contains($0)}) else {return nil}
        if name == "Attacks per Second" {
            value = value.replacingOccurrences(of:" ",with:"").replacingOccurrences(of:",",with:".")
            guard let aps = Double(value), (0.1...8).contains(aps) else {return nil}
        }
        if name.hasSuffix("Damage") && !value.contains("-") {return nil}
        return (name,value)
    }

    func parse(_ lines: [OCRLine]) -> ParsedItem? {
        var rows = lines.filter { !$0.text.isEmpty }.map { ($0.text.precomposedStringWithCompatibilityMapping, $0.color) }
        guard !rows.isEmpty else { return nil }
        // Vision can return a separate numeric fragment after a property label.
        for i in rows.indices.dropFirst().reversed() {
            if (rows[i-1].0.hasSuffix(":") || properties[compactName(rows[i-1].0)] != nil),
               rows[i].0.first?.isNumber == true {
                rows[i-1].0 += rows[i].0
                rows.remove(at:i)
            }
        }
        let unique = reader.unique, names = reader.names
        let head = rows.prefix(5).map { (compactName($0.0),$0.1) }
        var item = ParsedItem()
        var offset = 0
        if let i = head.firstIndex(where: {unique[$0.0] != nil && !($0.1 == .gem && names[$0.0] != nil)}), let u = unique[head[i].0],
           let options = data.uniqueBases[u] {
            item.rarity = .unique
            item.name = u
            item.baseType = head.dropFirst(i+1).compactMap{names[$0.0]}.first(where:options.contains)
            if item.baseType == nil, Set(options).count == 1 { item.baseType = options.first }
            offset = i
        } else {
            guard let hit = reader.resolve(rows) else {return nil}
            let i = hit.row, b = hit.id
            if hit.corrected {item.properties["Name corrected"] = "yes"}
            if let k=table.names[b].map(compactName), alternatives[k] != nil, head[i].0 != compactName(b) {
                item.properties["Ambiguous type"]=k
            }
            item.stackSize = hit.quantity
            offset = i
            item.baseType = b
            let color = head[i].1
            if data.currencyNames.contains(b) || b.hasPrefix("Uncut ") {item.rarity = .currency}
            else if data.gemNames.contains(b) {item.rarity = .gem}
            else if color == .unique || (i > 0 && head[i-1].1 == .unique) { return nil } // avoid a base-only price for an unreadable unique
            else if color == .rare || (i>0 && head[i-1].1 == .rare) { item.rarity = .rare }
            else { item.rarity = color == .magic ? .magic : .normal }
        }
        if let base = item.baseType {item.category = data.category(forBase:base)}
        for (row,color) in rows.dropFirst(offset + 1) {
            let s = TextUtil.clean(row)
            let key = compactName(s)
            let ns = TextUtil.numbers(in:s).filter { $0.isFinite && $0 > 0 && $0 < 1000000 }.map{Int($0)}
            if key == "타락" || key == "corrupted" {item.corrupted = true; continue}
            if ["복제","복제됨","미러됨","mirrored"].contains(key) {item.properties["Mirrored"]="yes";continue}
            if item.rarity == .normal {
                if key.range(of:#"^(?:룬홈|홈|홈개수|홈수|소켓|소켓수|장착홈|sockets|runesockets|augmentsockets)[0-6]$|^[0-6](?:홈|소켓|sockets)$"#,options:.regularExpression) != nil,
                   let number=key.first(where:\.isNumber) {item.properties["Augment sockets"]=String(number);continue}
                if ["퀄리티","품질","quality"].contains(where:key.hasPrefix) && (ns.isEmpty || ns[0]>40) {
                    item.properties["Unknown Quality"]="yes"; continue
                }
            }
            if key.hasPrefix("미확인") || key.hasPrefix("unidentified") {
                item.unidentified = true
                if let n = ns.first, n <= 5 {item.properties["Unidentified Tier"] = String(n)}
                continue
            }
            if item.rarity == .currency, key.hasPrefix("중첩") || key.hasPrefix("stacksize") {
                item.properties["Stack row"] = "yes"
            }
            if !item.unidentified, [.magic,.rare,.normal].contains(item.rarity), isOptionText(key),
               !s.contains(where:\.isNumber), let type = Self.importantKorean(key) {
                addUnread(type,to:&item)
            }
            guard let n = ns.first else {continue}
            if key.hasPrefix("아이템레벨") || key.hasPrefix("itemlevel") {if n<=100 {item.itemLevel=n}; continue}
            if key.hasPrefix("퀄리티") || key.hasPrefix("품질") || key.hasPrefix("quality") {if n<=100 {item.quality=n}; continue}
            if item.rarity == .currency && s.contains("/") && ns.count == 2 && n<=ns[1] {
                if let old = item.stackSize, old != n {item.properties["Stack mismatch"] = "yes"}
                item.stackSize = n; item.maxStackSize = ns[1]; continue
            }
            if (item.rarity == .gem || item.baseType?.hasPrefix("Uncut ") == true),
               (key.hasPrefix("레벨") || key.hasSuffix("레벨") || key.hasPrefix("level") || key.hasPrefix("젬레벨")), n<=40 {
                item.gemLevel = n; continue
            }
            if let (name,value) = property(s) {
                item.properties[name] = value; continue
            }
            if let m = mod(s,color:color) {item.mods.append(m)}
            else if isOptionText(key), let type = Self.importantKorean(key) {addUnread(type,to:&item)}
        }
        if let b = item.baseType, b.hasPrefix("Uncut "), let n = item.gemLevel, table.names["\(b) (Level \(n))"] != nil {
            item.baseType = "\(b) (Level \(n))"
        }
        return item
    }
}

import Vision
import CoreImage
extension DictionaryKR {
    private static let ci = CIContext(options:[.cacheIntermediates:false])

    /// Reuse the single captured frame. Recover a title when Vision saw the
    /// body but the bright ornate frame caused the clustering pass to skip it.
    func withHeader(_ result: TooltipReader.Result) -> [OCRLine] {
        let body = result.lines
        guard let first = body.first, body.count >= 2 else {return body}
        let centers = body.map(\.rect.midX).sorted()
        let x = centers[centers.count/2], h = max(14,first.rect.height)
        let above = result.allLines.filter { line in
            let r = line.rect
            return r.maxY <= first.rect.minY+2 && first.rect.minY-r.maxY <= h*5 &&
                abs(r.midX-x) < h*1.8 && r.height > 0.65*h && r.height < 2.1*h &&
                (line.background ?? 0) <= 135 && [.white,.magic,.rare,.currency,.gem,.unique].contains(line.color)
        }.sorted { $0.rect.minY < $1.rect.minY }
        return Array(above.suffix(2)) + body
    }

    /// Zoom and increase contrast around only this tooltip. The second pass is
    /// bounded and is never allowed to overwrite a different recognised item.
    private func focused(_ image:CGImage, cursor:CGPoint, result:TooltipReader.Result) throws -> (ParsedItem,CGFloat)? {
        let bounds = CGRect(x:0,y:0,width:image.width,height:image.height)
        let r = result.tooltipRect
        let region: CGRect
        if !r.isNull, result.lines.count >= 2, r.width > 65,
           r.insetBy(dx:-bounds.width*0.27,dy:-bounds.height*0.39).contains(cursor) {
            let pad = max(24,min(60,result.lines[0].rect.height))
            region = r.insetBy(dx:-max(pad*4,(bounds.width*0.24-r.width)/2), dy:-pad*6)
        } else {
            region = CGRect(x:cursor.x-bounds.width*0.34,y:cursor.y-bounds.height*0.56,
                            width:bounds.width*0.68,height:bounds.height*1.12)
        }
        let box = bounds.intersection(region.integral)
        guard box.width > 60, box.height > 40, let crop=image.cropping(to:box) else {return nil}
        let scale = min(2.1,2200/box.width,2500/box.height)
        let enhanced = CIImage(cgImage:crop).applyingFilter("CIColorControls",parameters:[
            kCIInputContrastKey:1.32,kCIInputBrightnessKey:0.04
        ]).transformed(by:CGAffineTransform(scaleX:scale,y:scale))
        guard let frame=Self.ci.createCGImage(enhanced,from:enhanced.extent) else {return nil}
        let point=CGPoint(x:(cursor.x-box.minX)*scale,y:(cursor.y-box.minY)*scale)
        let pass=try TooltipReader.read(image:frame,cursor:point)
        guard !pass.tooltipRect.isNull, pass.lines.count >= 2,
              let item=parse(withHeader(pass)) ?? parse(pass.lines) else {return nil}
        return (item,box.minX+pass.tooltipRect.midX/scale)
    }

    private func completeness(_ item:ParsedItem) -> Int {
        let counted=item.properties.keys.filter{!$0.hasPrefix("Missed ") && $0 != "Name corrected"}.count
        let equipmentBonus=(item.itemLevel == nil ? 0:3) + (item.quality == nil ? 0:2)
        return equipmentBonus + item.mods.count*3 + counted + (item.stackSize == nil ? 0:5) +
            (item.properties["Attacks per Second"] == nil ? 0:3)
    }


    /// Re-read an ambiguous stack fraction in the same frame, in a numeric context.
    func read(_ pic:CGImage, cursor:CGPoint) throws -> (item:ParsedItem?, center:CGFloat?) {
        let result = try TooltipReader.read(image:pic,cursor:cursor)
        let lines = result.lines
        try Task.checkCancellation()
        var picked = parse(lines)
        if picked == nil { picked = parse(withHeader(result)) }
        var center = result.tooltipRect.isNull ? nil : result.tooltipRect.midX
        let bow = ["weapon.bow","weapon.crossbow"].contains(picked?.category ?? "")
        let needsBase = picked.map { $0.rarity == .unique && $0.baseType == nil } ?? false
        let retry = picked == nil || needsBase || (bow && picked?.properties["Attacks per Second"] == nil) ||
            (picked?.rarity == .rare && picked?.mods.isEmpty == true && picked?.unidentified == false) ||
            (picked?.properties.keys.contains(where:{$0.hasPrefix("Missed ")}) == true)
        if retry, let (candidate,x) = try? focused(pic,cursor:cursor,result:result) {
            try Task.checkCancellation()
            if picked.map({ old in
                (old.baseType == candidate.baseType || (needsBase && candidate.baseType != nil)) && old.name == candidate.name && old.rarity == candidate.rarity &&
                    old.unidentified == candidate.unidentified && old.corrupted == candidate.corrupted &&
                    (completeness(candidate) > completeness(old) || (needsBase && candidate.baseType != nil))
            }) ?? true {
                picked=candidate
                center=x
            }
        }
        guard var item=picked else {return (nil,nil)}
        if lines.count < 2, !retry, item.category != nil {
            item.properties["Single label"]="yes"
        }
        if item.rarity == .currency && item.stackSize == nil,
           let row = lines.first(where: { $0.text.contains("/") && ($0.text.contains("중첩") || $0.text.contains("개수") || $0.text.contains("크기")) }),
           let crop = pic.cropping(to:row.rect.insetBy(dx:-24,dy:-16).integral) {
            let r = VNRecognizeTextRequest()
            r.recognitionLevel = .fast
            r.recognitionLanguages = ["en-US"]
            r.usesLanguageCorrection = false
            guard let ctx=CGContext(data:nil,width:crop.width*3,height:crop.height*3,bitsPerComponent:8,bytesPerRow:crop.width*12,space:CGColorSpaceCreateDeviceRGB(),bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue) else {return (item,center)}
            ctx.interpolationQuality = .high
            ctx.draw(crop,in:CGRect(x:0,y:0,width:ctx.width,height:ctx.height))
            try? VNImageRequestHandler(cgImage:ctx.makeImage() ?? crop).perform([r])
            for o in r.results ?? [] {
                guard var t = o.topCandidates(1).first?.string else { continue }
                // Only restore a lost slash when the Korean pass saw it and both passes agree on capacity.
                if !t.contains("/"), let limit=row.text.split(separator:"/").last.flatMap({Int($0.trimmingCharacters(in:.whitespaces))}), limit >= 10 {
                    let suffix="1" + String(limit)
                    if t.hasSuffix(suffix) { t = String(t.dropLast(suffix.count)) + "/" + String(limit) }
                }
                guard let range = t.range(of:#"[0-9]{1,5}\s*/\s*[0-9]{1,5}\s*$"#, options:.regularExpression) else {continue}
                let a = TextUtil.numbers(in:String(t[range])).map{Int($0)}
                if a.count == 2 && a[0]>0 && a[0]<=a[1] && a[1]<=50000 {
                    item.stackSize=a[0]; item.maxStackSize=a[1]; break
                }
            }
        }
        return (item,center)
    }
}

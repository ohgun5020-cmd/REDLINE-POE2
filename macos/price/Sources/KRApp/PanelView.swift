import SwiftUI
import PoECore

struct Card {
    var title = "아이템 확인 중"
    var headline = "설명을 읽고 있어요"
    var details = ""
    var source = ""
    var notice = ""
    var url: URL?
    var rarity = Rarity.unknown
    var busy = true
    var tier: Tier?
    var basis = ""
    var used = ""
    var hasQuote = false
    var white: WhiteBase?
    var scope: ListingScope?
    var listedPrice:String?
    var matchingSearch:Data?
    var otherMinimum:String?
    var canSearchByName=false
    // Called only on a scope switch for the current item. A relaxed query
    // must never be displayed alongside a stricter one as if they matched.
    mutating func compareWith(_ previous:Card) {
        guard let scope, let other=previous.scope, scope != other,
              let matchingSearch, matchingSearch==previous.matchingSearch,
              let price=previous.listedPrice, listedPrice != nil, title==previous.title else{return}
        otherMinimum = other.minimumTitle + "   " + price
    }
    var variants: [(id:String,name:String)] = []
    var currencyTrade=false
    var protect:Bool {white?.protect == true && tier == nil}
    var actionText: String {
        if currencyTrade {return (tier?.rawValue ?? "시세 확인") + " : 화폐거래용"}
        if protect {return "보관 후 확인"}
        if !variants.isEmpty && tier == nil {return "베이스 확인"}
        if rarity == .unique && tier == .normal {return "노멀 : 옵션 확인"}
        switch tier {
        case .great: return "그레이트 : 거래소용"
        case .good: return "굿 : 창고용"
        case .normal: return "노멀 : 상점판매용"
        case nil: return "판단 보류"
        }
    }
    var tierIcon: String {
        if currencyTrade {return "arrow.left.arrow.right.circle.fill"}
        if protect {return "shield.lefthalf.filled"}
        if rarity == .unique && tier == .normal {return "magnifyingglass"}
        switch tier {
        case .great: return "star.fill"
        case .good: return "archivebox.fill"
        case .normal: return "bag"
        case nil: return "exclamationmark.triangle.fill"
        }
    }
    var tierColor: Color {
        if protect {return Color(red:1,green:0.82,blue:0.41)}
        if currencyTrade && tier == .normal {return Color(red:0.60,green:0.82,blue:0.99)}
        switch tier {
        case .great: return Color(red:1,green:0.86,blue:0.35)
        case .good: return Color(red:0.40,green:0.98,blue:0.83)
        case .normal: return Color(red:0.68,green:0.73,blue:0.78)
        case nil: return Color(red:1,green:0.74,blue:0.60)
        }
    }
    var border: Color {
        if tier == .normal {return tierColor.opacity(0.22)}
        if tier == .great {return tierColor}
        return tint.opacity(tier == .good ? 0.85 : 0.50)
    }
    var tint: Color {
        if tier != nil {return tierColor}
        switch rarity {
        case .rare: return Color(red:1,green:0.85,blue:0.36)
        case .unique: return Color(red:1,green:0.60,blue:0.32)
        default: return Color(red:0.45,green:0.91,blue:0.84)
        }
    }
}

@MainActor final class PanelModel: ObservableObject {
    @Published var card = Card() {didSet {if picker != nil {picker=nil}}}
    @Published var picker:String?
    @Published var league = ""
    var close: () -> Void = {}
    var searchByName: () -> Void = {}
    var choose: (PriceChoice) -> Void = {_ in}
}
private extension ListingScope {
    var color:Color { self == .instant ? Color(red:0.39,green:0.97,blue:0.83) : Color(red:0.98,green:0.79,blue:0.43) }
}
private struct ScopePicker: View {
    let current:ListingScope
    let choose:(PriceChoice)->Void
    var body: some View {
        VStack(alignment:.leading,spacing:6) {
            HStack {
                Text("최저가 비교 범위").font(.system(size:13,weight:.bold))
                Spacer()
                Text("시세만 조회해요").font(.system(size:11.5)).foregroundStyle(.white.opacity(0.74))
            }
            HStack(spacing:7) {
                ForEach(ListingScope.allCases,id:\.rawValue) { option in
                    let selected = current == option
                    Button {if !selected {choose(.scope(option))}} label:{
                        VStack(spacing:4) {
                            HStack(spacing:4) {
                                Image(systemName:selected ? "checkmark.circle.fill":"circle")
                                Text(option.label)
                            }
                            .font(.system(size:13.5,weight:.bold))
                            .foregroundStyle(selected ? option.color : .white.opacity(0.92))
                            Text(option.summary).font(.system(size:11.8,weight:.medium))
                                .foregroundStyle(.white.opacity(selected ? 0.95:0.78))
                        }
                        .lineLimit(1).minimumScaleFactor(0.9)
                        .frame(maxWidth:.infinity).padding(.vertical,8)
                        .background(selected ? option.color.opacity(0.14):Color.white.opacity(0.04),in:RoundedRectangle(cornerRadius:8))
                        .overlay(RoundedRectangle(cornerRadius:8).strokeBorder(selected ? option.color : .white.opacity(0.22),lineWidth:selected ? 1.6:1))
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    .help(option.explanation)
                    .accessibilityLabel(option.label)
                    .accessibilityValue(selected ? "선택됨":"선택 안 됨")
                    .accessibilityHint(option.explanation)
                }
            }
        }
    }
}
private struct FilterAdjustments: View {
    let c: Card
    let choose:(PriceChoice)->Void
    @Binding var picker:String?
    private func chip(_ name:String,selected:Bool=false,icon:String?=nil) -> some View {
        HStack(spacing:4) {
            if let icon {Image(systemName:icon)}
            Text(name).lineLimit(1).minimumScaleFactor(0.86)
        }
        .font(.system(size:12,weight:.semibold))
        .foregroundStyle(selected ? Color(red:0.44,green:0.96,blue:0.84):Color.white.opacity(0.82))
        .padding(.horizontal,9).padding(.vertical,5)
        .background(selected ? Color.mint.opacity(0.16):Color.white.opacity(0.07),in:RoundedRectangle(cornerRadius:6))
    }
    private func toggle(_ key:String,_ label:String,attention:Bool=false)->some View {
        Button {picker=picker==key ? nil:key} label:{
            chip(label,selected:attention || picker==key,icon:picker==key ? "chevron.up":"chevron.down")
        }.buttonStyle(.plain)
    }
    private func number(_ n:Int?,_ title:String,_ field:String)->some View {
        Button {
            picker=nil
            switch field {
            case "level":choose(.level(n))
            case "quality":choose(.quality(n))
            default:choose(.sockets(n))
            }
        } label:{chip(title)}.buttonStyle(.plain)
    }
    private func row(_ values:[Int],_ name:String,_ suffix:String="")->some View {
        HStack(spacing:5){
            ForEach(values,id:\.self){v in number(v,"\(v)"+suffix,name)}
        }
    }
    @ViewBuilder private func controls(_ gear:WhiteBase)->some View {
        HStack(spacing:6) {
            toggle("level",gear.level.map{"레벨 \($0)↑"} ?? "레벨 선택",attention:gear.levelHint != nil)
            if gear.socketThreshold != nil {
                toggle("sockets",gear.sockets.map{"\($0)홈↑"} ?? "홈 선택",attention:gear.unknownSockets)
            }
            if gear.canQuality {
                toggle("quality",gear.quality.map{"품질 \($0)%↑"} ?? "품질 선택")
            }
        }
        if let picker {
            VStack(alignment:.leading,spacing:5){
                switch picker {
                case "sockets":
                    HStack(spacing:5){number(nil,"미지정","sockets");row([1,2,3,4],"sockets","홈")}
                case "level":
                    HStack(spacing:5){number(nil,"미지정","level");row([75,79,80,81,82],"level")}
                    HStack(spacing:5){row([83,84,85,86],"level");toggle("ranges","다른 레벨")}
                case "ranges":
                    ForEach([1,31,61,91],id:\.self){lo in
                        HStack(spacing:5) {
                            ForEach(Array(stride(from:lo,through:min(91,lo+20),by:10)),id:\.self){i in
                                toggle("range\(i)","\(i)~\(i+9)")
                            }
                        }
                    }
                case "quality":
                    HStack(spacing:5){number(nil,"미지정","quality");row([18,20,21,22,23],"quality","%")}
                    row([24,25,26,27,28,29,30],"quality","%")
                default:
                    if let lo=Int(picker.dropFirst(5)){
                        row(Array(lo..<(lo+5)),"level")
                        row(Array((lo+5)..<(lo+10)),"level")
                    }
                }
            }.padding(.vertical,1)
        }
    }
    var body:some View {
        if let s=c.scope, c.variants.isEmpty || c.hasQuote || c.url != nil {
            ScopePicker(current:s,choose:choose)
        }
        if !c.variants.isEmpty {
            VStack(alignment:.leading,spacing:5) {
                ForEach(Array(stride(from:0,to:min(c.variants.count,6),by:2)),id:\.self) { i in
                    HStack(spacing:6) {
                        ForEach(Array(c.variants.dropFirst(i).prefix(2)),id:\.id) { v in
                            Button {choose(.type(v.id))} label:{chip(v.name,selected:c.title.hasSuffix(" · "+v.name))}.buttonStyle(.plain)
                        }
                    }
                }
            }
        }
        if let gear=c.white {
            HStack(spacing:6) {
                Image(systemName:gear.rule?.grade=="SSS" ? "star.fill":"hammer.fill")
                Text(gear.label).lineLimit(2)
            }.font(.system(size:14,weight:.bold)).foregroundStyle(Color(red:1,green:0.83,blue:0.44))
            if gear.canCompare {controls(gear)}
        }
    }
}
struct PanelView: View {
    @ObservedObject var model: PanelModel
    var body: some View {
        let c = model.card
        VStack(alignment: .leading,spacing:10) {
            HStack(spacing:7) {
                Image(systemName:"chart.line.uptrend.xyaxis").foregroundStyle(c.tint)
                Text("POE 2  ·  시세").font(.system(size:12,weight:.semibold))
                Spacer()
                Text(model.league).lineLimit(1).font(.system(size:12)).foregroundStyle(.white.opacity(0.75))
                Button(action:model.close) {
                    Image(systemName:"xmark.circle.fill").font(.system(size:16)).foregroundStyle(.white.opacity(0.65))
                }.buttonStyle(.plain).help("닫기  Esc")
            }
            Divider().overlay(.white.opacity(0.15))
            if !c.busy {FilterAdjustments(c:c,choose:model.choose,picker:$model.picker)}
            if !c.busy && !c.basis.isEmpty {
                let great = c.tier == .great
                let subtle = c.tier == .normal && !c.currencyTrade
                HStack(spacing:9) {
                    HStack(spacing:6) {
                        Image(systemName:c.tierIcon)
                            .foregroundStyle(c.tierColor).font(.system(size:great ? 19 : (subtle ? 11 : 15),weight:.bold))
                        Text(c.actionText)
                            .font(.system(size:great ? 17 : (subtle ? 12:15),weight:great ? .heavy : (subtle ? .medium:.bold)))
                            .foregroundStyle(great ? Color.white:c.tierColor).lineLimit(1).fixedSize()
                    }
                    .padding(.horizontal,subtle ? 8:11).padding(.vertical,great ? 9 : (subtle ? 5:7))
                    .background(great ? Color(red:0.74,green:0.10,blue:0.11) : c.tierColor.opacity(subtle ? 0.07 : 0.16),
                                in:RoundedRectangle(cornerRadius:8))
                    .overlay(RoundedRectangle(cornerRadius:8).strokeBorder(c.tierColor.opacity(great ? 0.97 : (subtle ? 0:0.56)),lineWidth:great ? 1.5:1))
                    if great {Spacer(minLength:0)}
                    Text(c.basis).font(.system(size:12,weight:.medium)).foregroundStyle(.white.opacity(0.80))
                        .lineLimit(2).fixedSize(horizontal:false,vertical:true).multilineTextAlignment(.trailing)
                }.accessibilityElement(children:.combine)
            }
            Text(c.title).font(.system(size:17,weight:.semibold)).foregroundStyle(c.tint).lineLimit(2)
            HStack(spacing:10) {
                if c.busy { ProgressView().controlSize(.small).tint(c.tint) }
                Text(c.headline).font(.system(size:c.busy ? 16 : (c.tier == .great ? 29 : (c.tier == .normal ? 20:24)),weight:.bold,design:.rounded))
                    .foregroundStyle(c.tier == .great ? c.tierColor : Color.white.opacity(c.tier == .normal ? 0.82:1))
                    .monospacedDigit().lineLimit(2).minimumScaleFactor(0.72)
            }
            if let scope=c.scope, let asking=c.listedPrice {
                VStack(alignment:.leading,spacing:5) {
                    HStack(spacing:8) {
                        Text(scope.minimumTitle).foregroundStyle(scope.color)
                        Text(asking).monospacedDigit()
                    }
                    .font(.system(size:14,weight:.semibold))
                    .lineLimit(1).minimumScaleFactor(0.8)
                    if let other=c.otherMinimum {
                        Text(other).font(.system(size:13,weight:.medium)).foregroundStyle(.white.opacity(0.87))
                            .lineLimit(2).fixedSize(horizontal:false,vertical:true)
                    }
                }
            }
            if !c.details.isEmpty {Text(c.details).font(.system(size:14)).lineSpacing(4).fixedSize(horizontal:false,vertical:true)}
            if c.canSearchByName {
                Button(action:model.searchByName) {
                    Label("이름으로 시세 검색",systemImage:"magnifyingglass")
                        .font(.system(size:14,weight:.bold)).foregroundStyle(c.tint)
                        .padding(.horizontal,11).padding(.vertical,8)
                        .background(c.tint.opacity(0.16),in:RoundedRectangle(cornerRadius:7))
                }.buttonStyle(.plain)
            }
            if !c.used.isEmpty {
                Text(c.used).font(.system(size:12.5,weight:.medium)).lineSpacing(3)
                    .foregroundStyle(.white.opacity(0.86)).fixedSize(horizontal:false,vertical:true)
            }
            if !c.notice.isEmpty {
                Text(c.notice).font(.system(size:12)).foregroundStyle(Color(red:1,green:0.81,blue:0.54))
                    .lineSpacing(3).fixedSize(horizontal:false,vertical:true)
            }
            HStack {
                Text(c.source).foregroundStyle(.white.opacity(0.65)).font(.system(size:11))
                Spacer()
                if let url = c.url {
                    Button { NSWorkspace.shared.open(url) } label: {
                        Label("거래소 열기",systemImage:"arrow.up.right").font(.system(size:12,weight:.semibold)).foregroundStyle(c.tint)
                    }.buttonStyle(.plain)
                } else {
                    Text("Esc  닫기").font(.system(size:11)).foregroundStyle(.white.opacity(0.6))
                }
            }
        }
        .padding(18).frame(width:380,alignment:.leading).foregroundStyle(.white)
        .background(LinearGradient(colors:c.tier == .great ? [Color(red:0.26,green:0.075,blue:0.11),Color(red:0.082,green:0.042,blue:0.082)] : [Color(red:0.10,green:0.15,blue:0.19),Color(red:0.045,green:0.065,blue:0.10)],startPoint:.topLeading,endPoint:.bottomTrailing).opacity(0.96))
        .clipShape(RoundedRectangle(cornerRadius:16,style:.continuous))
        .overlay(RoundedRectangle(cornerRadius:16,style:.continuous).strokeBorder(c.border,lineWidth:c.tier == .great ? 2.5 : (c.tier == .good ? 1.5:1)))
        .environment(\.colorScheme,.dark).fixedSize()
    }
}

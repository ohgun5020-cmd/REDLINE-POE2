import AppKit

final class InfoPanel:NSPanel {
    override var canBecomeKey:Bool {false}
    override var canBecomeMain:Bool {false}
    init(){
        super.init(contentRect:NSRect(x:0,y:0,width:400,height:275),styleMask:[.nonactivatingPanel,.borderless],backing:.buffered,defer:false)
        title="POE2 길잡이"
        backgroundColor = .clear
        isOpaque=false
        isReleasedWhenClosed=false
        ignoresMouseEvents=true
        hasShadow=false
        isFloatingPanel=true
        hidesOnDeactivate=false
        level=NSWindow.Level(rawValue:NSWindow.Level.statusBar.rawValue+2)
        collectionBehavior=[.canJoinAllSpaces,.canJoinAllApplications,.fullScreenAuxiliary,.stationary,.ignoresCycle]
        animationBehavior = .none
    }
}
struct DisplayPage {
    var page:Page
    var status:String
    var siblings:String
    var pageNumber:String
    var opacity:CGFloat
    var zoom:CGFloat
}
final class Card:NSView {
    override var isFlipped:Bool {true}
    let model:DisplayPage
    private let pale=NSColor(srgbRed:0.96,green:0.98,blue:1,alpha:1)
    private let silver=NSColor(srgbRed:0.84,green:0.89,blue:0.95,alpha:1)
    private let gold=NSColor(srgbRed:1,green:0.84,blue:0.55,alpha:1)
    private let ice=NSColor(srgbRed:0.49,green:0.91,blue:0.88,alpha:1)
    private let thin=NSColor.white.withAlphaComponent(0.16)
    init(width:CGFloat,model:DisplayPage){
        self.model=model
        super.init(frame:NSRect(x:0,y:0,width:width,height:400))
        setFrameSize(NSSize(width:width,height:ceil(layoutContent(false))))
        setAccessibilityElement(true)
        setAccessibilityRole(.staticText)
        setAccessibilityLabel([model.page.area,model.page.quest,model.page.goal,model.page.route,model.page.tip].joined(separator:"  "))
    }
    required init?(coder:NSCoder){fatalError()}
    override func draw(_ dirtyRect:NSRect) {
        let bg=NSBezierPath(roundedRect:bounds.insetBy(dx:1,dy:1),xRadius:18,yRadius:18)
        let a=model.opacity
        NSGradient(starting:NSColor(srgbRed:0.078,green:0.117,blue:0.17,alpha:a),ending:NSColor(srgbRed:0.027,green:0.046,blue:0.077,alpha:a))?.draw(in:bg,angle:70)
        NSColor.white.withAlphaComponent(max(0,a-0.5)*0.42).setStroke()
        bg.lineWidth=1
        bg.stroke()
        _=layoutContent(true)
    }
    private func layoutContent(_ render:Bool)->CGFloat{
        let m=model, p=m.page, s=m.zoom, w=bounds.width
        let pad=19*s, content=w-2*pad
        func rich(_ t:String,_ sz:CGFloat,_ weight:NSFont.Weight,_ color:NSColor)->NSAttributedString {
            let f=NSFont.systemFont(ofSize:sz*s,weight:weight)
            let ps=NSMutableParagraphStyle()
            ps.lineBreakMode = .byWordWrapping
            ps.lineBreakStrategy = .hangulWordPriority
            ps.lineSpacing=3.8*s
            let shadow=NSShadow()
            shadow.shadowColor=NSColor.black.withAlphaComponent(0.98)
            shadow.shadowBlurRadius=2.7*s
            shadow.shadowOffset=NSSize(width:0,height:-1*s)
            return NSAttributedString(string:t,attributes:[.font:f,.foregroundColor:color,.paragraphStyle:ps,.shadow:shadow])
        }
        let opts:NSString.DrawingOptions=[.usesLineFragmentOrigin,.usesFontLeading]
        func put(_ t:NSAttributedString,_ x:CGFloat,_ y:CGFloat,_ limit:CGFloat)->CGFloat {
            let h=ceil(t.boundingRect(with:NSSize(width:limit,height:2000),options:opts).height)+1
            if render {
                let rect=NSRect(x:x,y:y,width:limit,height:h)
                if m.opacity<0.7 {
                    let rim=NSMutableAttributedString(attributedString:t)
                    rim.addAttributes([.strokeColor:NSColor.black.withAlphaComponent(0.94),.strokeWidth:m.opacity<0.42 ? 10:5],range:NSRange(location:0,length:rim.length))
                    rim.draw(with:rect,options:opts)
                }
                t.draw(with:rect,options:opts)
            }
            return h
        }
        func rule(_ y:CGFloat){
            if render && m.opacity>0.35 {thin.setFill();NSRect(x:pad,y:y,width:content,height:0.85).fill()}
        }
        func symbol(_ name:String,_ x:CGFloat,_ y:CGFloat,_ c:NSColor,_ size:CGFloat){
            guard render,let img=NSImage(systemSymbolName:name,accessibilityDescription:nil) else{return}
            let dim=size*s
            let r=NSRect(x:x,y:y,width:dim,height:dim)
            let icon=img.withSymbolConfiguration(.init(paletteColors:[c])) ?? img
            icon.draw(in:r,from:.zero,operation:.sourceOver,fraction:1,respectFlipped:true,hints:nil)
        }
        var y=16*s
        symbol("location.north.fill",pad,y,ice,17)
        let a=rich("\(p.act)장   /   \(p.area)",15.5,.semibold,ice)
        let b=rich(m.status,12.5,.medium,silver)
        let bw=ceil(b.size().width)+2
        let ah=put(a,pad+23*s,y,content-30*s-bw)
        _=put(b,w-pad-bw,y+2*s,bw)
        y+=ah+11*s
        rule(y)
        y+=13*s
        let num=m.pageNumber.isEmpty ? "" : "    "+m.pageNumber
        y+=put(rich(p.quest+num,14.5,.semibold,gold),pad,y,content)+4*s
        y+=put(rich(p.goal,23,.bold,.white),pad,y,content)+13*s
        // Keep each instruction on its own line, with the number in the left gutter.
        let chunks=p.route.components(separatedBy:". ")
        for (i,step) in chunks.enumerated() {
            let line=step+(i+1<chunks.count ? "." : "")
            if chunks.count>1 {
                _=put(rich("\(i+1)",15,.bold,ice),pad+2*s,y+1*s,22*s)
            } else {
                symbol("arrow.turn.down.right",pad,y+2*s,ice,16)
            }
            y+=put(rich(line,17.5,.semibold,pale),pad+24*s,y,content-24*s)+6*s
        }
        y+=5*s
        let tag=rich(p.tag,13.8,.bold,gold)
        let tab=ceil(tag.size().width)+16*s
        if render {
            gold.withAlphaComponent(0.13).setFill()
            NSBezierPath(roundedRect:NSRect(x:pad,y:y,width:tab,height:24*s),xRadius:6*s,yRadius:6*s).fill()
        }
        _=put(tag,pad+8*s,y+3*s,tab-11*s)
        y+=max(25*s,put(rich(p.tip,16.5,.semibold,pale),pad+tab+10*s,y+1*s,content-tab-10*s))+12*s
        if !m.siblings.isEmpty {y+=put(rich(m.siblings,13.5,.medium,ice),pad,y,content)+10*s}
        rule(y)
        y+=10*s
        let commands="Tab  닫기      Ctrl + Shift +  ↓  다시 읽기" + (m.pageNumber.isEmpty ? "" : "     ↑  퀘스트")
        y+=put(rich(commands,12,.medium,silver),pad,y,content)+12*s
        return y
    }
}

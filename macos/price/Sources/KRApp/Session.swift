import AppKit
import ScreenCaptureKit
import PoECore

let bundleIDs:Set<String> = ["com.nvidia.gfnpc.mall","com.nvidia.gfnpc.streamer"]

@MainActor func gamePID() -> pid_t? {
    guard let app=NSWorkspace.shared.frontmostApplication, bundleIDs.contains(app.bundleIdentifier ?? "") else {return nil}
    return app.processIdentifier
}
enum GameError:Error {
    case game, cursor, access, tooltip, data
}
struct GameFrame: @unchecked Sendable {
    let image:CGImage
    let cursor:CGPoint
    let originX, scale:CGFloat

    static func capture(pid:pid_t, point:CGPoint, top:CGFloat) async throws -> GameFrame {
        guard CGPreflightScreenCaptureAccess() else {throw GameError.access}
        let content=try await SCShareableContent.excludingDesktopWindows(true,onScreenWindowsOnly:true)
        try Task.checkCancellation()
        let windows=content.windows.filter { w in
            let title=compactName(w.title ?? "")
            return w.owningApplication?.processID == pid && bundleIDs.contains(w.owningApplication?.bundleIdentifier ?? "")
                && w.isOnScreen && w.frame.width>450 && w.frame.height>280
                && ["패스오브엑자일2","pathofexile2","poe2"].contains(where:title.contains)
        }
        guard let w=windows.max(by:{$0.frame.width*$0.frame.height < $1.frame.width*$1.frame.height}),
              await gamePID()==pid else {throw GameError.game}
        let mouse=CGPoint(x:point.x,y:top-point.y)
        guard w.frame.contains(mouse) else {throw GameError.cursor}
        let filter=SCContentFilter(desktopIndependentWindow:w)
        let cfg=SCStreamConfiguration()
        let size=filter.contentRect.size
        guard size.width>0,size.height>0 else {throw GameError.game}
        let factor=min(2,3840/size.width,2400/size.height)
        cfg.width=Int(ceil(size.width*factor)); cfg.height=Int(ceil(size.height*factor))
        cfg.showsCursor=false
        cfg.capturesAudio=false
        cfg.ignoreShadowsSingleWindow=true
        cfg.includeChildWindows=false
        cfg.scalesToFit=true
        try Task.checkCancellation()
        let pic=try await SCScreenshotManager.captureImage(contentFilter:filter,configuration:cfg)
        try Task.checkCancellation()
        let scale=CGFloat(pic.width)/w.frame.width
        let p=CGPoint(x:(mouse.x-w.frame.minX)*scale,y:(mouse.y-w.frame.minY)*CGFloat(pic.height)/w.frame.height)
        return GameFrame(image:pic,cursor:p,originX:w.frame.minX,scale:scale)
    }
    func parse(_ d:DictionaryKR) throws -> (ParsedItem,CGFloat?) {
        let r=try d.read(image,cursor:cursor)
        guard let item=r.item else { throw GameError.tooltip }
        return (item,r.center.map{originX+$0/scale})
    }
}

actor LocalOCR {
    // Vision lazily compiles its models. Use a generated text card, never a screen, on startup.
    func prime(_ sample:GameFrame, dictionary:DictionaryKR) -> Bool {
        (try? sample.parse(dictionary).0.baseType) == "Divine Orb"
    }
    func inspect(_ frame:GameFrame, dictionary:DictionaryKR) throws -> (ParsedItem,CGFloat?) {
        try Task.checkCancellation()
        return try autoreleasepool{try frame.parse(dictionary)}
    }
    @MainActor static func sample() -> GameFrame? {
        guard let ctx=CGContext(data:nil,width:900,height:480,bitsPerComponent:8,bytesPerRow:3600,space:CGColorSpaceCreateDeviceRGB(),bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue) else {return nil}
        ctx.setFillColor(NSColor.black.cgColor);ctx.fill(CGRect(x:0,y:0,width:900,height:480))
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(cgContext:ctx,flipped:false)
        for (i,text) in ["신성한 오브","중첩 개수: 10/10","아이템의 무작위 속성 수치를 변경합니다"].enumerated(){
            let s=NSAttributedString(string:text,attributes:[.font:NSFont.systemFont(ofSize:i==0 ? 31:24,weight:.medium),.foregroundColor:NSColor.white])
            s.draw(at:CGPoint(x:450-s.size().width/2,y:CGFloat(320-i*46)))
        }
        NSGraphicsContext.restoreGraphicsState()
        guard let image=ctx.makeImage() else {return nil}
        return GameFrame(image:image,cursor:CGPoint(x:570,y:280),originX:0,scale:1)
    }
}

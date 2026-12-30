import Foundation
import AppKit
import Vision
import ScreenCaptureKit

let home = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/Codex/POE2 Guide")
let resourceFolder = Bundle.main.resourceURL ?? URL(fileURLWithPath: FileManager.default.currentDirectoryPath)
let guideURL = resourceFolder.appendingPathComponent("guides.txt")
let gfnIDs: Set<String> = ["com.nvidia.gfnpc.mall","com.nvidia.gfnpc.streamer"]
func folded(_ s:String) -> String {
    String(s.precomposedStringWithCanonicalMapping.lowercased().filter { $0.isLetter || $0.isNumber })
}
func poeTitle(_ s:String) -> Bool {
    let t = folded(s)
    return ["패스오브엑자일2","pathofexile2","poe2"].contains(where:t.contains)
}
struct Page {
    let act:Int
    let area, quest, goal, route, tag, tip:String
    let terms:[String]
}
struct Zone {
    let name:String
    let key:String
    let act:Int
    var pages:[Page]
    func matches(_ text:String)->[Int] {
        let t = folded(text)
        guard !t.isEmpty else {return []}
        return pages.indices.compactMap { i -> (Int,Int)? in
            let score = pages[i].terms.filter{t.contains($0)}.map(\.count).max() ?? 0
            return score > 0 ? (i,score) : nil
        }.sorted{ $0.1 == $1.1 ? $0.0 < $1.0 : $0.1 > $1.1 }.map{$0.0}
    }
    // Keep an existing stage when only a generic quest title survived OCR.
    func choose(_ hits:[Int],prior:Int?)->(index:Int,kept:Bool) {
        let pick=primary(hits)
        guard let prior, pages.indices.contains(prior), prior != pick else {return (pick,false)}
        if hits.isEmpty {return (prior,true)}
        return (pick,false)
    }
    // A supplemental quest must never obscure a main quest named in the tracker.
    func primary(_ hits:[Int])->Int {
        if let preferred = hits.first(where:{pages[$0].quest.contains("탐색")}) {return preferred}
        return hits.first ?? 0
    }
}
enum GuideError:Error {case malformed(Int),empty,notGame,unavailable}
struct Book {
    var zones = [Zone]()
    var defaults:[String:Int] = [:]
    init(_ url:URL) throws {
        let raw = try String(contentsOf:url,encoding:.utf8)
        for (n,line) in raw.components(separatedBy:.newlines).enumerated() {
            let l=line.trimmingCharacters(in:.whitespaces)
            if l.hasPrefix("#") || l.isEmpty {continue}
            let a=l.components(separatedBy:"|").map{$0.trimmingCharacters(in:.whitespaces)}
            guard (7...8).contains(a.count), let act=Int(a[0]), (1...6).contains(act),!a.prefix(7).contains("") else {throw GuideError.malformed(n+1)}
            let p=Page(act:act,area:a[1],quest:a[2],goal:a[3],route:a[4],tag:a[5],tip:a[6],terms:a.count==8 ? a[7].components(separatedBy:";").map(folded).filter{!$0.isEmpty}:[])
            if let i=zones.firstIndex(where:{$0.name==p.area}) { zones[i].pages.append(p) }
            else { zones.append(Zone(name:p.area,key:folded(p.area),act:p.act,pages:[p])) }
        }
        zones.sort{$0.act<$1.act}
        for (i,z) in zones.enumerated(){defaults[z.key]=i}
        if zones.isEmpty || defaults.count != zones.count {throw GuideError.empty}
    }
    func id(_ s:String)->Int? {defaults[folded(s)]}
    func identify(_ line:String)->Int? {
        let key=folded(line)
        guard key.count>=2 else{return nil}
        if let match=defaults[key] {return match}
        // A single spurious edge or one wrong syllable, never guess an ambiguous short name.
        let candidates=zones.indices.filter { i in
            let k=zones[i].key
            if k.count>=3 && key.count == k.count+1 && key.contains(k) {return true}
            guard k.count>=4, k.count==key.count else {return false}
            return zip(key,k).filter{$0 != $1}.count == 1
        }
        return candidates.count==1 ? candidates[0] : nil
    }
    var pageCount:Int {zones.reduce(0){$0+$1.pages.count}}
}
struct Scan {
    var area:Int? = nil
    var signature=false
    var matches:[Int]=[]
    var tab:Bool {signature || area != nil}
}
// Coordinates are relative to the top-right HUD crop, not to the whole desktop.
struct Readout {
    let text:String
    let right:CGFloat
    let top:CGFloat
}
enum Reader {
    static func parse(_ items:[Readout],book:Book)->Scan {
        var s=Scan()
        let ordered=items.sorted{$0.top<$1.top}
        for l in ordered where l.top < 0.395 && l.right > 0.66 {
            let v=folded(l.text)
            if ["서버","리그","몬스터레벨","지역레벨","conquerorsofwraeclast","monsterlevel","league","gateway"].contains(where:v.contains){s.signature=true}
            if s.area == nil && l.top < 0.25, let i=book.identify(l.text){s.area=i}
        }
        if let i=s.area {
            let tracker=ordered.filter{$0.top>=0.20}.map(\.text).joined(separator:" ")
            s.matches=book.zones[i].matches(tracker)
        }
        return s
    }
    static func recognize(_ image:CGImage, book:Book, onlyTop:Bool=false)throws->[Readout] {
        let request=VNRecognizeTextRequest()
        request.recognitionLevel = .accurate
        request.recognitionLanguages=["ko-KR","en-US"]
        request.usesLanguageCorrection=false
        request.minimumTextHeight=0.010
        request.customWords=book.zones.map(\.name)+["룬 탐구자","킹스마치","탐색","보물 지도","무기 조각","마코루"]
        if onlyTop {request.regionOfInterest=CGRect(x:0.12,y:0.69,width:0.88,height:0.31)}
        try VNImageRequestHandler(cgImage:image,options:[:]).perform([request])
        return (request.results ?? []).compactMap { obs in
            guard let t=obs.topCandidates(1).first else{return nil}
            return Readout(text:t.string,right:obs.boundingBox.maxX,top:1-obs.boundingBox.maxY)
        }
    }
    private static let lock=NSLock()
    static func read(_ img:CGImage,book:Book)throws->Scan {
        lock.lock(); defer {lock.unlock()}
        guard !Task.isCancelled else {throw GuideError.unavailable}
        let items=try recognize(img,book:book)
        var s=parse(items,book:book)
        if Task.isCancelled {throw GuideError.unavailable}
        if s.area==nil {
            // The title is small, bronze on dark art. Remove neutral background tones.
            let raw=CIImage(cgImage:img)
            let enhanced=raw.applyingFilter("CIColorMatrix",parameters:[
                "inputRVector":CIVector(x:3,y:0,z:-3,w:0),
                "inputGVector":CIVector(x:3,y:0,z:-3,w:0),
                "inputBVector":CIVector(x:3,y:0,z:-3,w:0)])
            if let pic=context.createCGImage(enhanced,from:raw.extent) {
                let extra=try recognize(pic,book:book,onlyTop:true)
                s=parse(items+extra,book:book)
            }
        }
        return s
    }
    private static let context=CIContext(options:[.cacheIntermediates:false])
    static func capture(pid:pid_t,book:Book) async throws -> Scan {
        try Task.checkCancellation()
        let list=try await SCShareableContent.excludingDesktopWindows(true,onScreenWindowsOnly:true)
        let windows=list.windows.filter{ w in
            w.owningApplication?.processID==pid && gfnIDs.contains(w.owningApplication?.bundleIdentifier ?? "") && w.isOnScreen && w.frame.width>450 && w.frame.height>280
        }
        guard let target=windows.max(by:{$0.frame.width*$0.frame.height<$1.frame.width*$1.frame.height}) else {throw GuideError.unavailable}
        guard poeTitle(target.title ?? "") else {throw GuideError.notGame}
        let allowed=await MainActor.run {NSWorkspace.shared.frontmostApplication?.processIdentifier==pid}
        guard allowed, !Task.isCancelled else {throw GuideError.unavailable}
        let filter=SCContentFilter(desktopIndependentWindow:target)
        let config=SCStreamConfiguration()
        let bounds=filter.contentRect
        let x=floor(bounds.width*0.685), h=ceil(bounds.height*0.535)
        let region=CGRect(x:x,y:0,width:bounds.width-x,height:h)
        config.sourceRect=region
        config.width=Int(ceil(region.width*2))
        config.height=Int(ceil(region.height*2))
        config.showsCursor=false
        config.capturesAudio=false
        config.ignoreShadowsSingleWindow=true
        config.includeChildWindows=false
        config.scalesToFit=true
        let shot=try await SCScreenshotManager.captureImage(contentFilter:filter,configuration:config)
        guard !Task.isCancelled else {throw GuideError.unavailable}
        return try autoreleasepool{try read(shot,book:book)}
    }
}

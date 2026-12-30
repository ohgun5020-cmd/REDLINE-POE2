import AppKit
func drawn(_ v:NSView) -> CGImage {
    let rep=v.bitmapImageRepForCachingDisplay(in:v.bounds)!
    v.cacheDisplay(in:v.bounds,to:rep)
    return rep.cgImage!
}
final class Sample:NSView {
    override var isFlipped:Bool{true}
    override func draw(_ rect:NSRect){
        NSColor(srgbRed:0.075,green:0.065,blue:0.075,alpha:1).setFill();bounds.fill()
        func put(_ text:String,_ y:CGFloat,_ size:CGFloat,_ c:NSColor) {
            let val=NSAttributedString(string:text,attributes:[.foregroundColor:c,.font:NSFont.systemFont(ofSize:size)])
            val.draw(at:NSPoint(x:bounds.width-val.size().width-15,y:y))
        }
        let brass=NSColor(srgbRed:0.54,green:0.35,blue:0.17,alpha:1)
        put("킹스마치",44,18,brass);put("Conquerors of Wraeclast 리그",78,18,brass)
        put("서울 (한국) 서버",107,18,brass)
        put("룬 탐구자",196,19,.orange);put("추가 보물 지도 찾기",224,18,.white)
        put("탐색",285,19,.orange);put("섬을 탐험하여 다른 무기 조각 찾기",315,18,.white)
        put("소집",373,19,.orange);put("보급품을 모은 후 바릭과 대화하기 (375/375)",402,18,.white)
    }
}
func testGuide() throws {
    func check(_ ok:Bool,_ message:String){if !ok {print("FAIL",message);exit(1)}}
    let book=try Book(guideURL)
    let k=book.id("킹스마치")!
    let z=book.zones[k]
    check(book.identify("킹스 마치")==k && book.identify("킹스바치")==k,"ko")
    check(poeTitle("GeForce NOW 패스 오브 엑자일 2") && poeTitle("GeForce NOW Path of Exile 2") && !poeTitle("GeForce NOW 다른 게임"),"title")
    var e=TabEdge()
    check(e.hit(true,[],at:0) && !e.hit(true,[],at:0.2),"held")
    check(!e.hit(false,[],at:0.21) && !e.hit(true,[],at:0.22),"brief hardware dropout")
    check(!e.hit(false,[],at:0.3) && !e.hit(true,[.maskCommand],at:0.42) && !e.hit(true,[],at:0.48),"Command Tab")
    check(!e.hit(false,[],at:0.5) && e.hit(true,[],at:0.6),"rearmed")
    var cycle=MapCycle()
    let first=cycle.begin()
    cycle.cancel()
    check(!cycle.finish(first),"late OCR after closing")
    let mid=cycle.begin(),last=cycle.begin()
    check(!cycle.finish(mid) && cycle.finish(last) && !cycle.finish(last),"replace pending. paint once")
    let area=book.zones[book.id("아라스타스")!]
    check(area.choose([],prior:1).index==1 && area.choose([],prior:nil).index==0,"retain last good stage only within same area")
    let matches=z.matches("룬 탐구자 추가 보물 지도 찾기 탐색 섬을 탐험하여 다른 무기 조각 찾기 소집")
    check(matches.count==3 && z.primary(matches)==0,"통합 목표")
    check(z.primary(z.matches("탐색 교회 밖 아라스타스로 이동하기"))==5,"다음 단계")
    let pin=InfoPanel()
    check(!pin.canBecomeKey && !pin.canBecomeMain && pin.ignoresMouseEvents && pin.collectionBehavior.contains(.fullScreenAuxiliary),"HUD")
    var n=0
    for zone in book.zones {
        check(book.identify(zone.name)==book.id(zone.name),"area")
        for (i,p) in zone.pages.enumerated(){
            for zoom in [0.8,0.94,1.0,1.19,1.35] {
                let d=DisplayPage(page:p,status:"지역 · 목표 인식",siblings:zone.name=="킹스마치" ? "함께 표시된 목표    룬 탐구자  ·  소집":"",pageNumber:zone.pages.count>1 ? "\(i+1) / \(zone.pages.count)":"",opacity:0.62,zoom:zoom)
                let v=Card(width:450*zoom,model:d)
                check(v.bounds.height < 525*zoom,"overflow "+p.area)
                if ["킹스마치","독방 감금실","때까치 섬","아라스타스","발굴터"].contains(zone.name) && i==0 && zoom==1.0 {
                    let png=NSBitmapImageRep(cgImage:drawn(v)).representation(using:.png,properties:[:])!
                    try png.write(to:URL(fileURLWithPath:"preview-"+zone.name+".png"))
                }
                n+=1
            }
        }
    }
    let img=drawn(Sample(frame:NSRect(x:0,y:0,width:692,height:658)))
    let sample=try Reader.read(img,book:book)
    print("zones",book.zones.count,"topics",book.pageCount,"layouts",n,"OCR",sample.area==k,sample.signature,sample.matches)
    check(sample.area==k && sample.signature && sample.matches.contains(0) && sample.matches.contains(1),"sample OCR")
    let questOnly=Reader.parse([Readout(text:"버려진 감옥",right:0.95,top:0.5)],book:book)
    check(!questOnly.tab,"reject quest title")
    print("OK")
}

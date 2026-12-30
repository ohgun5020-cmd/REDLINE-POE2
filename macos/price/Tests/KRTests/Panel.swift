import SwiftUI
import PoECore
@main struct PanelTest {
 @MainActor static func main() async throws {
    let _=NSApplication.shared
    let model=PanelModel()
    model.league=leagueName(challenge)
    let cards=[Card(),Card(title:"희귀 · 속박된 샌들",headline:"첫 호가  3 바알",details:"유사 장비 · 조건 4개 · 검색 131건\n낮은 호가  3 바알  /  1 카오스  /  1 카오스",source:"PoE 2 거래소  ·  비교 10건",notice:"인식한 옵션 기준의 참고 호가입니다.",url:URL(string:"https://www.pathofexile.com/"),rarity:.rare,busy:false)]
    for c in cards {
        model.card=c
        let host=NSHostingView(rootView:PanelView(model:model))
        let size=host.fittingSize
        print("Panel size:",size)
        guard size.width == 380,size.height>100,size.height<400 else {exit(2)}
        let renderer=ImageRenderer(content:PanelView(model:model))
        renderer.scale=1.5
        if let img=renderer.cgImage, let bytes=NSBitmapImageRep(cgImage:img).representation(using:.png,properties:[:]) {
            try bytes.write(to:URL(fileURLWithPath:".cache/testcard.png"))
        }
    }
    let d=try DictionaryKR(URL(fileURLWithPath:"Data/ko2"))
    let ocr=LocalOCR()
    let sample=LocalOCR.sample()!
    let ok=await ocr.prime(sample,dictionary:d)
    print("OCR on in-memory sample:",ok)
    if !ok {exit(3)}
 }
}

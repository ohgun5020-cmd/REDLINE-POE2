import AppKit
import PoECore

@main struct Read {
  @MainActor static func main() throws {
    let d=try DictionaryKR(URL(fileURLWithPath:"Data/ko2"))
    let test:[(String,Int,[String],NSColor)]=[
     ("Exalted Orb",1,["엑잘티드 오브","중첩 개수: 7/20","희귀 아이템에 새로운 무작위 속성 부여","아이템에 우클릭한 뒤 희귀 아이템을 좌클릭해 적용"],NSColor(srgbRed:0.8,green:0.75,blue:0.6,alpha:1)),
     ("Heavy Belt",2,["헤드헌터","무거운 허리띠","아이템 레벨: 82","요구 사항: 레벨 50","생명력 최대치 +97","화염 저항 +38%","냉기 저항 +32%"],NSColor(srgbRed:0.92,green:0.52,blue:0.22,alpha:1)),
     ("Bound Sandals",2,["바람 발자취","속박된 샌들","에너지 보호막: 123","아이템 레벨: 79","이동 속도 30% 증가","생명력 최대치 +97","화염 저항 +38%","냉기 저항 +32%"],.yellow)]
    for (expected,head,lines,col) in test {
        let w=1920,h=1080
        let ctx=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,bytesPerRow:w*4,space:CGColorSpaceCreateDeviceRGB(),bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue)!
        ctx.setFillColor(NSColor.black.cgColor)
        ctx.fill(CGRect(x:0,y:0,width:w,height:h))
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=NSGraphicsContext(cgContext:ctx,flipped:false)
        for (i,l) in lines.enumerated(){
            let s=NSAttributedString(string:l,attributes:[.font:NSFont.systemFont(ofSize:i<head ? 31:24,weight:.medium),.foregroundColor:i<head ? col : (i>3 ? NSColor(srgbRed:0.55,green:0.55,blue:1,alpha:1) : NSColor.white)])
            s.draw(at:CGPoint(x:1130-s.size().width/2,y:CGFloat(820-i*43)))
        }
        NSGraphicsContext.restoreGraphicsState()
        let r=try TooltipReader.read(image:ctx.makeImage()!,cursor:CGPoint(x:1370,y:600))
        let item=d.parse(r.lines)
        print(expected,r.lines.map{$0.text},item?.baseType ?? "FAIL",item?.stackSize ?? 0,item?.mods.count ?? 0,r.ocrSeconds)
        if item?.baseType != expected || (expected=="Exalted Orb" && item?.stackSize != 7) || (expected=="Bound Sandals" && item?.mods.count != 4) {print("OCR failure",r.allLines.map{$0.text});exit(2)}
    }
  }
}

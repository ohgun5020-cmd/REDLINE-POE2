import AppKit
import PoECore
@main struct Flow {
 @MainActor static func main() async throws {
    let path=FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Applications/PoEPriceCheck KR.app/Contents/Resources/ko2")
    let db=try DictionaryKR(path)
    let sample=LocalOCR.sample()!
    let ocr=LocalOCR()
    let (item,_)=try await ocr.inspect(sample,dictionary:db)
    guard item.baseType=="Divine Orb",item.stackSize==10 else {print(item.baseType ?? "no base", item.stackSize ?? -1); exit(3)}
    let market=Market(FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Application Support/PoEPriceCheck KR"))
    let quote=try await market.price(item,dictionary:db,league:challenge)
    print(quote.title, quote.headline, quote.details, quote.source)
    guard quote.title.contains("10"),quote.headline.contains("엑잘"),quote.details.contains("10 신성"),quote.tier == .great else {exit(4)}
 }
}

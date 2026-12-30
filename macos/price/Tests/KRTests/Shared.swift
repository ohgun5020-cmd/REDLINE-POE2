import Foundation

@main struct Shared {
    static func main() {
        for text in ["3홈 전쟁광 활","전쟁광 활 3홈","전쟁광활 3홈","Warmonger Bow 3 sockets"] {
            let item=EquipmentTerms.parse(text)
            precondition(item?.sockets==3 && item?.level==nil)
        }
        for text in ["82렙 전쟁광 활","82레벨 전쟁광활","ilvl 82 Warmonger Bow"] {
            precondition(EquipmentTerms.parse(text)?.level==82)
        }
        let terms=EquipmentTerms.parse("82렙 전쟁광 활 3홈 25%")
        precondition(terms?.title=="전쟁광 활" && terms?.quality==25 && terms?.sockets==3 && terms?.level==82)
        for invalid in ["전쟁광 활 7홈","-3홈 전쟁광활","101렙 Warmonger Bow","전쟁광 활 2홈 3홈"] {
            precondition(EquipmentTerms.parse(invalid)==nil && EquipmentTerms.includesCondition(invalid))
        }
        precondition(ComparisonSample([15,10,12]).median==12)
        let mixed=ComparisonSample([15,10,12,1])
        precondition(mixed.median==11 && mixed.gap && !mixed.few)
        precondition(ComparisonSample([1,205]).few && ComparisonSample([1,205]).gap)
        precondition(ComparisonSample([3,1,1]).median==1 && !ComparisonSample([3,1,1]).gap)
        precondition(ComparisonSample([]).median==nil)
        print("Shared Swift search and prices OK")
    }
}

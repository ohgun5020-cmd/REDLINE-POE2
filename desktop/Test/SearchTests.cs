using Redline;

internal static class SearchTests {
    public static void Run(Catalog book){
        int count=0;
        void Verify(bool ok,string reason){if(!ok)throw new Exception("search "+reason);count++;}
        (string Query,int? Level,int? Holes)[] cases=[
            ("전쟁광 활",null,null),("3홈 전쟁광 활",null,3),("전쟁광 활 3홈",null,3),
            ("82렙 전쟁광 활",82,null),("82레벨 전쟁광 활",82,null),("82렙 3홈 전쟁광 활",82,3),
            ("전쟁광 활 82렙 3홈",82,3),("전쟁광활",null,null),("전쟁광활 3홈",null,3),
            ("Warmonger Bow",null,null),("Warmonger Bow 3 sockets",null,3),("ilvl 82 Warmonger Bow",82,null),
            ("82레벨3홈전쟁광활",82,3),("  3홈 Warmonger   Bow ilvl 82  ",82,3),
            ("Warmonger Bow\nRequirements:\nLevel: 64",null,null),
            ("Rarity: Normal\nWarmonger Bow\n--------\nLevel: 64\nItem Level: 82\nSockets: S-S-S",82,3)
        ];
        foreach(var (query,level,holes) in cases){
            var r=book.Parse(query);Verify(r.Chosen?.En=="Warmonger Bow"&&r.Info.Level==level&&r.Info.Sockets==holes&&!r.Info.Invalid,query);
        }
        foreach(var invalid in new[]{"전쟁광 활 82렙 7홈","전쟁광 활 -1홈","전쟁광 활 3.5홈","전쟁광 활 0렙",
              "전쟁광 활 3홈 2홈","전쟁광 활 101렙","전쟁광 활 41%","전쟁광 활\n홈: S S S S S S S",
              "전쟁광 활\n홈: -2","사파이어 반지 1홈","엑잘 3홈","엑잘 0개"}){
            var bad=book.Parse(invalid);Verify(!bad.Exact&&bad.Chosen==null&&bad.Rows.Length==0&&bad.Message.Length>0,invalid);
        }
        foreach(var (q,en) in new[]{("슬리버텅 맹신자 활","Zealot Bow"),("Slivertongue 룬벼림 맹신자 활","Runeforged Zealot Bow"),
                    ("슬리버텅 Runeforged Zealot Bow","Runeforged Zealot Bow"),("Slivertongue Zealot Bow","Zealot Bow")})
            Verify(book.Parse(q).Chosen?.Base==en,q);
        Verify(book.Parse("Slivertonge") is {Chosen:null,Rows.Length:2},"mistyped name must ask");
        Verify(book.Parse("확장").Chosen?.En=="Expand"&&book.Currency("확장")?.En=="Orb of Augmentation","name is not the currency alias");
        Verify(book.Parse("Warmonger Bow 3 sockets 품질 +20%").Info.Quality==20,"quality");
        Verify(book.DetectItem([new("Slivertonge",.94f,0,0,210,32,"unique"),new("Zealot Bow",.92f,0,37,180,32,"unique")],100,23).Chosen==null,"OCR omission");
        Verify(book.DetectItem([new("Exalted Orb",.63f,0,0,110,30)],52,11).Chosen==null,"weak OCR");
        foreach(string name in new[]{"Slivertongue","Slivertonge"}){
            var mixed=book.DetectItem([new(name+" / 동일 고유·베이스",.96f,0,0,298,25),new("룬벼림 맹신자 활",.94f,55,40,184,24)],150,220);
            Verify(name=="Slivertongue"?mixed.Chosen?.Base=="Runeforged Zealot Bow":
                mixed.Chosen==null&&mixed.Rows.Any(x=>x.Base=="Runeforged Zealot Bow"),"mixed name "+name);
        }
        Verify(book.DetectItem([new("Slivertongue",.99f,0,0,210,32),new("Zealot Bow",.65f,0,37,180,32)],100,23).Chosen==null,"weak base");
        var first=book.SelectPage(book.Pages[0]);Verify(first.Current!=null,"first page");
        foreach(var g in book.Pages){
            var page=book.SelectPage(g);
            Verify(page.Offset(1).Offset(-1).Current==g&&page.Offset(page.Pages.Length).Current==g,g.Kr);
        }
        Console.WriteLine($"SEARCH {count} checks");
    }
}

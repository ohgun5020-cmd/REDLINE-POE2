using SkiaSharp;
using Redline;
using System.Text.Json;
using System.Diagnostics;

static class Pipeline {
    static void Expect(bool ok,string name){if(!ok)throw new Exception("pipeline "+name);}
    static readonly string fixtureDir="../PoEPriceCheck/Fixtures/screens";
    public static async Task Run(Catalog c,Market m,bool external,bool bench=false){
        using var ocr=new LocalOcr("models");ocr.Prepare(false);
        var fake=new QuoteFixture();
        using var client=external?new TradeClient():new TradeClient(fake,()=>DateTimeOffset.UtcNow);
        var checker=new PriceCheck(c,client,m);
        var shortcuts=new Shortcuts();
        bool Press(KeysDown k,ActionKey a) {
            shortcuts.Poll(KeysDown.None);
            return shortcuts.Poll(k)==a&&shortcuts.Poll(k)==ActionKey.None;
        }
        Expect(Press(KeysDown.Ctrl|KeysDown.D,ActionKey.Price),"key");
        var timer=Stopwatch.StartNew();
        using var sample=Diagnostics.Sample(false,false,"전쟁광 활","아이템 레벨: 82",23,"홈: S S S");
        var rows=ocr.Read(sample,false,false,550,340);
        var h=c.DetectItem(rows,550,340);
        Expect(h.Chosen?.En=="Warmonger Bow"&&h.Info.Sockets==3&&h.Info.Level==82,"OCR white");
        var spec=TradeSpec.Make(c,h.Chosen!,h.Info,Scope.Instant)!;
        Expect(spec.White&&spec.Sockets==3&&spec.Level==82,"search spec");
        fake.Fetch=QuoteFixture.Payload(QuoteFixture.Listing(1,75,"exalted"),QuoteFixture.Listing(2,11,"exalted"),QuoteFixture.Listing(3,1,"exalted",ilvl:81),QuoteFixture.Listing(4,12,"exalted"));
        async Task<TradeView> Read(TradeSpec s,ItemInfo info){
            var view=await checker.Read(s,info,external,CancellationToken.None);
            var b=view.Listings;
            Console.WriteLine($"PIPE {s.Title} / {s.Criteria} / {s.Scope.Caption()} / {view.Card.Primary} / {view.Card.Detail} / {b?.Page.Read} read / {timer.ElapsedMilliseconds}ms");
            Expect(view.Listings!=null&&b?.Minimum!=null&&view.Card.Category.Contains(s.Scope.Caption()),view.Card.Primary);
            using var picture=Render.Price(view.Card,1.4f);
            Expect(picture.Width>700&&picture.Height>475,"render");
            if(external)Render.SavePng(picture,".build/design/live-bow-"+s.Scope+".png");
            return view;
        }
        var first=await Read(spec,h.Info);
        if(!external)Expect(first.Listings!.Minimum!.Ex==11&&first.Card.Tier==3&&fake.Reads.Count==2,"min not first");
        Expect(Press(KeysDown.Ctrl|KeysDown.Shift|KeysDown.Right,ActionKey.Next),"toggle both");
        fake.Fetch=QuoteFixture.Payload(QuoteFixture.Listing(5,1,"exalted"),QuoteFixture.Listing(4,100,"exalted"));
        timer.Restart();
        var both=await Read(spec with{Scope=Scope.All},h.Info);
        Expect(both.Comparison?.Minimum?.Original==first.Listings!.Minimum?.Original&&both.Card.Hint.Contains("즉시 구매 최저"),"two scope display");
        Expect(Press(KeysDown.Ctrl|KeysDown.Shift|KeysDown.Left,ActionKey.Previous),"toggle instant");
        var cached=await checker.Read(spec,h.Info,external,CancellationToken.None);
        Expect(cached.Listings?.Page.Cached==true&&cached.Comparison?.Minimum?.Original==both.Listings!.Minimum?.Original,"cache switching");
        if(!external)Expect(fake.Reads.Count==4&&both.Card.Tier==0&&both.Listings!.Sample.LargeGap&&both.Listings.Sample.Sparse&&both.Card.Tag.Contains("보류"),"gap");
        foreach(int size in new[]{17,23}){
            using var img=Diagnostics.Sample(false,false,"슬리버텅","룬벼림 맹신자 활",size);
            var chosen=c.DetectItem(ocr.Read(img,false,false,550,340),550,340);
            Expect(chosen.Chosen?.En=="Slivertongue"&&chosen.Chosen?.Base=="Runeforged Zealot Bow","correct unique at "+size);
        }
        using var english=Diagnostics.Sample(false,true,"Warmonger Bow","Item Level: 82",23,"Sockets: S S S");
        var englishLines=ocr.Read(english,false,true,550,340);
        Console.WriteLine("EN "+string.Join(" / ",englishLines.Select(a=>a.Text)));
        var en=c.DetectItem(englishLines,550,340);
        if(bench)Benchmark(c,ocr);
        Expect(en.Chosen?.En=="Warmonger Bow"&&en.Info.Level==82&&en.Info.Sockets==3,"English input "+en.Info);
        Console.WriteLine("PIPELINE OK / "+(external?"live":"fixture"));
    }
    // Mirror Desktop.Region on fixture jpgs; no desktop access and no outbound requests.
    static void Benchmark(Catalog c,LocalOcr ocr){
        if(!Directory.Exists(fixtureDir))throw new DirectoryNotFoundException("Optional PoEPriceCheck screen fixtures required for bench.");
        int hits=0,miss=0,wrong=0,est=0;
        foreach(var path in Directory.GetFiles(fixtureDir,"*.jpg").Order()){
            var label=Path.GetFileNameWithoutExtension(path);if(label.StartsWith("poe1"))continue;
            using var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(fixtureDir,label+".expected.json")));
            var src=meta.RootElement;
            using var frame=SKBitmap.Decode(path);
            var (x,y)=src.TryGetProperty("cursor",out var xy)?(xy[0].GetInt32(),xy[1].GetInt32()):(frame.Width/2,frame.Height/2);
            var (left,right)=GameWindow.ItemBounds(frame.Width,frame.Height,x);
            using var crop=new SKBitmap();
            Expect(frame.ExtractSubset(crop,new SKRectI(left,0,right,frame.Height)),"crop");
            x-=left;
            var lines=ocr.Read(crop,false,true,x,y);
            var hit=c.DetectItem(lines,x,y);var item=hit.Chosen;
            var spec=item==null?null:TradeSpec.Make(c,item,hit.Info,Scope.Instant);
            var rarity=src.GetProperty("rarity").GetString();
            string Field(string k)=>src.TryGetProperty(k,out var e)?e.GetString()??"":"";
            string expected=Field(rarity is "rare" or "magic" or "normal"?"baseType":"name");
            bool ok=item?.En==expected&&(rarity=="currency"?item?.Kind=="currency":spec?.Rarity==rarity)
                &&(rarity!="unique"||spec?.BaseName==Field("baseType"));
            if(hit.Info.NameEstimated)est++;
            if(ok)hits++;else if(item==null)miss++;else wrong++;
            Console.WriteLine($"FIX {(ok?"OK":item==null?"SKIP":"WRONG")} {label} #{expected} => {item?.En} {spec?.Rarity} {spec?.Criteria} {string.Join("/",spec?.Mods.Select(z=>z.Label)??[])} {hit.Message}");
            if(!ok)Console.WriteLine("    "+string.Join(" | ",lines.Take(5).Select(l=>l.Text+"("+l.Tone+")")));
        }
        Console.WriteLine($"FIXTURES matched={hits} estimated={est} undecided={miss} wrong={wrong}");
        Expect(wrong==0,"wrong match");
    }
}

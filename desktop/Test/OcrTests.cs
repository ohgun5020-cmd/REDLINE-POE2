using SkiaSharp;
using Redline;
using System.Diagnostics;
using System.Text.Json;

static class OcrTests {
    static void Mixed(LocalOcr ocr,Catalog cat){
        if(LocalOcr.Padding(24)!=4||LocalOcr.Padding(14)>=4||LocalOcr.Padding(42)<=4)
            throw new Exception("adaptive padding");
        int full=0,baseOk=0,total=0,selected=0;
        foreach(var px in new[]{17,20,23,28,32}){
            using var mixed=Diagnostics.Sample(false,false,"Slivertongue / 동일 고유·베이스","룬벼림 맹신자 활",px,"아이템 레벨: 82");
            var timer=Stopwatch.StartNew();
            var lines=ocr.Read(mixed,false,false,550,340);
            var hit=cat.DetectItem(lines,550,340);
            if(lines.Any(l=>l.Text.Contains("Slivertongue",StringComparison.OrdinalIgnoreCase)))full++;
            if(lines.Any(l=>l.Text.Replace(" ","").Contains("룬벼림맹신자활")))baseOk++;
            if(hit.Chosen!=null){
                if(hit.Chosen.En!="Slivertongue"||hit.Chosen.Base!="Runeforged Zealot Bow")
                    throw new Exception("Mixed tooltip silently selected another item");
                selected++;
            }
            total++;
            Console.WriteLine($"MIXED {px}px {timer.ElapsedMilliseconds}ms {hit.Chosen?.En ?? "hold"} / "+string.Join(" | ",lines.Select(l=>$"{l.Text} ({l.Score:F3})")));
        }
        Console.WriteLine($"MIXED complete spelling {full}/{total}, exact base {baseOk}/{total}, correct pair {selected}/{total}");
        if(full==0||baseOk==0||selected==0)throw new Exception("mixed OCR");
    }
    public static void Run(Catalog cat,string[] args){
        var sw=Stopwatch.StartNew();
        using var ocr=new LocalOcr("models");ocr.Prepare(false);
        Console.WriteLine("OCR ready "+sw.ElapsedMilliseconds);
        void Read(SKBitmap img,string title,bool guide,bool en,float x,float y, bool details){
            sw.Restart();
            var lines=ocr.Read(img,guide,en,x,y);
            var sel=cat.DetectItem(lines,x,y);var g=cat.DetectZone(lines.Select(l=>l.Text));
            Console.WriteLine($"[{sw.ElapsedMilliseconds,4}ms] {title} => "+(guide?g.Current?.Kr+" / "+g.Current?.Quest:sel.Chosen?.En+" x"+sel.Info.Count+" "+sel.Info.Summary+" "+sel.Message)+" | "+string.Join(" / ",lines.Take(7).Select(l=>l.Text)));
            if(details)foreach(var l in lines)Console.WriteLine($"  {l.X},{l.Y} {l.W}x{l.H} {l.Score:0.00} {l.Tone} {l.Text}");
            img.Dispose();
        }
        if(args.Contains("ocr")){
            foreach(var en in new[]{false,true}){
                var diag=Diagnostics.Run(cat,ocr,en);Console.WriteLine("SELF "+en+" "+diag.Report);
                if(!diag.Passed)throw new Exception(diag.Report);
            }
            Mixed(ocr,cat);
            foreach(int size in new[]{23,17}) {
                Read(Diagnostics.Sample(true,false,"발굴터","몬스터 레벨 56",size,"두건 쓴 자와 대화"),"발굴터",true,false,0,0,false);
                Read(Diagnostics.Sample(true,true,"The Excavation","Monster Level 56",size,"Witness the Hooded One"),"The Excavation",true,true,0,0,false);
                Read(Diagnostics.Sample(false,false,"엑잘티드 오브","중첩 개수: 12/20",size),"엑잘",false,false,550,340,false);
                Read(Diagnostics.Sample(false,false,"제왕의 오브","중첩 개수: 2/20",size),"제왕",false,false,550,340,false);
                Read(Diagnostics.Sample(false,false,"전쟁광 활","아이템 레벨: 82",size,"홈: S S S","품질: +20%"),"전쟁광",false,false,550,340,false);
                Read(Diagnostics.Sample(false,false,"슬리버텅","룬벼림 맹신자 활",size),"슬리버텅",false,false,550,340,false);
                Read(Diagnostics.Sample(false,true,"Exalted Orb","Stack Size: 10/20",size),"Exalted",false,true,550,340,false);
            }
        }
        if(args.Contains("regions")){
            foreach(bool en in new[]{false,true}){
                int cases=0,ok=0,falseHit=0;
                foreach(var p in cat.Pages.DistinctBy(p=>p.Kr)){
                    var name=en?p.En:p.Kr;
                    using var g=Diagnostics.Sample(true,en,name,en?"Monster Level 59":"몬스터 레벨 59",19);
                    var lines=ocr.Read(g,true,en,0,0);
                    var pick=cat.DetectZone(lines.Where(t=>t.Score>.56).Select(t=>t.Text));cases++;
                    if(pick.Current?.Kr==p.Kr){ok++;continue;}
                    if(pick.Current!=null)falseHit++;
                    Console.WriteLine("MISS "+name+" => "+pick.Current?.Kr+" / "+string.Join(" | ",lines.Select(t=>t.Text)));
                }
                Console.WriteLine("ZONES English="+en+" "+ok+"/"+cases+" wrong="+falseHit);
            }
        }
        if(args.Contains("fixture")){
            string dir="../PoEPriceCheck/Fixtures/screens";
            var list=args.Contains("all")?Directory.GetFiles(dir,"*.jpg").Select(path=>Path.GetFileNameWithoutExtension(path)).Where(n=>!n.StartsWith("poe1")):
                new[]{"currency_regal","stash_currency_exalted","stash_currency_chaos","stash_unique_bow","stash_unique_blackheart"};
            foreach(var file in list){
                using var meta=JsonDocument.Parse(File.ReadAllText(Path.Combine(dir,file+".expected.json")));
                var img=SKBitmap.Decode(Path.Combine(dir,file+".jpg"));var root=meta.RootElement;
                var (x,y)=root.TryGetProperty("cursor",out var pos)?(pos[0].GetSingle(),pos[1].GetSingle()):(img.Width*.5f,img.Height*.5f);
                Read(img,file,false,true,x,y,args.Contains("verbose"));
            }
        }
    }
}

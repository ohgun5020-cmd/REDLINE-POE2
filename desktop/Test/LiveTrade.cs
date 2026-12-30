using Redline;
using System.Diagnostics;
static class LiveTrade {
    public static async Task Check(Catalog book,Market market,string[] args){
        using var trade=new TradeClient();
        var rates=await market.Rates(true);
        Console.WriteLine("rates "+rates.Info.Stamp+" ex/div "+rates.Info.Rate);
        var tasks=new List<(string,Scope)>{
          ("전쟁광 활 82렙 3홈",Scope.Instant),("전쟁광 활 82렙 3홈",Scope.All),
          ("슬리버텅 맹신자 활",Scope.Instant),("슬리버텅 룬벼림 맹신자 활",Scope.Instant)
        };
        if(args.Contains("rare"))tasks=[("아이템 등급: 희귀\n불꽃 질주\n속박된 샌들\n--------\n아이템 레벨: 79\n이동 속도 30% 증가\n생명력 최대치 +97\n화염 저항 +38%\n냉기 저항 +32%",Scope.Instant)];
        if(args.Contains("gem"))tasks=[("Rarity: Gem\nSkyfall\n--------\nLevel: 20",Scope.Instant)];
        if(args.Contains("one"))tasks=tasks.Take(1).ToList();
        foreach(var (s,scope) in tasks){
            var hit=book.Parse(s);
            if(hit.Chosen==null)throw new InvalidDataException("ambiguous "+s);
            var spec=TradeSpec.Make(book,hit.Chosen,hit.Info,scope)!;
            Console.WriteLine("check "+spec.Title+" "+spec.Criteria+" "+scope+" "+string.Join(' ',spec.Mods.Select(m=>m.Label)));
            try {
                var sw=Stopwatch.StartNew();
                var page=await trade.Find(spec);
                var ordered=PricedPage.Price(page,rates);
                Console.WriteLine($"  {sw.ElapsedMilliseconds}ms  total={page.Total} read={page.Read} matched={page.Matched.Length} priced={ordered.Rows.Length}  low={ordered.Minimum?.Original}  next={ordered.Next?.Original}  ex={ordered.Minimum?.Ex} queryIdLength={page.Id.Length}");
                if(!(await trade.Find(spec)).Cached)throw new Exception("no cache");
                if(args.Contains("show"))Save(ordered,trade.Recent(spec with {Scope=scope.Other()}));
                if(page.Total>0&&ordered.Minimum==null)throw new Exception("No comparable listings for "+spec.Title);
            }catch(TradeProblem ex){Console.WriteLine("STOPOPEN "+ex.Readable);if(ex.InnerException!=null)Console.WriteLine(ex.InnerException.GetType().Name+"  "+ex.InnerException.Message+"\n"+ex.InnerException.StackTrace?.Split('\n').Take(5).Aggregate((a,b)=>a+"\n"+b));Environment.ExitCode=2;break;}
        }
    }
    static void Save(PricedPage p,TradePage? alt){
        var q=p.Page.Spec;
        var card=TradeCards.Result(new Catalog(),new(q.Level,q.Sockets,q.Quality),p,alt==null?null:PricedPage.Price(alt,p.Rates));
        using var image=Render.Price(card,1.4f);
        Directory.CreateDirectory(".build/design");
        string file=q.White?"bow":q.Unique?q.Item.Base.StartsWith("Runeforged")?"rune":"unique":q.Gem?"gem":"rare";
        Render.SavePng(image,".build/design/live-"+file+"-"+q.Scope+".png");
    }
}

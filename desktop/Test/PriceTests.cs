using Redline;
using System.Text.Json;
using System.Diagnostics;

static class PriceTests {
    record Fixture(Dictionary<string,decimal> Rates, Group[] Groups);
    record Group(string Item,string Scope,Ask[] Asks);
    record Ask(decimal Amount,string Unit,decimal Ex);
    public static void Run(Catalog catalog,Conversion builtIn,bool render){
        int count=0;
        void Verify(bool result,string label){
            if(!result)throw new InvalidOperationException(label);
            count++;
        }
        var input=JsonSerializer.Deserialize<Fixture>(File.ReadAllText("Test/Fixtures/price-samples.json"))!;
        var rates=new Dictionary<string,decimal>();
        foreach(var (k,v) in input.Rates)rates[k switch{
            "divine"=>"Divine Orb","exalted"=>"Exalted Orb","aug"=>"Orb of Augmentation",
            "chaos"=>"Chaos Orb","transmute"=>"Orb of Transmutation",_=>throw new Exception("unknown fixture unit")
        }]=v;
        var now=DateTimeOffset.UtcNow;
        var fx=new Conversion(catalog,rates,new Quote(1,input.Rates["divine"],true,false,now));
        Verify(input.Groups.Length==6&&input.Groups.Sum(g=>g.Asks.Length)==60,"test group size");
        PricedPage? first=null;
        foreach(var group in input.Groups){
            var parsed=catalog.Parse(group.Item);
            var scope=Enum.Parse<Scope>(group.Scope);
            var spec=TradeSpec.Make(catalog,parsed.Chosen!,parsed.Info,scope)!;
            var asks=group.Asks.Reverse().Select(x=>new PublicAsk(x.Amount,x.Unit,82,3,0,null)).ToArray();
            var source=new TradePage(spec,"sample",asks.Length,asks.Length,asks,now);
            var p=PricedPage.Price(source,fx);
            first??=p;
            Verify(p.Rows.Length==10&&p.Unpriced==0&&p.Third!=null,"exact sample count");
            for(int i=0;i<p.Rows.Length;i++)Verify(p.Rows[i].Ex==group.Asks[i].Ex,"currency and sorted sample "+i);
            Verify(p.Median==(group.Asks[4].Ex+group.Asks[5].Ex)/2m,"reference median");
            var card=TradeCards.Result(catalog,parsed.Info,p);
            bool hold=spec.White&&scope==Scope.All;
            Verify(hold==p.Sample.Hold&&(card.Tier==0)==hold,"outlier grade hold");
            Verify(card.Detail.Contains("2위")&&card.Detail.Contains("3위")&&card.Detail.Contains("중앙값"),"detail");
            if(hold)Verify(card.Primary=="1 엑잘"&&card.Hint.Contains("3배")&&p.Next?.Ex>200,"true lowest remains");
            if(render){
                using var img=Render.Price(card with {Source="QA 표본  ·  과거 매물 10건  ·  실시간 가격 아님"},1.5f);
                Render.SavePng(img,".build/design/trade-"+(spec.White?"base":spec.Item.Base.StartsWith("Rune")?"runeforged":"zealot")+"-"+scope+".png");
            }
        }
        foreach(var n in new[]{1,2}){
            var s=PriceSample.From(Enumerable.Repeat(12m,n));
            Verify(s.Sparse&&s.Hold&&s.Median==12m,"insufficient samples");
        }
        Verify(PriceSample.From([10,10,11,14]) is {LargeGap:false,Hold:false,Median:10.5m},"duplicates");
        Verify(PriceSample.From([1,3,7]).LargeGap&&!PriceSample.From([1,2.99m,7]).LargeGap,"gap threshold");
        Verify(PriceSample.From([]) is {Count:0,Hold:true,Median:null},"empty");
        var p1=builtIn.Compare("15엑잘\n10엑잘\n12엑잘","1엑잘");
        Verify(p1.Instant?.Price==10&&p1.Both?.Price==1&&p1.Instant?.Price==10,"manual switch");
        Verify(p1.InstantSample.Median==12&&p1.BothSample.Median==11,"manual median");
        Verify(Cards.Offers(p1,builtIn,false).Tier==3&&Cards.Offers(p1,builtIn,true).Tier==0,"manual gap");
        var bad=builtIn.Compare("10엑잘;11엑잘;12엑잘","-1엑잘;0엑잘;3없는화폐");
        Verify(!bad.InstantSample.Hold&&bad.BothSample is {Hold:true,Unknown:1,Invalid:2},"unknown or invalid input");
        Verify(Cards.Offers(builtIn.Compare("0.99엑잘;1엑잘;1엑잘",""),builtIn,false,"고유",true).Tag.Contains("옵션 확인"),"low unique");
        var sw=Stopwatch.StartNew();
        long start=GC.GetTotalMemory(true);
        for(int i=0;i<100;i++){
            var p=PricedPage.Price(first!.Page,fx);
            var card=TradeCards.Result(catalog,new(82,3),p);
            Verify(p.Rows.Length==10&&card.Tier==0,"offline repetition");
        }
        long end=GC.GetTotalMemory(true);
        Console.WriteLine($"PRICE {count} checks, 60 historical samples, 100 offline repricings {sw.Elapsed.TotalMilliseconds:F1}ms, managed bytes {start} -> {end}");
    }
}

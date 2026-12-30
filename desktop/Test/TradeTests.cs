using System.Net;
using System.Text.Json;
using System.Text;
using Redline;

internal sealed class QuoteFixture:HttpMessageHandler {
    internal List<(string path,string body)> Reads=[];
    public string Search="""{"id":"abc123","total":32,"result":["id01","id02","id03","id04","id05","id06","id07","id08","id09","id10","id11"]}""";
    public string Fetch="""{"result":[]}""";
    public int Status=200;
    public int Delay=0;
    public int Cooldown=0;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) {
        if(request.Headers.Authorization!=null||request.Headers.Contains("Cookie"))throw new Exception("Unexpected authentication");
        if(request.RequestUri?.Host!="www.pathofexile.com")throw new Exception("Unexpected host");
        Reads.Add((request.RequestUri.AbsolutePath,request.Content==null?"":await request.Content.ReadAsStringAsync(token)));
        if(Status==-1)throw new HttpRequestException("offline");
        if(Status==-2)throw new TaskCanceledException("test timeout");
        if(Delay>0)await Task.Delay(Delay,token);
        var response=new HttpResponseMessage((HttpStatusCode)Status){Content=new StringContent(request.Method==HttpMethod.Get?Fetch:Search,Encoding.UTF8,"application/json")};
        if(Cooldown>0)response.Headers.Add("Retry-After",Cooldown.ToString());
        return response;
    }
    internal static object Listing(int id,decimal amount,string unit,string b="Warmonger Bow",string rare="Normal",int ilvl=82,int holes=3,int quality=20,
        bool corrupt=false,bool mirror=false,string name="",bool identified=true) =>new{
        id="id"+id,listing=new{price=new{amount,currency=unit}},
        item=new{ilvl,rarity=rare,name,baseType=b,corrupted=corrupt,mirrored=mirror,identified,sockets=Enumerable.Range(0,holes).Select(x=>new{}),
        properties=new[]{new{name="Quality",values=new object[][]{["+"+quality+"%",1]}}}}
    };
    internal static string Payload(params object?[] entries)=>JsonSerializer.Serialize(new{result=entries});
}
internal static class TradeTests {
    internal static async Task Run(Catalog c){
        int n=0;
        void Check(bool ok,string msg){if(!ok)throw new Exception("FAIL "+msg);n++;}
        var f=new QuoteFixture();
        var when=DateTimeOffset.UtcNow;
        using var client=new TradeClient(f,()=>when);
        TradeSpec Spec(string text,Scope s=Scope.Instant){
            var p=c.Parse(text);
            return TradeSpec.Make(c,p.Chosen??throw new Exception("No choice "+text),p.Info,s)??throw new Exception("no spec "+text);
        }
        var rate=new Conversion(c,new Dictionary<string,decimal>{{"Chaos Orb",22m},{"Regal Orb",.875m}},new(1m,370m,true,false,when));
        var test=Spec("전쟁광 활 82렙 3홈 20%");
        f.Fetch=QuoteFixture.Payload(QuoteFixture.Listing(1,1,"divine"),QuoteFixture.Listing(2,18,"chaos"),
            QuoteFixture.Listing(3,24,"exalted"),QuoteFixture.Listing(4,.2m,"exalted",ilvl:81),
            QuoteFixture.Listing(5,.1m,"exalted",holes:2),QuoteFixture.Listing(6,.05m,"exalted",quality:19),
            QuoteFixture.Listing(7,1,"exalted",b:"Warbow"),QuoteFixture.Listing(8,1,"exalted",mirror:true),
            QuoteFixture.Listing(9,1,"exalted",corrupt:true),QuoteFixture.Listing(10,1,"exalted",rare:"Magic"));
        var a=await client.Find(test);var best=PricedPage.Price(a,rate);
        Check(!a.Cached&&a.Total==32&&a.Read==10&&a.Rejected==7&&a.Matched.Length==3,"filter");
        Check(best.Minimum?.Ex==24m&&best.Next?.Ex==370m&&best.LargeGap,"not first, exchange, gap");
        Check(f.Reads.Count==2&&f.Reads.Last().path.EndsWith("id10"),"one page only");
        Check(f.Reads.First().body.Contains("securable")&&!f.Reads.First().body.Contains("전쟁광"),"id and numeric only");
        Check((await client.Find(test)).Cached&&f.Reads.Count==2,"cache");
        var alt=test with {Scope=Scope.All};
        f.Fetch=QuoteFixture.Payload(QuoteFixture.Listing(1,1,"exalted"));
        var b=await client.Find(alt);
        Check(f.Reads.Count==4&&f.Reads[2].body.Contains("available")&&PricedPage.Price(b,rate).Minimum?.Ex==1m,"scope split");
        Check(client.Recent(test with{Level=81})==null&&client.Recent(test with{Sockets=1})==null&&client.Recent(test with{Quality=null})==null,"cache conditions");
        when=when.AddSeconds(90);Check(client.Recent(test)==null,"expiration");
        Check(test.Url("abc123").EndsWith("/abc123")&&!test.Url("https://example.com").Contains("example.com"),"link protection");
        var longSearch=Reading.Search(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{id=new string('a',251),result=new[]{"ok"},total=12})));
        Check(longSearch.Id.Length==251&&test.Url(longSearch.Id).EndsWith(longSearch.Id),"long query ID");
        Check(test.Url("bad/").EndsWith("Wraeclast")&&test.Url("bad\n").EndsWith("Wraeclast"),"reject slashes and controls");
        var unique=Spec("슬리버텅 맹신자 활");
        var data=Encoding.UTF8.GetBytes(QuoteFixture.Payload(
            QuoteFixture.Listing(1,8,"exalted","Zealot Bow","Unique",name:"Slivertongue"),
            QuoteFixture.Listing(2,2,"exalted","Runeforged Zealot Bow","Unique",name:"Slivertongue"),
            QuoteFixture.Listing(3,1,"exalted","Zealot Bow","Unique",name:"Slivertongue",corrupt:true),
            QuoteFixture.Listing(4,1,"exalted","Zealot Bow","Unique",name:"Different"),
            QuoteFixture.Listing(5,0,"divine","Zealot Bow","Unique",name:"Slivertongue"),null));
        var itemPage=Reading.Listings(unique,"q1",6,data,when);
        Check(itemPage.Matched.Length==1&&itemPage.Matched[0].Amount==8,"same unique");
        var rare=Spec("아이템 등급: 희귀\n불꽃 질주\n속박된 샌들\n--------\n아이템 레벨: 79\n이동 속도 30% 증가\n생명력 최대치 +97\n화염 저항 +38%\n냉기 저항 +32%");
        Check(rare.Rare&&rare.Level==69&&rare.Mods.Length==3,"rare stat group "+string.Join(" ",rare.Mods.Select(x=>x.Label)));
        Check(rare.Mods.Any(m=>m.Title=="이동 속도"&&m.Minimum==27)&&rare.Mods.Any(m=>m.Minimum==63)&&rare.Mods.Any(m=>m.Minimum==87),"stat floors");
        Check(!rare.Serialize().Contains("불꽃")&&!rare.Serialize().Contains("질주"),"no raw text");
        var gem=Spec("Item Class: Skill Gems\nRarity: Gem\nArchmage\n--------\nLevel: 18");
        Check(gem.Gem&&gem.GemLevel==18,"gem");
        var stale=new Conversion(c,new Dictionary<string,decimal>(),new(1m,400m,false,false,DateTimeOffset.UtcNow.AddHours(-10)));
        var single=PricedPage.Price(a with {Matched=[new(8,"divine",82,3,20,null),new(3,"divine",82,3,20,null)]},stale);
        Check(single.SameUnitOnly&&single.Minimum?.Ask.Amount==3&&single.Minimum.Ex==null,"unconverted sorted");
        var unsupported=PricedPage.Price(a with {Matched=[new(1,"unknown",82,3,20,null),new(2,"unknown2",82,3,20,null)]},rate);
        Check(unsupported.Minimum==null&&unsupported.Unpriced==2,"no guessed conversion");
        var blocked=new QuoteFixture{Status=429,Cooldown=123};
        using var limited=new TradeClient(blocked,()=>when);
        for(int i=0;i<2;i++) {
            try{await limited.Find(test);Check(false,"no 429");}catch(TradeProblem err){Check(err.RetryIn>=123,"cooldown");}
        }
        Check(blocked.Reads.Count==1,"no repeated requests");
        var deny=new QuoteFixture{Status=403};
        using var denied=new TradeClient(deny,()=>when);
        for(int i=0;i<2;i++){try{await denied.Find(test);}catch(TradeProblem ex){Check(ex.RetryIn>=300,"deny");}}
        Check(deny.Reads.Count==1,"no login retry");
        foreach(var (code,expected) in new[]{(-1,"연결"),(-2,"지연"),(400,"조건"),(422,"조건"),(500,"서버 오류"),(503,"서버 오류"),(504,"서버 오류")}){
            var fault=new QuoteFixture{Status=code};
            using var broken=new TradeClient(fault,()=>when);
            for(int req=0;req<2;req++){
                try{await broken.Find(test);Check(false,"fault accepted "+code);}
                catch(TradeProblem ex){Check(ex.Message.Contains(expected)&&ex.RetryIn>0,"fault "+code);}
            }
            Check(fault.Reads.Count==1,"no retry storm "+code);
        }
        var noResults=new QuoteFixture{Search="""{"id":"empty1","total":0,"result":[]}"""};
        using var empty=new TradeClient(noResults,()=>when);
        var none=await empty.Find(test);Check(none.Total==0&&none.Matched.Length==0&&noResults.Reads.Count==1,"empty");
        var delayed=new QuoteFixture{Delay=200};
        using var timeout=new CancellationTokenSource(10);
        using var slow=new TradeClient(delayed,()=>when);
        try{await slow.Find(test,timeout.Token);Check(false,"cancellation");}catch(OperationCanceledException){Check(delayed.Reads.Count<2,"cancelled before fetch");}
        var card=TradeCards.Result(c,new(82,3,20),best);
        Check(card.Primary=="24 엑잘"&&card.Tier==0&&card.Tag.Contains("시세 확인 필요")&&card.Hint.Contains("3배")&&card.Detail.Contains("중앙값"),"visible low and warning");
        var emptyCard=TradeCards.Result(c,new(82,3,20),PricedPage.Price(none,rate));
        Check(emptyCard.Tier==0&&emptyCard.Tag.Contains("미확인")&&emptyCard.Detail.Contains("SSS"),"no results, keep crafting protection");
        var noFx=TradeCards.Result(c,new(82,3,20),single);
        Check(noFx.Primary=="3 신성"&&noFx.Tier==0,"show native amount without FX");
        var noTrade=TradeCards.Unavailable(c,unique,new(),new Quote(100,370,true,false,when),"거래소 제한");
        Check(noTrade.Tier==0&&noTrade.Detail.Contains("참고가")&&!noTrade.Primary.Contains("엑잘"),"no reference as floor");
        var advanced=Spec("Rarity: Rare\nSpeed Walkers\nBound Sandals\n--------\nBoots: Item Level 81\n+18% to Fire Resistance\n+80(70-84) to maximum Life\n30% increased Movement Speed\n+40(36-40)% to Fire Resistance\n+18(16-20)% to Cold Resistance");
        Check(advanced.Level==71&&advanced.Mods.Any(m=>m.Minimum==72)&&advanced.Mods.Any(m=>m.Minimum==68),"advanced mode gear and totals");
        var corrupted=Spec("아이템 등급: 고유\n슬리버텅\n맹신자 활\n--------\n타락");
        Check(corrupted.Corrupt&&corrupted.Serialize().Contains("\"corrupted\":{\"option\":\"true\"}"),"corrupt spec");
        Check(!TradeCards.Unavailable(c,corrupted,new(Corrupt:true),new Quote(100m,320m,false,false,when),"없음").Detail.Contains("참고가"),"no unrelated fallback");
        var magic=Spec("Rarity: Magic\nEnchanted Ruby of Regeneration\n--------\nItem Level: 65");
        Check(magic.Item.En=="Ruby"&&magic.Rarity=="magic"&&magic.JustBase,"magic suffix");
        var unknown=Spec("Rarity: Magic\nNoble Tower Shield\n--------\nUnidentified (Tier 5)");
        Check(unknown.Unidentified&&unknown.Tier==5&&unknown.Serialize().Contains("unidentified_tier"),"unidentified");
        var misread=Spec("Rarity: Rare\nGloom Pillar\nChiming Staff\n--------\n42 to Level of All Physical Spell Skills\n25% increased Cast Speed");
        Check(!misread.Mods.Any(m=>m.Minimum==37)&&misread.Mods.Any(m=>m.Minimum==22),"OCR outlier removed");
        Check(TradeCards.Result(c,new(82,3,20,NameEstimated:true),best).Tier==0,"estimated needs review");
        Check(c.Parse("Rarity: Magic\nBlue Cow\n--------\nItem Level: 45").Chosen==null,"unknown belongs to no base");
        var gemData=Enumerable.Range(17,3).Select(m=>(object)new{id="gem"+m,listing=new{price=new{amount=m,currency="exalted"}},
           item=new{rarity="Gem",baseType="Archmage",properties=new[]{new{name="Level",values=new object[][]{[m.ToString(),0]}}}}}).ToArray();
        var gemPage=Reading.Listings(gem,"gem",3,Encoding.UTF8.GetBytes(QuoteFixture.Payload(gemData)),when);
        Check(gemPage.Matched.Length==2&&gemPage.Matched[0].GemLevel==18,"gem level check");
        Check(Spec("전쟁광 활 82렙 3홈").CriteriaKey==Spec("Warmonger Bow ilvl 82 3홈",Scope.All).CriteriaKey,"same matching");
        Check(Spec("전쟁광 활 82렙 3홈").CriteriaKey!=Spec("전쟁광 활 81렙 3홈").CriteriaKey,"different base levels");
        Check(TradeSpec.Make(c,c.Currency("엑잘")!,new(),Scope.Instant)==null,"exchange separate");
        Check(TradeSpec.Make(c,test.Item,new(101),Scope.Instant)==null,"invalid blocked");
        Check(TradeSpec.Make(c,new("base","기타","arbitrary"),new(),Scope.Instant)==null,"never send unknown item");
        Check(TradeSpec.Make(c,test.Item,new(Special:true),Scope.Instant)==null,"unknown tone blocked");
        using var market=new Market(c);
        var failure=new PriceCheck(c,denied,market);
        var unavailable=await failure.Read(test,new(82,3,20),false,CancellationToken.None);
        Check(unavailable.Listings==null&&unavailable.Card.Tier==0&&unavailable.Card.Tag=="최저가 미확인"&&deny.Reads.Count==1,"blocked view");
        for(int w=600;w<=3900;w+=300)foreach(int cursor in new[]{0,w/3,w-1}){
            var pair=GameWindow.ItemBounds(w,w*9/16,cursor);
            Check(pair.start>=0&&pair.end<=w&&pair.start<=cursor&&cursor<pair.end&&pair.end-pair.start>=Math.Min(980,w),"region edge "+cursor);
        }
        Console.WriteLine($"TRADE {n} checks OK");
    }
}

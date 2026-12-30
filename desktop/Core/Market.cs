using System.Text.Json;
using System.Net;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Redline;

public sealed record Quote(decimal Unit,decimal Rate,bool Updated,bool Thin,DateTimeOffset Time) {
    public string Stamp=>(Updated?"갱신 ":"내장 ")+Time.ToOffset(TimeSpan.FromHours(9)).ToString("MM.dd HH:mm")+" KST";
}
public sealed record Offer(decimal Price,decimal Number,string Currency) {
    public string Short=>Currency=="엑잘"?Catalog.Ex(Price):Catalog.Number(Number)+" "+Currency+"  ·  "+Catalog.Ex(Price);
}
public sealed record Compared(Offer? Instant,Offer? Both,int InstantCount,int DirectCount,int Invalid,
                              PriceSample InstantSample,PriceSample BothSample);
public sealed class Market(Catalog catalog):IDisposable {
    sealed record Point(decimal Divine,bool Thin);
    sealed record Sheet(DateTimeOffset Stamp,decimal Rate,Dictionary<string,Point> Data,Dictionary<string,string> Units);
    readonly HttpClient http=new(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.All,UseCookies=false,AllowAutoRedirect=false})
        {Timeout=TimeSpan.FromSeconds(6),MaxResponseContentBufferSize=8*1024*1024};
    readonly Dictionary<string,Sheet> sheets=new();
    readonly Dictionary<string,DateTimeOffset> waitUntil=new();
    readonly SemaphoreSlim gate=new(1);
    public string TradeUrl=>"https://poe2.kakaogames.com/trade2/search/poe2/"+Uri.EscapeDataString(catalog.Db.League);
    public string NinjaUrl=>"https://poe.ninja/poe2/economy/"+Catalog.Fold(catalog.Db.League)+"/currency";
    static string Id(string name,string b="",bool corrupted=false)=>name+"\t"+b+"\t"+corrupted;
    static decimal Value(JsonElement e,string name)=>e.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetDecimal(out var n)&&n>0&&n<=1000000000m?n:0;
    static string Str(JsonElement e,string name)=>e.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    static Sheet ReadSheet(byte[] bytes,bool exchange) {
        using var doc=JsonDocument.Parse(bytes);
        var root=doc.RootElement;
        var core=root.GetProperty("core");
        if(Str(core,"primary")!="divine")throw new InvalidDataException("가격 단위 확인 필요");
        decimal rate=Value(core.GetProperty("rates"),"exalted");
        var dict=new Dictionary<string,Point>();
        var map=new Dictionary<string,string>();
        if(exchange) {
            foreach(var item in root.GetProperty("items").EnumerateArray())map[Str(item,"id")]=Str(item,"name");
            foreach(var line in root.GetProperty("lines").EnumerateArray()){
                decimal price=Value(line,"primaryValue");
                if(!map.TryGetValue(Str(line,"id"),out var n)||price==0||n=="")continue;
                dict[Id(n)]=new(price,Value(line,"volumePrimaryValue")<Math.Max(.5m,2*price));
            }
        } else {
            foreach(var line in root.GetProperty("lines").EnumerateArray()){
                decimal price=Value(line,"divineValue");if(price<=0)price=Value(line,"primaryValue");
                string n=Str(line,"name");if(price==0||n=="")continue;
                var corrupt=line.TryGetProperty("corrupted",out var c)&&c.ValueKind==JsonValueKind.True;
                string id=Id(n,Str(line,"baseType"),corrupt);
                dict[id]=new(price,Value(line,"listingCount")<5);
            }
        }
        if(dict.Count==0||rate<=0||rate>1000000m)throw new InvalidDataException("환율 확인 필요");
        return new(DateTimeOffset.UtcNow,rate,dict,map);
    }
    async Task<Sheet?> SheetFor(string cat,bool exchange,CancellationToken token) {
        if(cat==""||!catalog.Db.Prices.Any(p=>p.Cat==cat&&p.Kind==(exchange?"currency":"unique")))return null;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try {
            var now=DateTimeOffset.UtcNow;
            if(sheets.TryGetValue(cat,out var current)&&now-current.Stamp<TimeSpan.FromMinutes(15))return current;
            if(waitUntil.TryGetValue(cat,out var until)&&until>now)return null;
            string path=exchange?"exchange/current":"stash/current/item";
            var url="https://poe.ninja/poe2/api/economy/"+path+"/overview?league="+Uri.EscapeDataString(catalog.Db.League)+"&type="+Uri.EscapeDataString(cat);
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            request.Headers.UserAgent.ParseAdd("REDLINE-Desktop/1.2.0 (personal; PoEPriceCheck port)");
            using var response=await http.SendAsync(request,token).ConfigureAwait(false);
            if(!response.IsSuccessStatusCode){
                waitUntil[cat]=now.Add(response.Headers.RetryAfter?.Delta??TimeSpan.FromMinutes(3));return null;
            }
            var data=ReadSheet(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false),exchange);
            return sheets[cat]=data;
        } catch(OperationCanceledException)when(token.IsCancellationRequested){throw;}
          catch(Exception e)when(e is HttpRequestException or InvalidDataException or JsonException or FormatException or KeyNotFoundException or InvalidOperationException or TaskCanceledException or IOException or OverflowException) {
            waitUntil[cat]=DateTimeOffset.UtcNow.AddMinutes(2);return null;
        } finally {gate.Release();}
    }
    static decimal Convert(string en,decimal div,decimal rate)=>en=="Exalted Orb"?1m:en=="Divine Orb"?rate:div*rate;
    public Quote? Local(Product p)=>p.Kind=="base"||p.Div<=0?null:new(Convert(p.En,p.Div,catalog.Db.Rate),catalog.Db.Rate,false,p.Thin,catalog.Db.Utc);
    public async Task<Quote?> Lookup(Product p,CancellationToken token=default) {
        if(p.Kind=="base"||p.Cat=="")return null;
        var standard=await SheetFor("Currency",true,token).ConfigureAwait(false);
        if(standard==null)return Local(p);
        var s=p.Cat=="Currency"?standard:await SheetFor(p.Cat,p.Kind=="currency",token).ConfigureAwait(false);
        if(s!=null&&s.Data.TryGetValue(Id(p.En,p.Base,p.Corrupt),out var a))
            return new(Convert(p.En,a.Divine,standard.Rate),standard.Rate,true,a.Thin,s.Stamp<standard.Stamp?s.Stamp:standard.Stamp);
        return Local(p);
    }
    public async Task<Conversion> Rates(bool online,CancellationToken token=default) {
        Sheet? sheet=online?await SheetFor("Currency",true,token).ConfigureAwait(false):null;
        var rates=new Dictionary<string,decimal>();
        decimal rate=sheet?.Rate??catalog.Db.Rate;
        foreach(var p in catalog.Db.Prices.Where(p=>p.Cat=="Currency")){
            if(sheet!=null){if(sheet.Data.TryGetValue(Id(p.En),out var a))rates[p.En]=Convert(p.En,a.Divine,rate);}
            else rates[p.En]=Convert(p.En,p.Div,rate);
        }
        rates["Exalted Orb"]=1m;rates["Divine Orb"]=rate;
        return new(catalog,rates,new(1m,rate,sheet!=null,false,sheet?.Stamp??catalog.Db.Utc),sheet?.Units);
    }
    public void Dispose(){http.Dispose();}
}

public sealed class Conversion(Catalog catalog,IReadOnlyDictionary<string,decimal> rates,Quote info,IReadOnlyDictionary<string,string>? units=null) {
    public Quote Info=>info;
    public decimal? ToEx(string currency,decimal amount,bool countOld=false) {
        if(amount<=0 || amount>1000000000m)return null;
        if(currency=="exalted")return amount;
        if(!countOld&&DateTimeOffset.UtcNow-info.Time>TimeSpan.FromHours(2))return null;
        if(currency=="divine")return info.Rate>0&&info.Rate<=decimal.MaxValue/1000000000m?amount*info.Rate:null;
        var name=CurrencyName(currency);
        return rates.TryGetValue(name,out var n)&&n>0&&n<=decimal.MaxValue/1000000000m?amount*n:null;
    }
    string CurrencyName(string id){
        if(units!=null&&units.TryGetValue(id,out var found))return found;
        return id switch{
            "chaos"=>"Chaos Orb","regal"=>"Regal Orb","vaal"=>"Vaal Orb","annul"=>"Orb of Annulment",
            "alch"=>"Orb of Alchemy","mirror"=>"Mirror of Kalandra","aug"=>"Orb of Augmentation",
            "transmute"=>"Orb of Transmutation","chance"=>"Orb of Chance","gcp"=>"Gemcutter's Prism",
            "artificers"=>"Artificer's Orb","divine"=>"Divine Orb","exalted"=>"Exalted Orb",_=>""
        };
    }
    public string Label(string id)=>id switch{
        "divine"=>"신성","exalted"=>"엑잘","chaos"=>"카오스","regal"=>"제왕","vaal"=>"바알","annul"=>"소멸",
        _=>catalog.Currency(CurrencyName(id))?.Kr??id
    };
    static readonly Regex Price=new(@"^\s*(?:~(?:price|b/o)\s+)?(?<a>(?:[0-9]{1,3}(?:,[0-9]{3})+|[0-9]{1,8})(?:\.[0-9]{1,6})?)\s*(?<b>[a-zA-Z가-힣][a-zA-Z가-힣 ]{0,55}?)(?:\s*개)?\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(80));
    public Offer? Parse(string s) {
        if(s.Length>100)return null;
        var m=Price.Match(s);
        if(!m.Success||!decimal.TryParse(m.Groups["a"].Value,NumberStyles.Number,CultureInfo.InvariantCulture,out var n)||n<=0||n>99999999)return null;
        var item=catalog.Currency(m.Groups["b"].Value);
        if(item==null||!rates.TryGetValue(item.En,out var rate)||rate<=0||rate>decimal.MaxValue/100000000m)return null;
        string label=item.En switch{"Exalted Orb"=>"엑잘","Divine Orb"=>"신성","Chaos Orb"=>"카오스","Regal Orb"=>"제왕",_=>item.Kr};
        return new(n*rate,n,label);
    }
    public Compared Compare(string instant,string direct) {
        int invalid=0,unknown=0;
        Offer[] Read(string body){
            var values=new List<Offer>();
            foreach(var line in body.Split(['\n',';','|'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)){
                var x=Parse(line);
                if(x!=null){values.Add(x);continue;}
                var match=line.Length<=100?Price.Match(line):Match.Empty;
                if(match.Success&&decimal.TryParse(match.Groups["a"].Value,NumberStyles.Number,CultureInfo.InvariantCulture,out var n)&&n>0&&n<=99999999)
                    unknown++;
                else invalid++;
            }
            return values.OrderBy(p=>p.Price).ToArray();
        }
        var i=Read(instant);
        var one=PriceSample.From(i.Select(p=>p.Price),invalid,unknown);
        var d=Read(direct);
        var all=i.Concat(d).OrderBy(p=>p.Price).ToArray();
        return new(i.FirstOrDefault(),all.FirstOrDefault(),i.Length,d.Length,invalid+unknown,one,
                   PriceSample.From(all.Select(p=>p.Price),invalid,unknown));
    }
}

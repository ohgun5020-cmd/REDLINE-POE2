using System.Text.Json;
using System.Text.RegularExpressions;

namespace Redline;

public sealed record PublicAsk(decimal Amount,string Unit,int? Level,int Sockets,int Quality,DateTimeOffset? Listed,int? GemLevel=null);
public sealed record TradePage(TradeSpec Spec,string Id,int Total,int Read,PublicAsk[] Matched,DateTimeOffset When,bool Cached=false) {
    public int Rejected=>Math.Max(0,Read-Matched.Length);
    public string Web=>Spec.Url(Id);
    public bool IsCurrent(DateTimeOffset now)=>now-When>=TimeSpan.Zero&&now-When<TimeSpan.FromSeconds(90);
}
public sealed record PricedAsk(PublicAsk Ask,string Unit,decimal? Ex) {
    public string Original=>Catalog.Number(Ask.Amount)+" "+Unit;
    public string Converted=>Ex is decimal ex?Catalog.Ex(ex):"환율 미확인";
    public string Detail=>string.Join(" · ",new[]{Ask.GemLevel is int gem?"젬 "+gem+"레벨":Ask.Level is int l?"레벨 "+l:null,Ask.Sockets>0?Ask.Sockets+"홈":null,
        Ask.Quality>0?"품질 "+Ask.Quality+"%":null}.OfType<string>());
}
// Only pricing and item properties survive parsing. Never collect account, character or whisper fields.
public sealed record PricedPage(TradePage Page,Conversion Rates,PricedAsk[] Rows,int Unpriced,bool SameUnitOnly) {
    public PricedAsk? Minimum=>Rows.Length>0?Rows[0]:null;
    public PricedAsk? Next=>Rows.Length>1?Rows[1]:null;
    public PricedAsk? Third=>Rows.Length>2?Rows[2]:null;
    public PriceSample Sample=>PriceSample.From(Rows.Select(r=>SameUnitOnly?r.Ask.Amount:r.Ex??0m),0,SameUnitOnly?Rows.Length:Unpriced);
    public bool LargeGap=>Sample.LargeGap;
    public decimal? Median=>Sample.Median;
    public string Caption=>Page.Spec.Scope.Caption();
    public string Comparison=>Rows.Length==0?"비교 불가":Rows.Length+"건 중 최저가";
    public static PricedPage Price(TradePage page,Conversion rates) {
        var rows=page.Matched.Where(a=>a.Amount>0&&a.Unit.Length>0)
            .Select(a=>new PricedAsk(a,rates.Label(a.Unit),rates.ToEx(a.Unit,a.Amount))).ToArray();
        var priced=rows.Where(r=>r.Ex>0).OrderBy(r=>r.Ex).ThenByDescending(r=>r.Ask.Listed).ToArray();
        if(priced.Length==0&&rows.Length>0&&rows.Select(r=>r.Ask.Unit).Distinct().Count()==1)
            return new(page,rates,rows.OrderBy(r=>r.Ask.Amount).ToArray(),0,true);
        return new(page,rates,priced,rows.Length-priced.Length,false);
    }
}
internal static partial class Reading {
    static bool Get(JsonElement j,string n,out JsonElement v){
        v=default;return j.ValueKind==JsonValueKind.Object&&j.TryGetProperty(n,out v);
    }
    static string Text(JsonElement j,string n)=>Get(j,n,out var e)&&e.ValueKind==JsonValueKind.String?e.GetString()??"":"";
    static int? Num(JsonElement j,string n)=>Get(j,n,out var e)&&e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out int m)?m:null;
    static bool? Flag(JsonElement j,string n)=>Get(j,n,out var e)&&e.ValueKind is JsonValueKind.True or JsonValueKind.False?e.GetBoolean():null;
    static int ValueProperty(JsonElement item,bool gemLevel=false){
        if(!Get(item,"properties",out var props)||props.ValueKind!=JsonValueKind.Array)return 0;
        foreach(var p in props.EnumerateArray()){
            var key=Text(p,"name");
            if(gemLevel){
                if(!key.Equals("Level",StringComparison.OrdinalIgnoreCase)&&key!="레벨")continue;
            }else if(!key.Contains("Quality",StringComparison.OrdinalIgnoreCase)&&!key.Contains("품질")&&!key.Contains("퀄리티"))continue;
            if(!Get(p,"values",out var vs)||vs.ValueKind!=JsonValueKind.Array||vs.GetArrayLength()<1)continue;
            if(vs[0].ValueKind!=JsonValueKind.Array||vs[0].GetArrayLength()==0||vs[0][0].ValueKind!=JsonValueKind.String)continue;
            string n=Regex.Match(vs[0][0].GetString()??"",@"\d{1,3}").Value;
            if(int.TryParse(n,out int amount)&&amount<=100)return amount;
        }
        return 0;
    }
    internal static (string Id,int Total,string[] Keys) Search(byte[] data){
        using var json=JsonDocument.Parse(data);
        var root=json.RootElement;string id=Text(root,"id");
        if(!Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{1,4096}\z")||!Get(root,"result",out var ids)||ids.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Unexpected search response.");
        var keys=ids.EnumerateArray().Where(e=>e.ValueKind==JsonValueKind.String).Select(e=>e.GetString()??"")
            .Where(s=>Regex.IsMatch(s,@"\A[A-Za-z0-9_-]{1,512}\z")).Distinct(StringComparer.Ordinal).Take(10).ToArray();
        int total=Num(root,"total")??ids.GetArrayLength();
        if(total>0&&keys.Length==0)throw new InvalidDataException("No readable listing IDs.");
        return(id,Math.Max(0,total),keys);
    }
    internal static TradePage Listings(TradeSpec spec,string queryId,int total,byte[] data,DateTimeOffset now) {
        using var json=JsonDocument.Parse(data);
        if(!Get(json.RootElement,"result",out var list)||list.ValueKind!=JsonValueKind.Array)throw new InvalidDataException("Unexpected listing response.");
        var valid=new List<PublicAsk>();var seen=new HashSet<string>();
        int read=0;
        foreach(var row in list.EnumerateArray().Take(10)) {
            read++;
            string id=Text(row,"id");
            if(id.Length>0&&!seen.Add(id))continue;
            if(!Get(row,"listing",out var listing)||!Get(listing,"price",out var price)||!Get(row,"item",out var item))continue;
            if(!Get(price,"amount",out var a)||a.ValueKind!=JsonValueKind.Number||!a.TryGetDecimal(out var amount)||amount<=0||amount>1000000000m)continue;
            string unit=Text(price,"currency");
            if(!Regex.IsMatch(unit,"^[a-zA-Z0-9._-]{1,64}$"))continue;
            string b=Text(item,"baseType");if(b.Length==0)b=Text(item,"typeLine");
            if(!b.Equals(spec.BaseName,StringComparison.OrdinalIgnoreCase))continue;
            if(spec.Unique&&!string.Equals(Text(item,"name"),spec.Item.En,StringComparison.OrdinalIgnoreCase))continue;
            string rarity=Text(item,"rarity").ToLowerInvariant();
            if(!spec.Gem&&rarity!=spec.Rarity)continue;
            if(spec.Gem&&rarity is "unique" or "rare" or "magic")continue;
            if((Flag(item,"corrupted")??false)!=spec.Corrupt||(Flag(item,"mirrored")??false)!=spec.Mirrored)continue;
            bool? identified=Flag(item,"identified");
            if(identified.HasValue&&(spec.Rare||spec.Unique||spec.Unidentified)&&identified.Value==spec.Unidentified)continue;
            int? level=Num(item,"ilvl");
            int sockets=Get(item,"sockets",out var so)&&so.ValueKind==JsonValueKind.Array?so.GetArrayLength():0;
            int quality=ValueProperty(item);
            int gemLevel=spec.Gem?ValueProperty(item,true):0;
            if(gemLevel>0&&gemLevel<spec.GemLevel)continue;
            if((level??0)<(spec.Level??0)||sockets<(spec.Sockets??0)||quality<(spec.Quality??0))continue;
            DateTimeOffset? stamp=DateTimeOffset.TryParse(Text(listing,"indexed"),out var d)?d:null;
            valid.Add(new(amount,unit,level,sockets,quality,stamp,gemLevel>0?gemLevel:null));
        }
        return new(spec,queryId,total,read,valid.ToArray(),now);
    }
}

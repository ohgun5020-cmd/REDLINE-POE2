using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Redline;

public enum Scope { Instant, All }
public static class Scopes {
    public static string Caption(this Scope s)=>s==Scope.Instant?"즉시 구매만":"즉시 구매 + 직접 거래";
    public static string Short(this Scope s)=>s==Scope.Instant?"즉시 구매":"직접 거래 포함";
    public static string Detail(this Scope s)=>s==Scope.Instant?"판매자 응답 없이 바로 구매":"귓속말로 만나서 사는 매물도 포함";
    public static string Status(this Scope s)=>s==Scope.Instant?"securable":"available";
    public static Scope Other(this Scope s)=>s==Scope.Instant?Scope.All:Scope.Instant;
}
// One on-demand comparison, built only from the embedded game catalogue and numeric properties.
// These are the same query fields used by the personal MIT PoEPriceCheck trade client.
public sealed record TradeSpec {
    public required Product Item{get;init;}
    public required Scope Scope{get;init;}
    public required string League{get;init;}
    public required string BaseName{get;init;}
    public required string Rarity{get;init;}
    public required bool Corrupt{get;init;}
    public required bool Mirrored{get;init;}
    public required bool Unidentified{get;init;}
    public int? Tier{get;init;}
    public int? Level{get;init;}
    public int? Sockets{get;init;}
    public int? Quality{get;init;}
    public int? GemLevel{get;init;}
    public MatchStat[] Mods{get;init;}=[];
    public bool Unique=>Item.Kind=="unique";
    public bool Gem=>Item.Kind=="gem";
    public bool White=>Rarity=="normal";
    public bool Rare=>Rarity is "rare" or "magic";
    public bool JustBase=>Rare&&Mods.Length==0&&!Unidentified;
    public string Title=>Unique?Item.Kr+" · "+Item.BaseKR:Item.Kr;
    public string Category=>Unidentified?"미확인":JustBase?"베이스 시세":Rare?"유사 옵션":Gem?"젬":Unique?"고유":"일반";
    public string Criteria=>string.Join(" · ",new[]{Rarity switch{"unique"=>"동일 고유·베이스","rare"=>"희귀","magic"=>"마법","gem"=>"같은 젬",_=>"일반 흰템"},
        Unidentified?"미확인"+(Tier!=null?" "+Tier+"등급+":""):null,Level!=null?"아이템 레벨 "+Level+"+":null,
        Sockets!=null?Sockets+"홈+":null,Quality!=null?"품질 "+Quality+"%+":null,GemLevel!=null?"젬 레벨 "+GemLevel+"+":null,
        Corrupt?"타락":null,Mirrored?"복제":null,Mods.Length>0?"유사 옵션 "+Mods.Length+"개":null}.OfType<string>());
    public string CriteriaKey=>League+"|"+Rarity+"|"+Item.En+"|"+BaseName+"|"+Criteria+"|"+
        string.Join("|",Mods.Select(f=>f.Id+"="+f.Minimum.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    public string Url(string? id=null) {
        var address="https://poe2.kakaogames.com/trade2/search/poe2/"+Uri.EscapeDataString(League);
        return id!=null&&Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{1,4096}\z")?address+"/"+id:address;
    }
    public static TradeSpec? Make(Catalog book,Product p,ItemInfo info,Scope mode) {
        if(p.Kind is not ("base" or "unique" or "gem")||!book.Items.Contains(p)||p.Unlisted||Catalog.InputError(info,p)!="")return null;
        if(p.Kind=="base"&&info.Rarity is "unique" or "고유")return null;
        string rarity=p.Kind=="gem"?"gem":p.Kind=="unique"?"unique":info.Rarity switch{
            "magic" or "마법"=>"magic","rare" or "희귀"=>"rare",_=>info.Special?"unknown":"normal"};
        if(rarity=="unknown"||p.Kind=="unique"&&info.Unidentified)return null;
        bool rare=rarity is "rare" or "magic";
        bool ordinary=rarity=="normal";
        return new(){
            League=book.Db.League,Scope=mode,Item=p,Rarity=rarity,BaseName=p.Kind=="unique"?p.Base:p.En,
            Corrupt=info.Corrupt||p.Corrupt,Mirrored=info.Mirrored,Unidentified=info.Unidentified,
            Tier=info.Unidentified&&info.UnknownTier is >=1 and <=5?info.UnknownTier:null,
            Level=ordinary?info.Level:rare&&info.Level is int il?Math.Max(il-10,1):null,
            Sockets=info.Sockets>0?info.Sockets:null,Quality=info.Quality>0?info.Quality:null,
            GemLevel=p.Kind=="gem"?info.GemLevel:null,Mods=rare&&!info.Unidentified?info.Mods??[]:[]
        };
    }
    public string Serialize(){
        var types=new Dictionary<string,object>();
        var gear=new Dictionary<string,object>();
        var misc=new Dictionary<string,object>{{"corrupted",new{option=Corrupt?"true":"false"}}};
        if(!Gem) {
            types["rarity"]=new{option=Rarity};
            misc["mirrored"]=new{option=Mirrored?"true":"false"};
        }
        if(Rare||Unidentified)misc["identified"]=new{option=Unidentified?"false":"true"};
        if(Tier.HasValue)misc["unidentified_tier"]=new{min=Tier.Value};
        if(GemLevel.HasValue)misc["gem_level"]=new{min=GemLevel.Value};
        if(Level.HasValue)types["ilvl"]=new{min=Level.Value};
        if(Quality.HasValue)types["quality"]=new{min=Quality.Value};
        if(!Gem&&Sockets.HasValue)gear["total_augment_sockets"]=new{min=Sockets.Value};
        var must=new List<object>();var groups=new List<object>();
        foreach(var f in Mods){
            if(f.Equipment){gear[f.Id]=new{min=f.Minimum};continue;}
            if(f.Also is {Length:>0})groups.Add(new{type="count",value=new{min=1},
               filters=f.Also.Prepend(f.Id).Select(id=>new{id,value=new{min=f.Minimum}}).ToArray()});
            else must.Add(new{id=f.Id,value=new{min=f.Minimum}});
        }
        if(must.Count>0||groups.Count==0)groups.Insert(0,new{type="and",filters=must});
        var filters=new Dictionary<string,object>{{"misc_filters",new{filters=misc}}};
        if(types.Count>0)filters["type_filters"]=new{filters=types};
        if(gear.Count>0)filters["equipment_filters"]=new{filters=gear};
        var query=new Dictionary<string,object>{{"status",new{option=Scope.Status()}},{"type",BaseName},{"stats",groups},{"filters",filters}};
        if(Unique)query["name"]=Item.En;
        return JsonSerializer.Serialize(new{query,sort=new{price="asc"}});
    }
}

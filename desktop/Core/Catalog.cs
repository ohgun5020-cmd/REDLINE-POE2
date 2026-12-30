using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Redline;

public sealed record CatalogFile(string League,string Stamp,DateTimeOffset Utc,decimal Rate,
    Product[] Prices, Product[] Bases, Rule[] Rules, Page[] Guide,string License);
public sealed record Product(string Kind,string Kr,string En,string Cat="",string Base="",string BaseKR="",
    bool Corrupt=false,bool Thin=false,decimal Div=0,int[]? Rules=null,bool Unlisted=false) {
    public string Label=>Kind switch {
        "unique"=>Kr+"  ·  "+BaseKR+(Corrupt?"  ·  타락":""),
        "base"=>Kr+"  ·  장비 베이스",
        "gem"=>Kr+"  ·  스킬·보조 젬",
        _=>Kr+"  ·  화폐거래"
    };
    public override string ToString()=>Label;
}
public sealed record Rule(string Grade,string Reason,int Level,int Quality,int Sockets,int Area) {
    public string Condition=>string.Join(" · ",new[]{Level>0?"아이템 레벨 "+Level+"+":null,
       Sockets>0?Sockets+"홈 이상":null,Quality>0?"품질 "+Quality+"%+":null}.OfType<string>());
}
public sealed record Page(int Act,string Kr,string En,string Quest,string Goal,string Route,string Tag,string Tip,string[] Terms) {
    public override string ToString()=>$"{Act}장   {Kr}  •  {Quest}";
}
public sealed record ItemInfo(int? Level=null,int? Sockets=null,int? Quality=null,int Count=1,
   bool Special=false,bool Corrupt=false,bool Unidentified=false,bool Mirrored=false,string Rarity="",MatchStat[]? Mods=null,int? GemLevel=null,int? UnknownTier=null,bool NameEstimated=false) {
    public bool Blocked=>Special||Corrupt||Unidentified||Mirrored;
    public bool Invalid=>GemLevel is <1 or >40 || Level is <1 or >100 || Sockets is <0 or >6 || Quality is <0 or >40 || Count is <1 or >99999;
    public string Summary=>string.Join("  ·  ",new[]{Level!=null?"레벨 "+Level:null,Sockets!=null?Sockets+"홈":null,
      Quality!=null?"품질 "+Quality+"%":null,Special?"마법·희귀":null,Corrupt?"타락":null,Unidentified?"미확인":null,Mirrored?"복제":null}.OfType<string>());
}
public sealed record Selection(Product[] Rows,ItemInfo Info,bool Exact,string Key="",string Message=""){
    public Product? Chosen => Exact && Rows.Length==1 ? Rows[0] : null;
}
public sealed record WhiteResult(Rule? Matched,Rule? Target,string Missing,bool Blocked);
public sealed record ZoneSelection(Page[] Pages,int Index,bool Certain,string Note="") {
    public Page? Current=>Pages.Length==0?null:Pages[Math.Clamp(Index,0,Pages.Length-1)];
    public ZoneSelection Offset(int n)=>Pages.Length<1?this:this with {Index=(Index+n+Pages.Length)%Pages.Length,Note="직접 선택",Certain=true};
}
public sealed partial class Catalog {
    public CatalogFile Db {get;}
    public Product[] Items {get;}
    public Page[] Pages=>Db.Guide;
    readonly Dictionary<string,List<Product>> names=new();
    readonly Dictionary<string,List<Page>> zones=new();
    readonly Dictionary<Product,string[]> keys=new();
    readonly Dictionary<Page,string[]> questKeys=new();
    static readonly Dictionary<string,string> Alias=new(){
        ["엑잘"]="exaltedorb",["엑잘티드"]="exaltedorb",["엑자일"]="exaltedorb",["엑잘오브"]="exaltedorb",["엑잘티드오브"]="exaltedorb",
        ["제왕"]="regalorb",["리갈"]="regalorb",["신성"]="divineorb",["디바인"]="divineorb",["카오스"]="chaosorb",["소멸"]="orbofannulment",
        ["바알"]="vaalorb",["연금"]="orbofalchemy",["진화"]="orboftransmutation",["div"]="divineorb",["ex"]="exaltedorb",
        ["exa"]="exaltedorb",["exalted"]="exaltedorb",["divine"]="divineorb",["chaos"]="chaosorb",["regal"]="regalorb",
        ["aug"]="orbofaugmentation",["transmute"]="orboftransmutation",["슬리버텅활"]="slivertongue",["실버텅"]="slivertongue"
    };
    public static string Fold(string? raw) {
        if(string.IsNullOrWhiteSpace(raw))return "";
        try {return new(raw.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());}
        catch(ArgumentException){return "";}
    }
    public static string Key(string? s){var f=Fold(s);return Alias.GetValueOrDefault(f,f);}
    static void Add<T>(Dictionary<string,List<T>> index,string key,T row) {
        if(key.Length==0)return;
        if(!index.TryGetValue(key,out var a))index[key]=a=new();
        if(!a.Contains(row))a.Add(row);
    }
    public Catalog() {
        using var stream=typeof(Catalog).Assembly.GetManifestResourceStream("redline.catalog")!;
        Db=JsonSerializer.Deserialize<CatalogFile>(stream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        Items=Db.Prices.Where(x=>x.Kind is "currency" or "unique").Concat(Db.Bases).Concat(LoadTradeData()).ToArray();
        foreach(var p in Items) {
            var n=keys[p]=[Fold(p.Kr),Fold(p.En)];
            foreach(var k in n)Add(names,k,p);
            if(p.Kind=="unique") {
                if(!p.Corrupt){
                    Add(names,n[0]+Fold(p.Base),p);
                    Add(names,n[1]+Fold(p.BaseKR),p);
                }
                Add(names,n[0]+Fold(p.BaseKR)+(p.Corrupt?"타락":""),p);
                Add(names,n[1]+Fold(p.Base)+(p.Corrupt?"corrupted":""),p);
            }
        }
        foreach(var g in Pages) {
            Add(zones,Fold(g.Kr),g);Add(zones,Fold(g.En),g);
            questKeys[g]=g.Terms.Append(g.Quest).Append(g.Goal).Select(Fold).Where(x=>x.Length>0).Distinct().ToArray();
        }
    }
    public Product[] Exact(string text) => names.TryGetValue(Key(text),out var a)?a.ToArray():[];
    public Product? Currency(string text)=>Exact(Fold(text)=="확장"?"Orb of Augmentation":text).FirstOrDefault(p=>p.Kind=="currency"&&p.Cat=="Currency");
    public Product[] Search(string raw,int limit=24) {
        var q=Key(raw);if(q.Length==0)return [];
        if(names.TryGetValue(q,out var list))return list.ToArray();
        return Items.Select(p=>(p,weight:keys[p].Max(k=>k.StartsWith(q,StringComparison.Ordinal)?3:k.Contains(q)?2:0)))
            .Where(t=>t.weight>0).OrderByDescending(t=>t.weight).ThenBy(t=>t.p.Kr.Length).Take(limit).Select(t=>t.p).ToArray();
    }
    public WhiteResult Evaluate(Product p,ItemInfo info) {
        if(p.Kind!="base"||info.Blocked||InputError(info,p)!="")return new(null,null,"",true);
        var rules=(p.Rules??[]).Select(i=>Db.Rules[i]).ToArray();
        var match=rules.FirstOrDefault(r=>info.Level.GetValueOrDefault()>=r.Level && info.Sockets.GetValueOrDefault()>=r.Sockets && info.Quality.GetValueOrDefault()>=r.Quality);
        var target=rules.FirstOrDefault(r=>(info.Level==null||info.Level>=r.Level)&&(info.Sockets==null||info.Sockets>=r.Sockets)&&(info.Quality==null||info.Quality>=r.Quality));
        var missing=target==null?"":string.Join("·",new[]{target.Level>0&&info.Level==null?"아이템 레벨":null,
            target.Sockets>0&&info.Sockets==null?"홈 수":null,target.Quality>0&&info.Quality==null?"품질":null}.OfType<string>());
        return new(match,target??rules.FirstOrDefault(),missing,false);
    }
    public Page[] FindPages(string raw,int act=0) {
        var q=Fold(raw);var seq=Pages.Where(p=>act==0||p.Act==act);
        if(q=="")return seq.ToArray();
        if(zones.TryGetValue(q,out var exact))return exact.Where(p=>act==0||p.Act==act).ToArray();
        return seq.Select(p=>(p,score:Fold(p.Kr).Contains(q)||Fold(p.En).Contains(q)?9:
            questKeys[p].Contains(q)?7:questKeys[p].Any(k=>k.Contains(q))?6:
            Fold(p.Route+" "+p.Tip).Contains(q)?2:0))
            .Where(x=>x.score>0).OrderByDescending(x=>x.score).Select(x=>x.p).ToArray();
    }
    public ZoneSelection SelectPage(Page g) {
        var seq=FindPages(g.Kr,g.Act);
        return new(seq,Array.IndexOf(seq,g),true,"직접 선택");
    }
    public ZoneSelection DetectZone(IEnumerable<string> lines) {
        var text=lines.Select(Fold).Where(x=>x.Length>0).ToArray();
        int term(Page p)=>questKeys[p].Where(k=>k.Length>=3&&text.Any(t=>t.Contains(k))).Sum(k=>Math.Min(k.Length,24));
        var matches=new List<(Page p,int Score,int Task)>();
        for(int i=0;i<text.Length;i++){
            var line=text[i];
            foreach(var (k,rows) in zones){
                int s=line==k?500: k.Length>=3&&line.Contains(k)&&line.Length==k.Length+1?350:
                    k.Length>=4&&line.StartsWith(k,StringComparison.Ordinal)&&line[k.Length..].All(char.IsDigit)&&line.Length<=k.Length+3?310:0;
                if(s>0) foreach(var g in rows)matches.Add((g,s+Math.Min(18,k.Length)-Math.Min(i,10)*5,term(g)));
            }
        }
        var winner=matches.OrderByDescending(m=>m.Score).ThenByDescending(m=>m.Task).FirstOrDefault();
        if(winner.p==null) {
            // Use only the title area for approximate matching. Do not infer short or ambiguous names.
            var possible=new List<Page>();
            foreach(var t in text.Take(3)){
                if(t.Length<4||t.Length>38||t.Any(char.IsDigit))continue;
                foreach(var (k,pages) in zones){
                    if(t.Length!=k.Length||k.Length<4)continue;
                    int diff=0;
                    for(int j=0;j<t.Length&&diff<2;j++)if(t[j]!=k[j])diff++;
                    if(diff==1)possible.AddRange(pages);
                }
            }
            if(possible.Select(g=>(g.Act,g.Kr)).Distinct().Count()==1){
                var bestCandidate=possible.OrderByDescending(term).First();
                return SelectPage(bestCandidate) with {Certain=false,Note="지역명 추정 · 확인 필요"};
            }
            var candidates=Pages.Select(p=>(p,t:term(p))).Where(x=>x.t>=5).OrderByDescending(x=>x.t).ToArray();
            if(candidates.Length==0||candidates.Skip(1).Any(x=>x.p.Kr!=candidates[0].p.Kr&&x.t==candidates[0].t))
                return new([],0,false,"지역을 읽지 못했어요");
            return SelectPage(candidates[0].p) with {Certain=false,Note="퀘스트 문구로 추정"};
        }
        var group=FindPages(winner.p.Kr,winner.p.Act);
        var best=group.OrderByDescending(term).First();
        bool certain=group.Length==1||term(best)>0&&group.Count(x=>term(x)==term(best))==1;
        return new(group,Array.IndexOf(group,best),certain,certain?"지도에서 인식":"지역 확인 · 단계 선택");
    }
    public static string Number(decimal n)=>n.ToString(Math.Abs(n)<0.1m?"#,0.######":"#,0.##",CultureInfo.InvariantCulture);
    public static string Ex(decimal n) {
        if(n>0&&n<0.000001m)return "0.000001 엑잘 미만";
        foreach(int b in new[]{1,10})if(n<b&&decimal.Round(n,2)>=b)return b+" 엑잘 미만";
        return Number(n)+" 엑잘";
    }
    public static int Grade(decimal amt)=>amt>=10?3:amt>=1?2:amt>0?1:0;
}

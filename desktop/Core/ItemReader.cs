using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace Redline;
public sealed partial class Catalog {
    const RegexOptions Opt=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Multiline;
    static Match M(string src,string pattern)=>Regex.Match(src,pattern,Opt,TimeSpan.FromMilliseconds(120));
    static int? Num(string? s)=>int.TryParse(s?.Replace(",",""),NumberStyles.None,CultureInfo.InvariantCulture,out var n)?n:null;
    static string Get(string body,string field)=>M(body,@"^[ \t]*(?:"+field+@")[ \t]*[:：][ \t]*([^\n]+)$").Groups[1].Value.Trim();
    public static bool IsTooltip(string raw)=>raw.Length is >=10 and <=12000 && M(raw,@"^(?:등급|희귀도|아이템\s*등급|rarity)[ \t]*[:：]").Success;
    // Korean affixes usually precede the base. English magic items may also have
    // a suffix after "of". Prefer the longest complete base, never a short substring.
    Product[] AffixedBase(string text){
        if(text.Length==0||text.Length>128||text.Any(char.IsDigit)||text.IndexOfAny([':', '%','+','/'])>=0)return [];
        string k=Fold(text);
        var choices=Db.Bases.Select(p=>(p,n:keys[p].Where(a=>a.Length>=3&&
           (k.EndsWith(a,StringComparison.Ordinal)||a.All(char.IsAsciiLetter)&&k.Contains(a+"of",StringComparison.Ordinal)))
           .Select(a=>a.Length).DefaultIfEmpty(0).Max())).Where(t=>t.n>0).OrderByDescending(t=>t.n).Take(5).ToArray();
        return choices.Length==0?[]:choices.Where(v=>v.n==choices[0].n).Select(v=>v.p).ToArray();
    }
    static string OcrBase(string text) {
        string n=Fold(text);
        if(n.StartsWith("분벼림",StringComparison.Ordinal))n="룬벼림"+n[3..];
        return n;
    }
    static Product[] Variants(IEnumerable<Product> variants,bool corrupt) =>
        variants.GroupBy(p=>(p.En,p.Base)).Select(g=>g.FirstOrDefault(p=>p.Corrupt==corrupt)
            ??(corrupt?g.FirstOrDefault(p=>!p.Corrupt):null)).OfType<Product>().ToArray();
    public Selection Parse(string source,bool allowSearch=true) {
        if(source.Length>12000)return new([],new(),false,"","한 아이템의 설명만 입력하세요");
        string s;
        try{s=source.Replace("\r","").Normalize(NormalizationForm.FormKC).Trim();}
        catch(ArgumentException){return new([],new(),false);}
        string rarity=Fold(Get(s,@"등급|희귀도|아이템\s*등급|rarity"));
        bool special=rarity is "희귀" or "마법" or "rare" or "magic";
        bool unique=rarity is "고유" or "unique";
        bool normal=rarity is "일반" or "normal";
        bool multi=s.Contains('\n')||rarity.Length>0;
        var lines=s.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var headers=lines.Take(8).TakeWhile(t=>!M(t,@"^[-—]{3,}").Success)
           .Where(t=>!M(t,@"^(?:아이템\s*(?:종류|유형|등급|클래스|분류)|종류|등급|희귀도|item\s*class|rarity)\s*[:：]").Success).Take(3).ToArray();
        string raw=headers.FirstOrDefault()??"";
        int? level=Num(M(s,@"^(?:[^\n:：]{1,26}[:：][ \t]*)?(?:아이템[ \t]*레벨|item[ \t]*level|ilvl)[ \t]*[:：]?[ \t]*(\d{1,3})(?!\d)").Groups[1].Value);
        int? quality=Num(M(s,@"^(?:퀄리티|품질|quality)[ \t]*[:：]?[ \t]*[+]?(\d{1,2})[ \t]*%").Groups[1].Value);
        string sockets=Get(s,@"홈|룬\s*홈|소켓|sockets?");
        string packed=Regex.Replace(sockets,@"[ \t-]+","");
        int? holes=M(packed,@"^[Ss]{1,6}$").Success?packed.Length:M(sockets,@"^[A-Za-z](?:[ -]+[A-Za-z]){0,5}$").Success ? Regex.Matches(sockets,@"[A-Za-z]").Count:Num(sockets);
        int qty=Num(M(s,@"^(?:중첩[ \t]*(?:개수|크기|수량|갯수)|stack[ \t]*size)[ \t]*[:：]?[ \t]*([\d,]+)[ \t]*/").Groups[1].Value)??1;
        if(multi) {
            if(sockets!=""&&holes==null)holes=-1;
            if(Get(s,@"아이템\s*레벨|item\s*level|ilvl")!=""&&level==null)level=-1;
            if(Get(s,@"품질|퀄리티|quality")!=""&&quality==null)quality=-1;
        }
        if(!multi&&Exact(raw).Length==0) {
            (raw,level,holes,quality)=SplitConditions(raw);
            var stack=M(raw,@"^(.+?)\s*(?:×|x)?\s*(-?\d{1,8})\s*개?$");
            bool rev=false;
            if(!stack.Success){stack=M(raw,@"^(-?\d{1,8})\s*(?:개|x|×)?\s*(.+)$");rev=true;}
            if(stack.Success) {
                var n=stack.Groups[rev?2:1].Value;
                if(Exact(n).Any(p=>p.Kind=="currency")){qty=Num(stack.Groups[rev?1:2].Value)??-1;raw=n;}
            }
        }
        var info=new ItemInfo(level,holes,quality,qty,special,M(s,@"^(?:타락|corrupted)[ \t]*$").Success,
            M(s,@"^(?:미확인|unidentified)(?:[ \t]+\(.+\))?[ \t]*$").Success,M(s,@"^(?:복제됨|복제|미러됨|mirrored)[ \t]*$").Success,rarity);
        string key=Key(raw);
        string gem=M(s,@"^(?:레벨|level)[ \t]*[:：][ \t]*(\d{1,2})(?!\d)").Groups[1].Value;
        if(gem!=""&&(key.StartsWith("미가공")||key.StartsWith("uncut")))key+=key.StartsWith("uncut")?"level"+gem:gem+"레벨";
        if(Exact(key).Any(p=>p.Kind=="gem"))info=info with {GemLevel=Num(gem)};
        var hits=Exact(key);
        string b=Fold(headers.ElementAtOrDefault(1));
        if(special) {
            string k=b.Length>0?b:key;
            hits=Exact(k).Where(p=>p.Kind=="base").ToArray();
            if(hits.Length==0)hits=AffixedBase(headers.ElementAtOrDefault(1)??raw);
        } else if(normal)hits=hits.Where(p=>p.Kind=="base").ToArray();
        else if(unique||multi&&hits.Any(p=>p.Kind=="unique")){
            hits=Variants(hits.Where(p=>p.Kind=="unique"&&(b.Length==0||Fold(p.Base)==b||Fold(p.BaseKR)==b)),info.Corrupt);
        }
        var issue=InputError(info,hits.Length==1?hits[0]:null);
        if(issue!="")return new([],info,false,key,issue);
        if(hits.Length==0&&key.StartsWith("slivertonge",StringComparison.Ordinal)){
            var likely=Exact("slivertongue"+key["slivertonge".Length..])
                .Where(x=>x.Kind=="unique"&&(!multi||b==""||b==Fold(x.Base)||b==Fold(x.BaseKR))).ToArray();
            if(likely.Length>0)return new(likely,info with{NameEstimated=true},false,key,"아이템 인식 불확실 · 이름과 베이스를 선택하세요.");
        }
        if(info.Unidentified)info=info with {UnknownTier=Num(M(s,@"(?:미확인|unidentified)[^\n0-9]{0,12}([1-5])").Groups[1].Value)};
        if(hits.Length==1 && special && !info.Unidentified)info=info with{Mods=ReadStats(hits[0],lines)};
        if(hits.Length>0)return new(hits,info,hits.Length==1,key,hits.Length>1?"베이스와 타락 여부를 골라 주세요":"");
        return new(allowSearch&&!multi&&key.Length>0?Search(key):[],info,false,key,
            special?"마법·희귀 장비는 옵션을 확인하세요":unique?"같은 베이스·타락 조건의 참고가가 없어요":"아이템 이름을 확인하세요");
    }
    public Selection DetectItem(IReadOnlyList<ReadLine> lines,float cx,float cy) {
        var clean=lines.Where(a=>a.Score>=0.56&&Fold(a.Text).Length>=2).ToArray();
        var candidates=new List<(Product[] items,ReadLine name,double weight,ItemInfo info,string msg)>();
        foreach(var r in clean){
            var p=Parse(r.Text,false);
            // OCR can merge a title with the Korean comparison label on the same row.
            // Only split a recognised header, never a stack, a stat, or an arbitrary slash.
            if(p.Rows.Length==0 && r.Text.IndexOf('/') is >0 and var cut){
                var title=Parse(r.Text[..cut].Trim(),false);
                string suffix=Fold(r.Text[(cut+1)..]);
                if(title.Rows.Any(t=>t.Kind=="unique") &&
                    (suffix is "동일고유베이스" or "동일고유" || title.Rows.Any(t=>Fold(t.Kr)==suffix)))
                    p=title;
            }
            bool estimated=p.Info.NameEstimated;
            bool gemHeader=clean.Any(a=>a.Y>r.Y+.45*r.H&&a.Y<r.Y+2.8*r.H&&
               Math.Abs(a.X-r.X)<Math.Max(44,r.W*.29)&&Fold(a.Text) is "support" or "spell" or "attack" or "warcry" or "persistent" or "보조" or "주문" or "공격" or "함성");
            if(p.Rows.Length==0&&gemHeader&&r.Score>=.70){
                var key=Key(r.Text);
                if(key.Length is >=7 and <=32&&key.All(char.IsAsciiLetter)){
                    var close=Items.Where(t=>t.Kind=="gem"&&keys[t][1].Length==key.Length&&
                      keys[t][1].Zip(key).Count(u=>u.First!=u.Second)==1&&keys[t][1].Zip(key).Where(u=>u.First!=u.Second)
                       .All(u=>("ft".Contains(u.First)&&"ft".Contains(u.Second))||("il".Contains(u.First)&&"il".Contains(u.Second)))).Take(2).ToArray();
                    if(close.Length==1){p=new(close,new(),true);estimated=true;}
                }
            }
            if(p.Rows.Length==0&&r.Tone=="magic"&&r.Score>=.74f&&!r.Text.Any(char.IsDigit)&&
                (r.Text.Contains(" of ",StringComparison.OrdinalIgnoreCase)||r.Text.Any(c=>c>='가'&&c<='힣')||r.Text.Contains(' '))){
                var baseRows=AffixedBase(r.Text);
                if(baseRows.Length>0)p=new(baseRows,new(Special:true,Rarity:"magic"),baseRows.Length==1);
            }
            if(p.Rows.Length==0)continue;
            var nearby=clean.Where(a=>a.Y>=r.Y-0.6*r.H&&a.Y<=r.Y+Math.Max(450,28*r.H)
                 &&Math.Abs(a.Center-r.Center)<Math.Max(110,Math.Max(a.W,r.W)*0.6+32)).OrderBy(a=>a.Y).ToArray();
            var body=string.Join("\n",nearby.Select(a=>a.Text));
            var info=Parse(body,false).Info;
            var rows=p.Rows;
            var msg="";
            if(rows.All(v=>v.Kind=="base")&&r.Tone=="unique"&&clean.Any(a=>a.Y<r.Y&&a.Y>r.Y-2.55*r.H&&Math.Abs(a.Center-r.Center)<Math.Max(35,r.W*.25)&&a.Tone=="unique")){
                var options=Variants(Items.Where(v=>v.Kind=="unique"&&rows.Any(b=>v.Base==b.En)),info.Corrupt);
                if(options.Length is >0 and <=12){
                    rows=options;msg="고유 이름 확인 필요";
                    var header=clean.Where(a=>a.Y<r.Y&&a.Y>r.Y-2.55*r.H&&Math.Abs(a.Center-r.Center)<Math.Max(35,r.W*.25)&&a.Tone=="unique")
                        .OrderByDescending(a=>a.Y).FirstOrDefault();
                    if(header!=null&&header.Score>=.80&&options.Length==1){
                        string observed=Fold(header.Text),expected=Fold(options[0].En);
                        if(expected.Length>=8&&observed.Length==expected.Length&&observed.Zip(expected).Count(z=>z.First!=z.Second)<=expected.Length/4){
                            msg="";estimated=true;
                        }
                    }
                }
            }
            bool isUnique=rows.Any(a=>a.Kind=="unique");
            if(isUnique) {
                var baseKeys=nearby.Where(a=>a.Y>r.Y&&a.Y<r.Y+4*r.H).Select(a=>OcrBase(a.Text)).ToArray();
                var valid=rows.Where(v=>v.Kind=="unique"&&(baseKeys.Contains(Fold(v.BaseKR))||baseKeys.Contains(Fold(v.Base)))).ToArray();
                if(valid.Length>0){
                    rows=valid;
                    if(nearby.Any(a=>a.Y>r.Y&&a.Y<r.Y+4*r.H&&a.Score<.72f
                         &&valid.Any(v=>OcrBase(a.Text)==Fold(v.BaseKR)||OcrBase(a.Text)==Fold(v.Base))))estimated=true;
                }
                rows=Variants(rows.Where(v=>v.Kind=="unique"),info.Corrupt);
                if(rows.Length==0)return new([],info,false,"","같은 타락 조건의 시세가 없어요");
                if(rows.Length>1)msg="베이스와 타락 여부 선택 필요";
            }
            if(rows.All(a=>a.Kind=="base")) {
                bool colorSpecial=r.Tone is "rare" or "magic" or "unique";
                bool occupied=clean.Any(a=>a.Y<r.Y&&a.Y>r.Y-2.55*r.H&&Math.Abs(a.Center-r.Center)<Math.Max(35,r.W*0.25)&&a.Tone is "unique" or "rare" or "magic");
                string tone=r.Tone;
                if(occupied&&tone=="plain")tone=clean.First(a=>a.Y<r.Y&&a.Y>r.Y-2.55*r.H&&Math.Abs(a.Center-r.Center)<Math.Max(35,r.W*0.25)&&a.Tone is "unique" or "rare" or "magic").Tone;
                var mods=ReadStats(rows[0],nearby.Where(a=>a.Score>=.74f).Select(a=>a.Text));
                bool isSpecial=info.Special||colorSpecial||occupied;
                info=info with {Special=isSpecial,Rarity=tone is "rare" or "magic" or "unique"?tone:info.Rarity,Mods=isSpecial&&!info.Unidentified?mods:null};
                if(tone=="unique")msg="고유 이름 확인 필요";
            }
            if(p.Info.Count>1&&info.Count==1)info=info with{Count=p.Info.Count};
            if(estimated)info=info with{NameEstimated=true};
            double dx=Math.Max(0,Math.Abs(r.Center-cx)-r.W*0.5);
            double cost=dx*1.1+Math.Abs(r.Y-cy)*0.30;
            double score=100*r.Score-cost/(Math.Max(12,r.H)*0.19)+Math.Min(30,r.H);
            if(isUnique)score+=msg=="고유 이름 확인 필요"?15:90;
            if(rows[0].Kind=="currency")score+=45;
            if(rows[0].Kind=="gem"&&gemHeader)score+=125;
            candidates.Add((rows,r,score,info,msg));
        }
        var sorted=candidates.OrderByDescending(x=>x.weight).ToArray();
        if(sorted.Length==0)return new([],new(),false,"","툴팁을 띄우고 다시 눌러 주세요");
        var winner=sorted[0];
        if(winner.name.Score<.72f||winner.info.NameEstimated||winner.info.Invalid)
            return new(winner.items,winner.info with{NameEstimated=true},false,Key(winner.name.Text),"아이템 인식 불확실 · 이름과 조건을 확인하세요.");
        if(sorted.Skip(1).Any(a=>winner.weight-a.weight<12&&winner.items[0]!=a.items[0]&&Math.Abs(a.name.Center-winner.name.Center)>50))
            return new(sorted.Take(3).SelectMany(a=>a.items).Distinct().ToArray(),new(),false,"","여러 아이템이 보여요");
        return new(winner.items,winner.info,winner.items.Length==1&&winner.msg=="",Key(winner.name.Text),winner.msg);
    }
}
public sealed record ReadLine(string Text,float Score,int X,int Y,int W,int H,string Tone="plain") {
    public float Center=>X+W/2f;
}

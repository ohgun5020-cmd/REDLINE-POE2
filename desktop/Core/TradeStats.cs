using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;

namespace Redline;

public sealed record MatchStat(string Id,string Title,decimal Minimum,int Weight,string[]? Also=null,bool Equipment=false) {
    public string Label=>Title+" "+Catalog.Number(Minimum)+"+";
}
internal sealed record StatTemplate(string En,string[] Kr,string Id,string Label,int Weight,string[] Also);
internal sealed record ExtraData(Product[] Extra,StatTemplate[] Stats,Dictionary<string,string> Categories);
public sealed partial class Catalog {
    readonly Dictionary<string,StatTemplate?> statIndex=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> categories=new(StringComparer.Ordinal);
    static readonly Regex magnitude=new(@"\d+(?:\.\d+)?",RegexOptions.Compiled|RegexOptions.CultureInvariant);
    static string StatKey(string line){
        string x=magnitude.Replace(line,"#");
        return new string(x.Where(c=>char.IsLetter(c)||c=='#'||c=='%').Select(char.ToLowerInvariant).ToArray());
    }
    private Product[] LoadTradeData() {
        using var stream=typeof(Catalog).Assembly.GetManifestResourceStream("redline.trade")!;
        var data=JsonSerializer.Deserialize<ExtraData>(stream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        foreach(var (k,c) in data.Categories)categories[k]=c;
        foreach(var t in data.Stats)foreach(var key in t.Kr.Append(t.En).Select(StatKey)){
            if(!statIndex.TryGetValue(key,out var prior))statIndex[key]=t;
            else if(prior?.Id!=t.Id)statIndex[key]=null;
        }
        return data.Extra;
    }
    public string Category(Product product)=>categories.GetValueOrDefault(product.En,"");
    static decimal Floor(decimal n)=>n<10m&&n==Math.Truncate(n)?n:n<10m?Math.Floor(n*90)/100:Math.Floor(n*.90m);
    public MatchStat[] ReadStats(Product p,IEnumerable<string> lines) {
        if(p.Kind!="base")return [];
        bool armour=Category(p).StartsWith("armour."),weapon=Category(p).StartsWith("weapon.");
        var results=new List<MatchStat>();
        decimal speed=0,pd=0,ed=0,es=0,ar=0,ev=0,spirit=0,resists=0;
        bool sumElements=false;
        var added=new HashSet<string>();
        static decimal Average(decimal[] v)=>v.Length>0?v.Average():0;
        foreach(var input in lines.Take(90)){
            if(input.Length>185||!input.Any(char.IsDigit))continue;
            string line=input.Normalize(NormalizationForm.FormKC).Trim();
            line=Regex.Replace(line,@"(?<=\d)\s*\(\s*[+]?\d+(?:\.\d+)?\s*[-–~]\s*[+]?\d+(?:\.\d+)?\s*\)","");
            if(Regex.IsMatch(line,@"(?:^|[^\d])[-−]\s*[0-9]"))continue;
            line=Regex.Replace(line,@"(?i)\s*\((?:augmented|implicit|explicit|enchant|rune|fractured|desecrated|강화|증강|고정|룬|분열|일반)\)\s*$","").Trim();
            var v=magnitude.Matches(line).Select(m=>decimal.TryParse(m.Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)?n:0).ToArray();
            if(v.Length==0||v.Length>6||v.Any(n=>n<=0||n>=100000))continue;
            string k=StatKey(line);
            switch(k) {
                case "초당공격횟수#":case "attackspersecond#":if(v[0]>=.1m&&v[0]<9)speed=v[0];continue;
                case "물리피해##":case "physicaldamage##":pd=Average(v);continue;
                case "에너지보호막#":case "energyshield#":es=v[0];continue;
                case "방어도#":case "armour#":ar=v[0];continue;
                case "회피수치#":case "회피#":case "evasionrating#":ev=v[0];continue;
                case "정신력#":case "spirit#":spirit=v[0];continue;
            }
            if(weapon&&v.Length%2==0&&Regex.IsMatch(k,@"^(?:원소피해|화염피해|냉기피해|번개피해|elementaldamage|firedamage|colddamage|lightningdamage)#+$")){
                if(k.StartsWith("원소")||k.StartsWith("elemental")){ed=v.Sum()/2;sumElements=true;}
                else if(!sumElements)ed+=v.Sum()/2;
                continue;
            }
            if(!statIndex.TryGetValue(k,out var template)||template==null||template.En.Count(c=>c=='#')!=v.Length)continue;
            decimal roll=Average(v);
            if(roll<=0||roll>5000||template.Weight>=12&&roll>12)continue;
            if(template.En is "#% to Fire Resistance" or "#% to Cold Resistance" or "#% to Lightning Resistance" or "#% to all Elemental Resistances"){
                resists+=roll*(template.En.Contains("all Elemental")?3:1);continue;
            }
            if(!added.Add(template.Id))continue;
            if(armour&&template.En=="# to maximum Energy Shield"&&es>0)continue;
            if(weapon&&pd>0&&speed>0&&template.En is "#% increased Physical Damage" or "#% increased Attack Speed")continue;
            string id=template.En switch{
                "# to maximum Life"=>"pseudo.pseudo_total_life",
                "# to maximum Mana"=>"pseudo.pseudo_total_mana",
                "#% to Chaos Resistance"=>"pseudo.pseudo_total_chaos_resistance",
                "#% increased Movement Speed"=>"pseudo.pseudo_increased_movement_speed",
                _=>template.Id
            };
            if(Floor(roll)>0)results.Add(new(id,template.Label,Floor(roll),template.Weight,template.Also));
        }
        void AddProp(string id,string name,decimal value,int weight){
            if(value>0&&value<=20000&&Floor(value)>0)results.Add(new(id,name,Floor(value),weight,null,true));
        }
        if(resists>0)results.Add(new("pseudo.pseudo_total_elemental_resistance","원소 저항 합",Floor(resists),8));
        if(weapon&&speed>0){
            AddProp("pdps","물리 DPS",Math.Round(pd*speed),pd>=ed?10:5);
            AddProp("edps","원소 DPS",Math.Round(ed*speed),ed>pd?10:5);
        }
        if(armour){
            AddProp("es","보호막",es,es>=150?8:4);
            AddProp("ar","방어도",ar,ar>=400?8:4);
            AddProp("ev","회피",ev,ev>=400?8:4);
        }
        if(weapon||armour)AddProp("spirit","정신력",spirit,8);
        var sorted=results.GroupBy(f=>f.Id).Select(g=>g.MaxBy(f=>f.Minimum)!).OrderByDescending(f=>f.Weight).ThenBy(f=>f.Id,StringComparer.Ordinal).ToArray();
        return sorted.Where((m,i)=>m.Weight>=5||i==0).Take(4).ToArray();
    }
}

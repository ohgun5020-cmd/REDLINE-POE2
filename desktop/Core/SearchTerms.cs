using System.Text.RegularExpressions;

namespace Redline;

public sealed partial class Catalog {
    // Strip only numeric conditions from arbitrary positions. Leave names such as a levelled gem intact.
    static readonly Regex InlineTerms=new(
        @"(?:아이템\s*레벨|item\s*level|\bilvl|\bi(?=\s*\d))\s*:?\s*(?<level>[+-]?\d+(?:\.\d+)?)"+
        @"|(?<number>[+-]?\d+(?:\.\d+)?)\s*(?<key>레벨|렙|홈|소켓|sockets?\b|levels?\b|lvl\b)"+
        @"|(?:퀄리티|품질|quality)?\s*\+?(?<quality>-?\d+(?:\.\d+)?)\s*%",Opt,TimeSpan.FromMilliseconds(100));
    static (string Name,int? Level,int? Holes,int? Quality) SplitConditions(string raw) {
        int? level=null,holes=null,quality=null;
        static int Value(int? original,string token) {
            int n=Num(token)??-1;
            return original==null||original==n?n:-1;
        }
        var name=InlineTerms.Replace(raw,m=>{
            if(m.Groups["level"].Success)level=Value(level,m.Groups["level"].Value);
            else if(m.Groups["quality"].Success)quality=Value(quality,m.Groups["quality"].Value);
            else if(m.Groups["key"].Value.ToLowerInvariant() is "홈" or "소켓" or "socket" or "sockets")
                holes=Value(holes,m.Groups["number"].Value);
            else level=Value(level,m.Groups["number"].Value);
            return " ";
        });
        return(name.Trim(),level,holes,quality);
    }
    public static string InputError(ItemInfo info,Product? item=null){
        if(info.Sockets is <0 or >6)return "홈 수는 0~6 사이의 정수로 입력하세요.";
        if(info.Level is <1 or >100)return "아이템 레벨은 1~100 사이의 정수로 입력하세요.";
        if(info.Quality is <0 or >40)return "품질은 0~40% 사이의 정수로 입력하세요.";
        if(info.Count is <1 or >99999)return "수량은 1~99,999 사이의 정수로 입력하세요.";
        if(info.GemLevel is <1 or >40)return "젬 레벨은 1~40 사이의 정수로 입력하세요.";
        if(item==null)return "";
        string baseName=item.Kind=="unique"?item.Base:item.En;
        if(info.Sockets>0&&(item.Kind=="gem"||M(baseName,@" (Ring|Amulet|Charm|Flask|Jewel|Belt|Quiver)$").Success))
            return "이 품목에는 장비 홈 수를 지정할 수 없어요.";
        if(item.Kind=="currency"&&info.Sockets!=null)return "화폐에는 장비 홈 수를 적용할 수 없어요.";
        return "";
    }
}

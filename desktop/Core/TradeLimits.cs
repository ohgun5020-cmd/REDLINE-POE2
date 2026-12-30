using System.Net;
using System.Net.Http.Headers;

namespace Redline;

public sealed class TradeProblem(string message,int retry=0,Exception? inner=null):Exception(message,inner){
    public int RetryIn=>retry;
    public string Readable=>RetryIn>0?Message+"  ·  "+RetryIn+"초 뒤 다시 확인":Message;
}
// Separate gates for search/fetch. One user gesture, no timer refresh or retries.
internal sealed class TradeQuota(string initialRules) {
    readonly record struct Limit(int Max,int Seconds,int Penalty);
    readonly Queue<DateTimeOffset> sent=new();
    Limit[] rules=Parse(initialRules);
    DateTimeOffset blockedUntil;
    static Limit[] Parse(string? header) {
        if(string.IsNullOrWhiteSpace(header))return [];
        var parsed=new List<Limit>();
        foreach(var section in header.Split(',',StringSplitOptions.TrimEntries)){
            var values=section.Split(':');
            if(values.Length<2||!int.TryParse(values[0],out var max)||!int.TryParse(values[1],out var sec)||sec<=0||sec>604800||max<0)continue;
            int penalty=values.Length>=3&&int.TryParse(values[2],out var p)?Math.Clamp(p,0,604800):0;
            parsed.Add(new(max,sec,penalty));
        }
        return parsed.ToArray();
    }
    public int Remaining(DateTimeOffset now) {
        while(sent.TryPeek(out var t)&&t<now.AddDays(-7))sent.Dequeue();
        var until=blockedUntil;
        foreach(var limit in rules){
            int allowed=Math.Max(1,limit.Max-1);
            var inWindow=sent.Where(v=>v>now.AddSeconds(-limit.Seconds)).ToArray();
            if(inWindow.Length>=allowed){
                var next=inWindow[^allowed].AddSeconds(limit.Seconds+.3);
                if(next>until)until=next;
            }
        }
        return Math.Max(0,(int)Math.Ceiling((until-now).TotalSeconds));
    }
    public void Begin(DateTimeOffset now) {
        if(Remaining(now) is >0 and var wait)throw new TradeProblem("거래소 요청 간격 제한",wait);
        sent.Enqueue(now);
    }
    public void Observe(HttpResponseMessage res,DateTimeOffset now) {
        string Header(string key)=>res.Headers.TryGetValues(key,out var vs)?string.Join(",",vs):"";
        void Block(double seconds){
            var next=now.AddSeconds(Math.Clamp(seconds,0,604800));if(next>blockedUntil)blockedUntil=next;
        }
        var fresh=new List<Limit>();
        foreach(var type in new[]{"Ip","Client","Account"}){
            var limits=Parse(Header("X-Rate-Limit-"+type)).Where(l=>l.Max>0).ToArray();
            var state=Parse(Header("X-Rate-Limit-"+type+"-State"));
            fresh.AddRange(limits);
            foreach(var r in state){
                if(r.Penalty>0)Block(r.Penalty);
                if(limits.Any(l=>l.Seconds==r.Seconds&&r.Max>=Math.Max(1,l.Max-1)))Block(r.Seconds);
            }
        }
        if(fresh.Count>0)rules=fresh.Distinct().ToArray();
        if((int)res.StatusCode==429||res.StatusCode==HttpStatusCode.ServiceUnavailable){
            var retry=res.Headers.RetryAfter?.Delta?.TotalSeconds??(res.Headers.RetryAfter?.Date-now)?.TotalSeconds??60;
            Block(Math.Max(1,retry));
        }
    }
}

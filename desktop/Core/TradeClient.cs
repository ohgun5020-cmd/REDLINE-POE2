using System.Text;
using System.Net;
using System.Text.Json;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;

[assembly:InternalsVisibleTo("Test")]

namespace Redline;

// Windows port of FuzzySideUp/PoEPriceCheck's on-demand TradeClient (MIT).
// This is an unofficial price check. Never use game credentials or a browser session.
public sealed class TradeClient:IDisposable {
    const string TradeRoot="https://www.pathofexile.com/api/trade2/";
    readonly HttpClient http;
    readonly SemaphoreSlim gate=new(1);
    readonly TradeQuota searches=new("5:10:60,15:60:300,30:300:1800");
    readonly TradeQuota fetches=new("12:4:10,16:12:300");
    readonly Dictionary<string,TradePage> cache=new(StringComparer.Ordinal);
    readonly Func<DateTimeOffset> clock;
    DateTimeOffset backoff;
    string backoffMessage="거래소 조회 제한";
    public TradeClient():this(new HttpClientHandler{
        AutomaticDecompression=DecompressionMethods.All,UseCookies=false,AllowAutoRedirect=false,
        UseDefaultCredentials=false,PreAuthenticate=false,Credentials=null
    },()=>DateTimeOffset.UtcNow){}
    internal TradeClient(HttpMessageHandler handler,Func<DateTimeOffset> now) {
        clock=now;
        http=new(handler){Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=5*1024*1024};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("REDLINE-Desktop/1.2.0 (personal Windows price check based on github.com/FuzzySideUp/PoEPriceCheck)");
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }
    static string Key(TradeSpec spec)=>spec.League+"|"+spec.Serialize();
    void Check(DateTimeOffset now) {
        if(now<backoff)throw new TradeProblem(backoffMessage,(int)Math.Ceiling((backoff-now).TotalSeconds));
        int wait=Math.Max(searches.Remaining(now),fetches.Remaining(now));
        if(wait>0)throw new TradeProblem("거래소 요청 간격 제한",wait);
    }
    TradeProblem Hold(string title,int seconds,Exception? cause=null) {
        backoff=clock().AddSeconds(seconds);backoffMessage=title;return new(title,seconds,cause);
    }
    async Task<byte[]> Get(bool isSearch,string url,string? body,CancellationToken cancel) {
        var quota=isSearch?searches:fetches;
        using var req=new HttpRequestMessage(isSearch?HttpMethod.Post:HttpMethod.Get,url);
        if(body!=null)req.Content=new StringContent(body,Encoding.UTF8,"application/json");
        cancel.ThrowIfCancellationRequested();
        quota.Begin(clock());
        using var res=await http.SendAsync(req,HttpCompletionOption.ResponseContentRead,cancel).ConfigureAwait(false);
        var now=clock();quota.Observe(res,now);
        switch((int)res.StatusCode){
            case 200:break;
            case 401:case 403:case 407:throw Hold("거래소가 익명 조회를 허용하지 않아요",300);
            case 429:throw Hold("거래소 요청 제한",Math.Max(1,quota.Remaining(now)));
            case >=500 and <600:throw Hold($"거래소 서버 오류 ({(int)res.StatusCode})",Math.Max(45,quota.Remaining(now)));
            case 400:case 422:throw Hold("거래소에서 이 조건을 처리할 수 없어요",12);
            case 404:throw Hold("리그 또는 매물 정보 확인 필요",12);
            default:throw Hold("거래소 조회 중단 ("+(int)res.StatusCode+")",60);
        }
        if(res.Content.Headers.ContentType?.MediaType is string mime&&!mime.Contains("json",StringComparison.OrdinalIgnoreCase))
            throw Hold("거래소에서 추가 확인을 요청했어요",180);
        return await res.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
    }
    public TradePage? Recent(TradeSpec spec) {
        lock(cache) {
            if(!cache.TryGetValue(Key(spec),out var page)||!page.IsCurrent(clock()))return null;
            return page with {Cached=true};
        }
    }
    // The caller invokes this only from a single manual price lookup or a deliberate change of comparison.
    public async Task<TradePage> Find(TradeSpec spec,CancellationToken cancel=default) {
        await gate.WaitAsync(cancel).ConfigureAwait(false);
        try {
            cancel.ThrowIfCancellationRequested();
            if(Recent(spec) is {} cached)return cached;
            Check(clock());
            var body=spec.Serialize();
            var response=await Get(true,TradeRoot+"search/poe2/"+Uri.EscapeDataString(spec.League),body,cancel).ConfigureAwait(false);
            var (id,total,keys)=Reading.Search(response);
            cancel.ThrowIfCancellationRequested();
            TradePage page;
            if(keys.Length==0)page=new(spec,id,total,0,[],clock());
            else{
                var uri=TradeRoot+"fetch/"+string.Join(",",keys)+"?query="+Uri.EscapeDataString(id)+"&realm=poe2";
                var raw=await Get(false,uri,null,cancel).ConfigureAwait(false);
                page=Reading.Listings(spec,id,total,raw,clock());
            }
            cancel.ThrowIfCancellationRequested();
            lock(cache) {
                foreach(var k in cache.Keys.Where(k=>!cache[k].IsCurrent(clock())).ToArray())cache.Remove(k);
                if(cache.Count>=32)cache.Remove(cache.MinBy(t=>t.Value.When).Key);
                cache[Key(spec)]=page;
            }
            return page;
        }catch(OperationCanceledException)when(cancel.IsCancellationRequested){throw;}
        catch(OperationCanceledException){throw Hold("거래소 응답 지연",10);}
        catch(HttpRequestException){throw Hold("거래소에 연결하지 못했어요",10);}
        catch(Exception ex)when(ex is JsonException or InvalidDataException or InvalidOperationException or FormatException or OverflowException){
            throw Hold("거래소 응답을 확인할 수 없어요",60,ex);
        }finally{gate.Release();}
    }
    public void Dispose()=>http.Dispose();
}

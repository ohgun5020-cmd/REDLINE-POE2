namespace Redline;

public static class TradeCards {
    const string Actions="Ctrl + Shift + ←  즉시만     →  직접 포함      Alt + Tab  매물 보기";
    static string Description(TradeSpec s)=>s.White||s.Rare?s.Criteria:
        (s.Unique?s.Item.En+"  /  ":"")+s.Criteria;
    public static Card Loading(TradeSpec s) => new("거래소  /  "+s.Scope.Caption(),s.Title,Description(s),0,"자동 조회",
        "최저가 확인 중",s.Scope.Detail(),"가격순 매물에서 조건을 확인하고 엑잘로 환산해요.","가격순 최대 10건   ·   "+s.League,Actions);
    public static Card Unavailable(Catalog c,TradeSpec s,ItemInfo info,Quote? fallback,string why,TradePage? page=null) {
        string detail=s.Scope.Detail();string hint="거래소에서 같은 조건을 확인하세요.";
        string source=page!=null?$"검색 {page.Total:N0}건  ·  확인 {page.Read}건  ·  조건 제외 {page.Rejected}건":"매물 가격 미확인";
        if(s.Unique&&fallback!=null&&fallback.Unit>0&&!info.Mirrored&&info.Corrupt==s.Item.Corrupt){
            detail="poe.ninja 참고가   ≈ "+Catalog.Ex(fallback.Unit);
            source+="  ·  "+fallback.Stamp;
        } else if(s.White&&c.Evaluate(s.Item,info).Matched is Rule rule){
            detail=$"REDLINE  {rule.Grade}  ·  {rule.Reason}";
            hint="제작용으로 보관하고 나중에 매물을 확인하세요.";
        } else if(s.White&&(s.Level==null||s.Sockets==null))hint="Alt + Tab으로 아이템 레벨과 홈 수를 확인하세요.";
        if(s.Scope==Scope.Instant&&page?.Total==0)hint="Ctrl + Shift + → 로 직접 거래 매물도 비교할 수 있어요.";
        return new("거래소  /  "+s.Scope.Caption(),s.Title,Description(s),0,"최저가 미확인",why,detail,hint,source,Actions);
    }
    public static Card Result(Catalog c,ItemInfo info,PricedPage result,PricedPage? other=null,Quote? reference=null) {
        var pg=result.Page;var s=pg.Spec;var low=result.Minimum;
        if(low==null){
            string reason=pg.Total==0?"등록 매물 없음":result.Unpriced>0?"화폐별 환율 확인 필요":"맞는 매물 없음";
            return Unavailable(c,s,info,reference,reason,pg);
        }
        var white=s.White?c.Evaluate(s.Item,info):null;
        bool unsure=info.NameEstimated||s.JustBase||s.Unidentified||s.Mirrored||s.White&&(white?.Blocked==true||white?.Missing.Length>0)||result.Unpriced>0;
        bool canGrade=low.Ex!=null&&!unsure;
        int tier=canGrade?Catalog.Grade(low.Ex!.Value):0;
        string action=tier switch{
            3=>"그레이트  ·  거래소용",2=>"굿  ·  창고용",
            1 when s.Unique||s.Rare=>"노멀  ·  옵션 확인",
            1 when white?.Matched!=null=>"노멀  ·  제작용 보관",1=>"노멀  ·  상점판매용",_=>"판정 보류"
        };
        string title=low.Original;
        if(low.Ex is decimal x&&low.Ask.Unit!="exalted")title+="   ≈ "+Catalog.Ex(x);
        string second=result.Next!=null?"    /    다음 "+result.Next.Original:"    /    단일 매물";
        string detail=result.Comparison+second;
        string shortHint=s.Scope.Detail();
        var flags=new List<string>();
        if(info.NameEstimated)flags.Add("이름 추정 · 아이템을 확인하세요.");
        if(result.LargeGap)flags.Add("두 번째 가격과 3배 이상 차이");
        if(result.Unpriced>0)flags.Add("환율 미확인 "+result.Unpriced+"건 제외");
        if(result.SameUnitOnly)flags.Add("같은 화폐로만 비교 · 환율 미확인");
        if(s.JustBase)flags.Add("옵션을 읽지 못해 베이스만 비교했어요.");
        else if(s.Rare&&!s.Unidentified)flags.Add("유사 옵션 기준 · 실제 옵션을 확인하세요.");
        if(s.White&&white!=null){
            if(white.Matched is Rule r)flags.Add($"REDLINE {r.Grade} · {r.Reason}");
            if(white.Missing!="")flags.Add(white.Missing+" 확인 필요");
        }
        if(s.Mirrored||s.White&&s.Corrupt)flags.Add("복제·타락 상태 확인");
        if(s.Unique)flags.Add("같은 베이스 · 옵션 수치는 별도 확인");
        if(s.Gem&&!s.GemLevel.HasValue)flags.Add("젬 레벨 미지정");
        if(s.Unidentified)flags.Add("미확인 장비 · 등급 확인");
        if(other?.Minimum!=null&&other.Page.Spec.Scope!=s.Scope&&other.Page.Spec.CriteriaKey==s.CriteriaKey&&
            other.Page.IsCurrent(DateTimeOffset.UtcNow))
            flags.Insert(0,other.Page.Spec.Scope.Short()+" 최저 "+other.Minimum.Original);
        if(!result.Rates.Info.Updated&&low.Ask.Unit!="exalted"&&!result.SameUnitOnly)flags.Add("내장 환율");
        string hint=flags.Count==0?shortHint:string.Join("   /   ",flags);
        string source="거래소  ·  "+pg.When.ToOffset(TimeSpan.FromHours(9)).ToString("HH:mm:ss")+" KST  ·  검색 "+pg.Total.ToString("N0")+"건";
        if(pg.Rejected>0)source+="  ·  조건 제외 "+pg.Rejected+"건";
        if(pg.Cached)source+="  ·  90초 이내 재사용";
        return new("거래소  /  "+s.Scope.Caption()+"  /  "+s.Category,s.Title,Description(s),tier,action,title,detail,hint,source,Actions);
    }
}

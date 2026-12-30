namespace Redline;

public sealed record Card(string Category,string Title,string Sub,int Tier,string Tag,string Primary,string Detail,string Hint,string Source,string Keys="Esc   닫기     /     Alt + Tab   상세 보기");
public static class Cards {
    static string Rank(int tier)=>tier switch{3=>"그레이트",2=>"굿",1=>"노멀",_=>"확인 필요"};
    public static string Use(int tier)=>tier switch{3=>"거래소용",2=>"창고용",1=>"상점판매용",_=>"직접 확인"};
    public static Card Help(string heading,string sub,string details,string key="Ctrl + D   시세     /     Tab   길잡이")=>
        new("REDLINE  /  POE 2   1.0",heading,sub,0,"사용 안내","단축키로 열기",details,"게임은 전체 창 모드로 실행하세요.","PC방에서 프로그램 실행이 허용될 때만 사용하세요.",key);
    public static Card Missing(Selection hit) {
        string why=hit.Message.Length>0?hit.Message:"정확한 아이템을 찾지 못했어요";
        if(Catalog.InputError(hit.Info) is {Length:>0} issue||why.StartsWith("이 품목")||why.StartsWith("화폐에는"))
            return new("입력 확인","검색 조건 확인","기존 매물은 초기화했어요.",0,"등급 보류","잘못된 조건",why,"입력한 조건을 고쳐 주세요.","거래소에 조회하지 않았어요.");
        string candidates=string.Join("   /   ",hit.Rows.Take(3).Select(x=>x.BaseKR==""?x.Kr:x.BaseKR+(x.Corrupt?" (타락)":"")));
        return new("아이템 시세",hit.Rows.Length>0?hit.Rows[0].Kr:"이름 확인 필요",why,0,"판정 보류",
            hit.Rows.Length>0?"후보를 확인하세요":"다시 읽기",
            candidates!=""?candidates:"아이템 설명에 커서를 둔 채 Ctrl + C로 복사한 뒤 Ctrl + Shift + D를 누르세요.",
            "Alt + Tab으로 REDLINE을 열어 직접 검색할 수 있어요.","이름·베이스가 불확실할 때는 판매 등급을 매기지 않아요.");
    }
    public static Card Build(Catalog catalog,Product p,ItemInfo info,Quote? quote,bool pending=false,bool fromScreen=false) {
        string prefix=fromScreen?"화면 인식  /  ":"";
        string sub=p.Kind=="unique"?p.BaseKR+(p.Corrupt?"  ·  타락":"")+"   /   "+p.En:p.En;
        if(Catalog.InputError(info,p) is {Length:>0} error)return new("입력 확인",p.Kr,sub,0,"판정 보류","조건을 확인하세요",error,"모르는 조건은 비워 두세요.","아이템 레벨과 착용 요구 레벨은 달라요.");
        if(p.Kind=="base") {
            var w=catalog.Evaluate(p,info);
            string conditions=info.Summary.Length>0?info.Summary:"아이템 레벨·홈·품질 미확인";
            string subtitle=p.En;
            if(w.Blocked)return new(prefix+"장비 확인",p.Kr,subtitle,0,"판정 보류","옵션 확인 필요",conditions,
                "일반 흰템 규칙을 적용하지 않았어요. 카카오 거래소에서 베이스와 옵션을 맞춰 보세요.","마법·희귀·미확인·복제·타락 장비는 자동 판매 판정에서 제외돼요.");
            string extra=w.Missing.Length>0?w.Missing+" 확인 시 더 높은 조건을 판별할 수 있어요.":"같은 레벨과 홈 수를 거래소에서 비교하세요.";
            if(w.Matched is Rule rule) {
                return new(prefix+"일반 흰템  /  REDLINE",p.Kr,subtitle,rule.Grade=="SSS"?3:2,"보관 추천  ·  "+rule.Grade,
                    rule.Reason,conditions,extra,"제작용 선별 기준이에요. 매물 가격은 별도로 확인하세요.");
            }
            string possible=w.Target!=null?"선호 조건  "+w.Target.Condition:"모드·제작 가치를 확인한 뒤 정리하세요.";
            return new(prefix+"일반 흰템  /  REDLINE",p.Kr,subtitle,0,w.Missing!=""?"판정 보류":"일반 장비",
                w.Missing.Length>0?w.Missing+" 확인":"강조 조건 미충족",conditions,possible,"일반 등급일 때만 적용돼요. 조건이 없다고 싼 장비로 단정하지 않아요.");
        }
        string category=p.Kind=="currency"?"화폐거래  /  참고가":p.Kind=="gem"?"젬  /  참고가":"고유 장비  /  참고가";
        if(p.Kind=="currency"&&quote==null)return new(prefix+category,p.Kr,sub,0,"화폐거래용","교환가 미확인","참고할 교환 비율이 없어요.","게임 안의 화폐 거래소에서 수량과 교환 비율을 확인하세요.","환산가를 알 수 없을 때는 등급을 매기지 않아요.");
        if(info.Mirrored||info.Unidentified||info.Special||info.Corrupt&&!p.Corrupt||quote==null)return new(prefix+category,p.Kr,sub,0,"판정 보류","같은 조건 확인 필요",info.Summary,"아이템 상태와 옵션을 거래소에서 확인하세요.","확실한 참고가가 없어요.");
        int count=p.Kind=="currency"?info.Count:1;
        decimal value=quote.Unit*count;
        int tier=Catalog.Grade(value);
        string action=p.Kind=="currency"?"화폐거래용":tier==1?"옵션 확인":Use(tier);
        string tag=Rank(tier)+"  ·  "+action;
        string line=p.Kind=="currency"?$"1개 {Catalog.Ex(quote.Unit)}   ×   {count:N0}개":$"동일 베이스 기준   ·   {Catalog.Number(quote.Unit/quote.Rate)} 신성";
        string hint=p.Kind=="currency"?"화폐거래소의 실제 교환 비율과 수량을 확인하세요.":"옵션·홈·품질에 따라 달라져요. 거래소에서 같은 조건을 확인하세요.";
        if(quote.Thin)hint="거래량이 적어요. "+hint;
        if(p.En=="Exalted Orb")hint="엑잘티드 오브가 기준 화폐예요. 제왕의 오브와 구분하세요.";
        if(p.En=="Regal Orb")hint="제왕의 오브는 Regal Orb예요. 엑잘티드 오브와 가치가 달라요.";
        string stamp=pending?"시세 갱신 중  ·  내장가 표시":quote.Stamp;
        return new(prefix+category,p.Kr,sub,tier,tag,Catalog.Ex(value),line,hint,"poe.ninja  ·  "+stamp+"  ·  매물 최저가 별도");
    }
    public static Card Offers(Compared result,Conversion c,bool both,string item="",bool unique=false,bool uncertain=false) {
        var pick=both?result.Both:result.Instant;
        var sample=both?result.BothSample:result.InstantSample;
        int tier=pick==null||sample.Hold||uncertain?0:Catalog.Grade(pick.Price);
        string caption=both?"즉시 구매 + 직접 거래":"즉시 구매만";
        string action=tier==0?"시세 확인 필요  ·  등급 보류":Rank(tier)+"  ·  "+(tier==1&&unique?"옵션 확인":Use(tier));
        string values="즉시 "+(result.Instant==null?"—":Catalog.Ex(result.Instant.Price))+"    /    직접 포함 "+(result.Both==null?"—":Catalog.Ex(result.Both.Price));
        string hint=sample.Warning.Length>0?sample.Warning:uncertain?"등급과 옵션을 직접 비교하세요.":"같은 베이스와 조건의 매물만 입력하세요.";
        var empty=pick==null&&sample.Invalid+sample.Unknown==0;
        return new("직접 입력  /  "+caption,item==""?"수동 매물 비교":item,values,tier,
           empty?"입력 대기":action,pick?.Short??(empty?"가격을 입력하세요":"가격 확인 필요"),
           sample.Count==0?"한 줄에 가격 하나씩 입력하세요.":sample.Detail(),
           hint,$"입력한 매물 {sample.Count}건 중 최저가  ·  환율 "+c.Info.Stamp,
           $"즉시 구매 {result.InstantCount}건    /    직접 거래 {result.DirectCount}건");
    }
}

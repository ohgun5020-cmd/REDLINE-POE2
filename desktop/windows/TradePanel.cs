namespace Redline;

internal sealed partial class MainWindow {
    readonly TradeClient trade=new();
    readonly PriceCheck autoPrice;
    readonly CheckBox tradeOn=new();
    readonly PictureSurface listDisplay=new();
    readonly List<(Button instant,Button all,Label status)> scopes=[];
    readonly Label[,] rows=new Label[10,3];
    Label listTitle=null!,listStatus=null!,listConditions=null!,listFx=null!;
    Button detailsButton=null!,mainWeb=null!,listWeb=null!,listRetry=null!;
    Scope scope=Scope.Instant;
    TradeSpec? lastSpec;
    TradeView? live;
    bool dirty,waiting;
    static Card Intro()=>Cards.Help("거래소 최저가 확인","아이템 위에 마우스를 두고 Ctrl + D",
        "장비·젬은 조건이 맞는 매물의 최저가를, 화폐는 교환 참고가를 보여 줘요.");
    void AddScopes(Control p){
        var buy=Push(p,Scope.Instant.Caption(),430,359,218,39,()=>SelectScope(Scope.Instant,false));
        var both=Push(p,Scope.All.Caption(),657,359,281,39,()=>SelectScope(Scope.All,false));
        Caption(p,Scope.Instant.Detail(),430,401,219,27,13);
        Caption(p,Scope.All.Detail(),657,401,281,27,13);
        var footer=Caption(p,"",431,433,507,44,13,true,mint);
        scopes.Add((buy,both,footer));
    }
    void BuildListings(){
        var p=panels[4];
        listTitle=Caption(p,"거래소 매물",0,0,410,30,17,true,white);
        listStatus=Caption(p,"",0,31,417,25,13,false,soft);
        int[] start=[0,144,264],width=[140,117,152];string[] labels=["판매 가격","엑잘 환산","장비 세부 조건"];
        for(int j=0;j<3;j++)Caption(p,labels[j],start[j],57,width[j],23,13,true,cream);
        for(int i=0;i<10;i++){
            for(int j=0;j<3;j++){
                var line=rows[i,j]=Caption(p,"",start[j],83+i*26,width[j],25,j==2?12:13,i==0,i==0?mint:j==2?soft:white);
                line.BackColor=i==0?Color.FromArgb(30,60,61):i%2==0?field:Color.FromArgb(27,34,44);
            }
        }
        listConditions=Caption(p,"",0,347,416,46,13,true,white);
        listFx=Caption(p,"",0,394,417,27,12,false,soft);
        listWeb=Push(p,"카카오 거래소 ↗",0,428,164,41,OpenMarket,true);
        listRetry=Push(p,"다시 조회",172,428,113,41,RepeatLookup);
        Push(p,"조건 수정",293,428,115,41,()=>{SetTab(0);if(level.Enabled)level.Focus();else item.Focus();});
        Put(p,listDisplay,430,5,508,344);AddScopes(p);
        SetPriceCard(Intro(),false);
    }
    void ResetListings(){
        live=null;lastSpec=null;dirty=false;waiting=false;
    }
    void OpenMarket(){
        if(product?.Kind=="currency"){Desktop.OpenLink(market.NinjaUrl);return;}
        Desktop.OpenLink(!dirty&&live!=null?live.Url:market.TradeUrl);
    }
    void RepeatLookup(){
        if(closed||waiting)return;
        if(product==null){SetTab(0);item.Focus();return;}
        if(product.Kind!="currency"&&!tradeOn.Checked){SetTab(3);tradeOn.Focus();return;}
        ChooseProduct(product,details,screenSource,false);
    }
    void ApplyDetails(){
        if(closed)return;
        if(product==null){if(item.Text.Trim().Length>0)ManualSearch();else item.Focus();return;}
        if(product.Kind=="currency"){OpenMarket();return;}
        if(dirty){RepeatLookup();return;}
        if(!tradeOn.Checked){SetTab(3);tradeOn.Focus();return;}
        if(lastSpec==null){item.Focus();return;}
        SetTab(4);
    }
    void SelectScope(Scope next,bool floating){
        if(closed||!tradeOn.Checked||floating&&(mode!=Mode.Price||reading!=null||lastSpec==null))return;
        if(scope==next&&!dirty)return;
        scope=next;
        if(product==null||product.Kind=="currency"||lastSpec==null&&!dirty){
            RefreshListings();return;
        }
        if(floating)expires=Environment.TickCount64+17000;
        ChooseProduct(product,details,screenSource,floating);
    }
    void ChangeNotice(){
        if(product==null)return;
        var spec=TradeSpec.Make(book,product,details,scope);
        if(spec==null||!tradeOn.Checked) {
            SetPriceCard(Cards.Build(book,product,details,quote,false,screenSource),false);return;
        }
        SetPriceCard(new("거래소  /  "+scope.Caption(),spec.Title,spec.Criteria,0,"재조회 필요","조건이 변경됐어요",
            "Enter 또는 ‘조건 적용 후 조회’로 새 가격을 확인하세요.","이전 조건의 최저가를 지웠어요.",
            "조건을 편집하는 동안 거래소에 요청을 보내지 않아요."),false);
    }
    void MarketOptionsChanged(){
        Cancel(ref ratesWork);conversion=null;
        StopHud();Cancel(ref priceWork);ResetListings();
        if(product==null){RefreshListings();return;}
        quote=market.Local(product);
        dirty=tradeOn.Checked&&product.Kind!="currency";
        ChangeNotice();
    }
    void RefreshListings(){
        if(closed||scopes.Count!=2)return;
        var page=live?.Listings;
        bool currency=product?.Kind=="currency";
        var chosen=live?.Spec??lastSpec;
        string left=Scope.Instant.Caption(),right=Scope.All.Caption();
        string message=scope==Scope.Instant?"기본값은 즉시 구매만이에요. 최저가와 다음 가격을 함께 확인하세요.":
            "직접 거래도 포함 중이에요. 다음 아이템에도 이 선택이 유지돼요.";
        if(!tradeOn.Checked)message="자동 조회가 꺼져 있어요. 설정에서 다시 켤 수 있어요.";
        else if(currency)message="화폐거래용 참고가예요. 거래소 매물 비교는 장비·젬에 적용돼요.";
        else if(dirty)message="조건을 바꾼 뒤에는 Enter를 눌러 조회하세요.";
        else if(waiting)message=scope.Caption()+"  ·  거래소에 매물을 요청했어요.";
        else if(page!=null){
            string? instantLow=(scope==Scope.Instant?page:live?.Comparison)?.Minimum?.Original;
            string? bothLow=(scope==Scope.All?page:live?.Comparison)?.Minimum?.Original;
            if(instantLow!=null)left+="   "+instantLow;
            if(bothLow!=null)right+="   "+bothLow;
            message=page.LargeGap?"최저가가 두 번째 가격의 ⅓ 이하예요. 판매 전 매물을 확인하세요.":
                page.Sample.Warning.Length>0?page.Sample.Warning+" · 등급 보류":
                page.Minimum==null?"비교할 수 있는 매물이 없어요. 조건이나 거래 방식을 확인하세요.":
                !page.Page.IsCurrent(DateTimeOffset.UtcNow)?"이전에 조회한 매물이에요. ‘다시 조회’로 새 가격을 확인하세요.":
                "Ctrl + Shift + ← 즉시 구매만    /    Ctrl + Shift + → 직접 거래 포함";
        }else if(live!=null)message="조회 제한이나 오류가 뜨면 잠시 후 직접 다시 조회하세요.";
        foreach(var set in scopes){
            set.instant.Text=left;
            set.instant.Font=Fit(left,210,32,14,true);
            set.all.Text=right;
            set.all.Font=Fit(right,273,32,14,true);
            set.instant.Enabled=set.all.Enabled=tradeOn.Checked;
            Style(set.instant,scope==Scope.Instant);Style(set.all,scope==Scope.All);
            set.status.ForeColor=page?.LargeGap==true||dirty||live!=null&&page?.Minimum==null?cream:mint;
            set.status.Text=message;
        }
        detailsButton.Text=product==null?"이름·설명 검색":currency?"화폐 시세 사이트 ↗":
            !tradeOn.Checked?"자동 조회 설정":dirty?"조건 적용 후 조회":lastSpec==null?"입력 조건 확인":"거래소 매물 보기";
        listRetry.Enabled=product!=null&&!currency&&!waiting&&tradeOn.Checked&&(dirty||lastSpec!=null);
        listWeb.Text=mainWeb.Text=currency?"화폐 시세 ↗":live?.Listings!=null?"같은 매물 검색 ↗":"카카오 거래소 ↗";
        listTitle.Text=chosen==null?"거래소 매물":chosen.Title+"  ·  "+scope.Short();
        listStatus.Text=page!=null?$"가격순 {page.Page.Read}건 확인  ·  {page.Rows.Length}건 비교  ·  {page.Page.Rejected+page.Unpriced}건 제외":
            waiting?"가격순으로 최대 10건을 확인해요.":dirty?"조건을 적용해 다시 조회하세요.":live!=null?"최저가를 확인하지 못했어요.":
            currency?"화폐는 교환 참고가로 확인하세요.":"Ctrl + D로 장비·젬을 조회하면 여기에 표시돼요.";
        for(int i=0;i<10;i++){
            var o=page?.Rows.ElementAtOrDefault(i);
            rows[i,0].Text=o==null?"":(i==0?"★ ":"  ")+o.Original;
            rows[i,1].Text=o==null?"":" "+o.Converted;
            rows[i,2].Text=o==null?"":" "+(o.Detail==""?"—":o.Detail);
        }
        listConditions.Text=chosen?.Mods.Length>0?"적용 옵션   "+string.Join("  /  ",chosen.Mods.Select(m=>m.Label)):
            chosen?.Criteria??"같은 베이스와 조건을 기준으로 비교해요.";
        listFx.Text=page==null?"장비와 젬의 등록 가격을 비교해요.":page.SameUnitOnly?"환율을 확인할 수 없어 같은 화폐로만 비교했어요.":
            $"1신성 ≈ {Catalog.Ex(page.Rates.Info.Rate)}   /   환율 {page.Rates.Info.Stamp}";
    }
}

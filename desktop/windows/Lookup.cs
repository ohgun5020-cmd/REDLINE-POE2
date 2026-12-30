using System.Globalization;

namespace Redline;
internal sealed partial class MainWindow {
    CancellationTokenSource? priceWork,ratesWork;
    static void Cancel(ref CancellationTokenSource? task){
        var old=task;task=null;if(old==null)return;
        old.Cancel();old.Dispose();
    }
    void ClearSelectedItem(bool readingNow=false){
        if(closed||changing)return;
        Cancel(ref priceWork);Cancel(ref ratesWork);ResetListings();product=null;details=new();quote=null;lastHit=new([],new(),false);screenSource=false;
        scope=Scope.Instant;showDirect=false;compareKey=compareName="";ClearPrices();
        changing=true;itemList.Items.Clear();if(readingNow)item.Clear();changing=false;UpdateInputs();
        itemStatus.Text=readingNow?"아이템 설명을 읽고 있어요.":"한글·영어로 검색하거나 Ctrl + V로 붙여넣으세요.";
        SetPriceCard(readingNow?new Card("아이템 시세","아이템 읽는 중","새 아이템을 확인하고 있어요.",0,"화면 인식",
            "잠시만 기다려 주세요","이전 아이템의 가격을 지웠어요.","인식이 어렵다면 Ctrl + C 후 Ctrl + Shift + D를 사용하세요.","화면과 설명은 저장하지 않아요."):Intro(),false);
    }
    void FillExample(string text){item.Text=text;ManualSearch();}
    void ManualSearch(){
        var text=item.Text.Trim();
        if(text.Length==0){itemStatus.Text="이름이나 아이템 설명을 입력하세요.";return;}
        try{SetHit(book.Parse(text),false,false);}
        catch{itemStatus.Text="이름과 아이템 설명을 다시 확인해 주세요.";}
    }
    void SetHit(Selection hit,bool ocr,bool floating){
        Cancel(ref priceWork);ResetListings();
        lastHit=hit;screenSource=ocr;
        changing=true;
        if(floating)item.Text=hit.Chosen?.Kr??"";
        itemList.BeginUpdate();itemList.Items.Clear();itemList.Items.AddRange(hit.Rows);
        itemList.SelectedIndex=hit.Chosen==null?-1:0;itemList.EndUpdate();
        changing=false;
        itemStatus.Text=hit.Chosen!=null?hit.Chosen.Label:hit.Rows.Length>0?$"{hit.Rows.Length}개 후보 중 정확한 항목을 선택하세요.":hit.Message;
        if(hit.Chosen!=null){ChooseProduct(hit.Chosen,hit.Info,ocr,floating);return;}
        product=null;details=hit.Info;quote=null;UpdateInputs();
        SetPriceCard(Cards.Missing(hit),floating);
    }
    void UpdateInputs() {
        changing=true;
        count.Text=details.Count.ToString();level.Text=details.Level?.ToString()??"";
        sockets.Text=details.Sockets?.ToString()??"";quality.Text=details.Quality?.ToString()??"";
        count.Enabled=product?.Kind=="currency";
        level.Enabled=product?.Kind=="base";
        sockets.Enabled=product?.Kind is "base" or "unique";quality.Enabled=product?.Kind is "base" or "unique" or "gem";
        changing=false;
    }
    void EditDetails() {
        if(changing||product==null)return;
        int? Read(TextBox v)=>v.Text.Trim()==""?null:int.TryParse(v.Text,out int n)?n:-1;
        details=details with {Count=Read(count)??1,Level=Read(level),Sockets=Read(sockets),Quality=Read(quality)};
        if(product.Kind=="currency"){
            Cancel(ref priceWork);SetComparisonItem();UpdatePriceCard(false,false);return;
        }
        Cancel(ref priceWork);ResetListings();SetComparisonItem();dirty=tradeOn.Checked;ChangeNotice();
    }
    async void ChooseProduct(Product selected,ItemInfo info,bool ocr,bool floating) {
        if(closed)return;
        Cancel(ref priceWork);ResetListings();
        if(product!=selected)scope=Scope.Instant;
        if(product!=selected||details!=info){compareKey=compareName="";ClearPrices();}
        product=selected;details=info;screenSource=ocr;quote=market.Local(selected);
        itemStatus.Text=selected.Label+(info.Corrupt&&!selected.Corrupt?"  ·  타락":"");UpdateInputs();
        var spec=tradeOn.Checked?TradeSpec.Make(book,selected,info,scope):null;
        bool refreshCurrency=online.Checked&&selected.Kind=="currency"&&!info.Invalid;
        if(spec==null&&!refreshCurrency){UpdatePriceCard(floating,false);return;}
        var job=priceWork=new CancellationTokenSource();long id=revision;
        bool Current()=>!closed&&job==priceWork&&product==selected&&!dirty;
        bool Overlay()=>floating&&id==revision&&mode==Mode.Price;
        try{
            if(spec!=null) {
                lastSpec=spec;waiting=true;
                if(floating&&currentPanel!=4)SetTab(4);
                SetPriceCard(TradeCards.Loading(spec),Overlay());
                var value=await autoPrice.Read(spec,info,online.Checked,job.Token);
                if(!Current()||spec!=lastSpec)return;
                live=value;waiting=false;
                if(Overlay())expires=Environment.TickCount64+14500;
                SetPriceCard(value.Card,Overlay());return;
            }
            UpdatePriceCard(Overlay(),true);
            var fresh=await market.Lookup(selected,job.Token);
            if(!Current())return;
            quote=fresh;UpdatePriceCard(Overlay(),false);
        }catch(OperationCanceledException){}
        catch{
            if(!Current())return;
            waiting=false;
            if(spec==null)UpdatePriceCard(Overlay(),false);
            else{
                var card=TradeCards.Unavailable(book,spec,info,quote,"거래소 조회 실패");
                live=new(spec,card);SetPriceCard(card,Overlay());
            }
        }finally{if(job==priceWork){priceWork=null;job.Dispose();}}
    }
    void UpdatePriceCard(bool floating,bool pending) {
        if(product==null||closed)return;
        SetPriceCard(Cards.Build(book,product,details,quote,pending,screenSource),floating);
    }
    void SetPriceCard(Card card,bool floating) {
        if(closed)return;priceDisplay.Change(Render.Price(card,ui));
        listDisplay.Change(Render.Price(card,ui));RefreshListings();
        if(floating&&mode==Mode.Price&&Desktop.View(active) is GameView view){
            hud.DrawCard(view,false,s=>Render.Price(card,s),OverlayScale);
        }
    }
    void SetComparisonItem(){
        string key=product==null?"":product.Label+" · "+details.Summary+" · "+details.Count+" · "+lastSpec?.CriteriaKey;
        if(key==compareKey)return;
        compareKey=key;compareName=product==null?"":product.Kr+(product.Kind=="unique"?" · "+product.BaseKR:
            product.Kind=="base"&&details.Summary.Length>0?" · "+details.Summary:"");
        showDirect=false;ClearPrices();
    }
    void OpenCompare(){showDirect=false;SetTab(1);instant.Focus();}
    void ClearPrices(){instant.Clear();direct.Clear();RefreshComparison();}
    async void UpdateRates(){
        Cancel(ref ratesWork);var job=ratesWork=new CancellationTokenSource();
        try{
            var local=await market.Rates(false,job.Token);if(closed||job!=ratesWork)return;
            conversion=local;
            RefreshComparison();
            if(online.Checked) {
                var fresh=await market.Rates(true,job.Token);if(closed||job!=ratesWork)return;
                conversion=fresh;RefreshComparison();
            }
        }catch(OperationCanceledException){}catch{if(!closed&&job==ratesWork)compareStatus.Text="환율을 가져오지 못했어요.";}
        finally{if(job==ratesWork){ratesWork=null;job.Dispose();}}
    }
    void RefreshComparison(){
        if(conversion==null||closed)return;
        Style(justInstant,!showDirect);Style(includeDirect,showDirect);
        var result=conversion.Compare(instant.Text,direct.Text);
        var card=Cards.Offers(result,conversion,showDirect,compareName,product?.Kind=="unique",details.NameEstimated||details.Blocked);
        offerDisplay.Change(Render.Price(card,ui));
        compareStatus.Text=result.Invalid==0?$"1신성 = {Catalog.Ex(conversion.Info.Rate)}    /    {conversion.Info.Stamp}":
            $"인식하지 못한 {result.Invalid}줄 제외  ·  예) 3엑잘, 1신성, 2 chaos";
        compareStatus.ForeColor=result.Invalid==0?soft:cream;
    }
    void RefreshZones(){
        changing=true;
        var pages=book.FindPages(zone.Text,act.SelectedIndex);
        zoneList.BeginUpdate();zoneList.Items.Clear();zoneList.Items.AddRange(pages);
        zoneList.SelectedIndex=guide.Current==null?-1:Array.IndexOf(pages,guide.Current);
        zoneList.EndUpdate();changing=false;
        guideStatus.Text=pages.Length>0?$"안내 {pages.Length}개  ·  지역이나 퀘스트를 선택하세요.":"검색어를 줄이거나 다른 장을 선택하세요.";
        if(pages.Length==1&&zone.Text.Trim().Length>0){
            guide=book.SelectPage(pages[0]);manualZone=true;ShowGuideInMain();
        }
    }
    void ShowGuideInMain(){
        if(closed)return;
        var show=pinned?guide with {Note="선택 고정"}:guide;
        guideDisplay.Change(Render.Guide(show,ui));
        if(guide.Current is Page g){
            changing=true;zoneList.SelectedItem=g;changing=false;
            guideStatus.Text=$"{g.Act}장  ·  {g.Kr}   /   단계 {guide.Index+1} / {guide.Pages.Length}"+(pinned?"   ·   고정 중":"");
        }
    }
    void UpdatePin(){
        if(guide.Current==null)pinned=false;
        pinButton.Text=pinned?"고정 풀기":"선택한 안내 고정";
        Style(pinButton,pinned);manualZone=true;ShowGuideInMain();
    }
    void TurnGuide(int delta,bool floating){
        if(guide.Current==null)return;
        guide=guide.Offset(delta);manualZone=true;
        ShowGuideInMain();
        if(floating&&Desktop.View(active) is GameView view){
            InterruptRead();mode=Mode.Guide;DisplayGuide(view,guide);
        }
    }
}

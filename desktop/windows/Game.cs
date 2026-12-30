namespace Redline;

internal sealed partial class MainWindow {
    enum Mode { Closed,Price,Guide }
    Mode mode;
    nint active;
    long revision,expires;
    CancellationTokenSource? reading;
    LocalOcr? engine;
    bool loading,pinned,manualZone;
    bool English=>language.SelectedIndex==1;
    bool HasGuide=>guide.Current!=null&&(manualZone||guide.Note!="미리보기");
    async void StartEngine(){
        if(closed||loading)return;
        if(engine!=null){PrepareLanguage();return;}
        var unavailable=StartupCheck.Ocr(English);
        if(unavailable!=null){engineLabel.Text=unavailable;engineLabel.ForeColor=cream;return;}
        loading=true;
        engineLabel.Text="한글·영문 인식 준비 중   /   직접 검색은 바로 사용할 수 있어요.";
        bool en=English;
        try{
            var e=await Task.Run(()=>{
                var ocr=new LocalOcr(Path.Combine(AppContext.BaseDirectory,"models"));
                try{ocr.Prepare(en);return ocr;}catch{ocr.Dispose();throw;}
            });
            if(closed){e.Dispose();return;}
            engine=e;PrepareLanguage();
        }catch{
            if(!closed){engineLabel.Text="화면 인식 불가  ·  models 폴더와 Visual C++ x64 확인  /  복사·직접 검색 가능";engineLabel.ForeColor=cream;}
        }finally{loading=false;}
    }
    bool testing;
    async void RunChecks() {
        if(loading||testing||closed)return;
        if(engine==null){StartEngine();return;}
        testing=true;bool en=English;var e=engine;
        engineLabel.Text="예시 문구로 화면 인식을 점검하고 있어요. 게임 화면은 읽지 않아요.";
        try {
            var result=await Task.Run(()=>Diagnostics.Run(book,e,en));
            if(!closed){engineLabel.Text=(en?"영어":"한글")+" 테스트    /    "+result.Report;engineLabel.ForeColor=result.Passed?mint:cream;}
        }catch{if(!closed){engineLabel.Text="인식 테스트 실패  ·  압축을 모두 풀었는지 확인하고 복사 조회를 사용하세요.";engineLabel.ForeColor=cream;}}
        finally{testing=false;}
    }
    async void PrepareLanguage(){
        if(closed||engine==null)return;
        var e=engine;bool en=English;
        var unavailable=StartupCheck.Ocr(en);
        if(unavailable!=null){engineLabel.Text=unavailable;engineLabel.ForeColor=cream;return;}
        try{
            await Task.Run(()=>e.Prepare(en));
            if(!closed&&en==English){engineLabel.Text=(en?"영문":"한글")+" 인식 준비 완료     /     Ctrl + C 후 Ctrl + Shift + D로도 조회할 수 있어요.";engineLabel.ForeColor=mint;}
        }catch{if(!closed){engineLabel.Text="언어 파일 확인 필요  ·  models 폴더와 함께 압축을 풀어 주세요.";engineLabel.ForeColor=cream;}}
    }
    void InterruptRead(){
        revision++;Cancel(ref reading);
    }
    void StopHud() {
        InterruptRead();mode=Mode.Closed;
        if(!hud.IsDisposed&&hud.Visible)hud.Hide();
    }
    void Tick(object? sender,EventArgs e) {
        if(closed)return;
        var h=shortcutsOn.Checked?Desktop.ActiveGame():0;
        int interval=h!=0?15:shortcutsOn.Checked?160:400;
        if(timer.Interval!=interval)timer.Interval=interval;
        if(h!=active){
            active=h;shortcut.Leave();StopHud();
        }
        string status=!shortcutsOn.Checked?"단축키 일시 정지":h==0?"POE 2를 맨 앞에 두면 단축키가 켜져요":"●   게임 연결됨    /    단축키 사용 중";
        if(stateLabel.Text!=status)stateLabel.Text=status;
        if(h==0)return;
        if(mode==Mode.Price&&Environment.TickCount64>=expires)StopHud();
        var key=shortcut.Poll(Desktop.ReadShortcuts(),tabOn.Checked,clipOn.Checked);
        if(key==ActionKey.None)return;
        if(key==ActionKey.Hide){StopHud();return;}
        if(Desktop.View(h) is not GameView view){StopHud();return;}
        switch(key){
            case ActionKey.Price:BeginRead(view,false);break;
            case ActionKey.ClipboardPrice:FromClipboard(view);break;
            case ActionKey.Tab:
                if(mode==Mode.Guide){StopHud();break;}
                if(pinned||!ocrOn.Checked||engine==null){Recall(view);break;}
                BeginRead(view,true);break;
            case ActionKey.Rescan:
                if(ocrOn.Checked&&engine!=null)BeginRead(view,true,true);else Recall(view);
                break;
            case ActionKey.LastGuide:if(mode==Mode.Guide)StopHud();else Recall(view);break;
            case ActionKey.Previous:if(mode==Mode.Price){SelectScope(Scope.Instant,true);break;}if(HasGuide)TurnGuide(-1,true);else Recall(view);break;
            case ActionKey.Next:if(mode==Mode.Price){SelectScope(Scope.All,true);break;}if(HasGuide)TurnGuide(1,true);else Recall(view);break;
        }
    }
    void Recall(GameView v){
        InterruptRead();mode=Mode.Guide;
        DisplayGuide(v,HasGuide?guide:new([],0,false,engine==null?"인식 준비 중 · 직접 검색 가능":"먼저 지역을 선택하세요"));
    }
    void DisplayGuide(GameView view,ZoneSelection page){
        if(closed||mode!=Mode.Guide)return;
        if(pinned&&page.Current!=null)page=page with {Note="선택 고정"};
        hud.DrawCard(view,true,s=>Render.Guide(page,s),OverlayScale);
    }
    void SetPriceMode() {
        ClearSelectedItem(true);
        mode=Mode.Price;expires=Environment.TickCount64+23000;
        if(currentPanel!=0)SetTab(0);
    }
    void FromClipboard(GameView view) {
        StopHud();SetPriceMode();
        if(Desktop.ActiveGame()!=view.Window)return;
        try{
            string content=Clipboard.GetText(TextDataFormat.UnicodeText);
            if(!Catalog.IsTooltip(content)){
                SetHit(new([],new(),false,"","아이템 설명을 먼저 Ctrl + C로 복사하세요"),false,true);return;
            }
            var hit=book.Parse(content,false);
            SetHit(hit,false,true);
        }catch{SetHit(new([],new(),false,"","클립보드를 읽지 못했어요"),false,true);}
    }
    async void BeginRead(GameView view,bool isGuide,bool alreadyOpen=false) {
        StopHud();
        if(isGuide)mode=Mode.Guide;else SetPriceMode();
        if(engine==null||!ocrOn.Checked) {
            if(isGuide){Recall(view);return;}
            SetHit(new([],new(),false,"",engine==null?"화면 인식 준비 상태를 확인하세요":"설정에서 화면 인식을 켜 주세요"),false,true);return;
        }
        if(!isGuide&&!view.Bounds.Contains(view.Cursor)){
            SetHit(new([],new(),false,"","게임 안의 아이템에 마우스를 올려 주세요"),false,true);return;
        }
        var e=engine;bool en=English;
        var unavailable=StartupCheck.Ocr(en);
        if(unavailable!=null){engineLabel.Text=unavailable;engineLabel.ForeColor=cream;return;}long id=revision;
        var job=reading=new CancellationTokenSource();var token=job.Token;
        bool Current()=>!closed&&!token.IsCancellationRequested&&revision==id&&Desktop.GetForegroundWindow()==view.Window;
        try{
            int wait=isGuide?(alreadyOpen?55:delay.SelectedIndex switch{0=>100,2=>350,_=>180}):95;
            if(isGuide&&view.Bounds.Width>=1250){
                // The progress card stays on the opposite side of the single HUD crop.
                DisplayGuide(view,new([],0,false,"지도에서 지역 확인 중"));
            }
            await Task.Delay(wait,token);
            if(!Current())return;
            if(Desktop.View(view.Window) is not GameView now){StopHud();return;}
            if(!isGuide&&!now.Bounds.Contains(now.Cursor)){StopHud();return;}
            var area=Desktop.Region(now,isGuide);
            if(isGuide&&hud.Visible&&area.IntersectsWith(hud.Bounds))hud.Hide();
            var frame=Desktop.CaptureOnce(now,area);
            int x=now.Cursor.X-area.X,y=now.Cursor.Y-area.Y;
            var detection=Task.Run(()=>{
                using(frame){return e.Read(frame,isGuide,en,x,y,token);}
            });
            if(!isGuide){
                var loadingCard=new Card("아이템 시세","아이템 읽는 중","게임 화면에서 한 번만 확인해요.",0,"화면 인식",
                    "잠시만 기다려 주세요","한글과 영문 설정을 게임에 맞춰 주세요.","인식이 어렵다면 Ctrl + C 후 Ctrl + Shift + D로 확인하세요.","화면과 설명은 저장하지 않아요.");
                hud.DrawCard(now,false,s=>Render.Price(loadingCard,s),OverlayScale);
            }else if(!hud.Visible)DisplayGuide(now,new([],0,false,"지도에서 지역 확인 중"));
            var result=await detection;
            if(!Current())return;
            if(isGuide){
                var found=book.DetectZone(result.Where(l=>l.Score>=.56).Select(l=>l.Text));
                if(found.Current!=null) {
                    if(!found.Certain&&HasGuide&&guide.Current?.Kr==found.Current.Kr&&guide.Current?.Act==found.Current.Act&&
                        found.Pages.Contains(guide.Current)&&guide.Certain){
                        found=found with {Index=Array.IndexOf(found.Pages,guide.Current),Note="지역 확인 · 이전 단계 유지"};
                    }
                    guide=found;manualZone=false;
                    if(alreadyOpen&&pinned){pinned=false;UpdatePin();}
                    ShowGuideInMain();
                }
                DisplayGuide(now,found);
            }else {
                var hit=book.DetectItem(result,x,y);
                SetHit(hit,true,true);
            }
        }catch(OperationCanceledException){}
        catch{
            if(!Current())return;
            if(isGuide)DisplayGuide(view,new([],0,false,"지역 인식 실패 · 직접 검색 가능"));
            else SetHit(new([],new(),false,"","화면을 읽지 못했어요"),true,true);
        }finally{
            if(reading==job){reading=null;job.Dispose();}
        }
    }
    void Shutdown(){
        if(closed)return;closed=true;timer.Stop();timer.Dispose();StopHud();Cancel(ref priceWork);Cancel(ref ratesWork);
        trade.Dispose();market.Dispose();hud.Dispose();
        engine?.Dispose();engine=null;
    }
}

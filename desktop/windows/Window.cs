using System.Globalization;
using System.Diagnostics;

namespace Redline;
internal sealed partial class MainWindow:Form {
    readonly Catalog book=new();
    readonly Market market;
    readonly Floating hud=new();
    readonly System.Windows.Forms.Timer timer=new(){Interval=15};
    readonly Shortcuts shortcut=new();
    readonly Color paper=Color.FromArgb(18,23,30),field=Color.FromArgb(34,43,55),soft=Color.FromArgb(177,190,202),
          mint=Color.FromArgb(91,224,193),cream=Color.FromArgb(255,220,162),white=Color.FromArgb(242,244,246),
          coral=Color.FromArgb(239,106,88),muted=Color.FromArgb(71,83,97);
    readonly float ui;
    readonly Panel[] panels=[new(),new(),new(),new(),new()];
    readonly List<Button> tabs=[];
    readonly Dictionary<(float,bool),Font> typefaces=new();
    readonly PictureSurface priceDisplay=new(),guideDisplay=new(),offerDisplay=new();
    readonly TextBox item=new(),zone=new(),instant=new(),direct=new(),level=new(),sockets=new(),quality=new(),count=new();
    readonly ListBox itemList=new(),zoneList=new();
    readonly ComboBox act=new(),language=new(),scale=new(),delay=new();
    readonly CheckBox shortcutsOn=new(),tabOn=new(),clipOn=new(),online=new(),ocrOn=new();
    Label stateLabel=null!,engineLabel=null!,itemStatus=null!,guideStatus=null!,compareStatus=null!;
    Button justInstant=null!,includeDirect=null!,pinButton=null!;
    bool changing,showDirect,screenSource,closed;
    int currentPanel;
    Product? product;
    ItemInfo details=new();
    Quote? quote;
    Selection lastHit=new([],new(),false);
    Conversion? conversion;
    string compareName="",compareKey="";
    ZoneSelection guide=new([],0,false);
    float OverlayScale=>scale.SelectedIndex switch{0=>.85f,2=>1.18f,3=>1.35f,_=>1f};
    int Unit(float u)=>(int)Math.Round(u*ui);
    Font Face(float px,bool weight=false) {
        if(typefaces.TryGetValue((px,weight),out var f))return f;
        return typefaces[(px,weight)]=new Font(KoreanFont.Family,Math.Max(10,px*ui),weight?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    }
    const TextFormatFlags MeasureFlags=TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
    Font Fit(string text,int width,int height,float size,bool weight){
        for(float px=size;px>=10;px-=.5f){
            var face=Face(px,weight);
            var m=TextRenderer.MeasureText(text,face,Size.Empty,MeasureFlags);
            if(m.Width<=Unit(width)&&m.Height<=Unit(height))return face;
        }
        return Face(10,weight);
    }
    T Put<T>(Control root,T ctl,int x,int y,int w,int h)where T:Control {
        ctl.SetBounds(Unit(x),Unit(y),Unit(w),Unit(h));root.Controls.Add(ctl);return ctl;
    }
    Label Caption(Control host,string s,int x,int y,int w,int h=24,float size=14,bool bold=false,Color? col=null) {
        return Put(host,new Label{AutoSize=false,UseMnemonic=false,AutoEllipsis=true,Text=s,TextAlign=ContentAlignment.MiddleLeft,
            Font=Face(size,bold),ForeColor=col??soft,BackColor=Color.Transparent},x,y,w,h);
    }
    Button Push(Control host,string s,int x,int y,int w,int h,Action action,bool accent=false){
        var b=new Button{FlatStyle=FlatStyle.Flat,Text=s,Font=Fit(s,w-7,h-5,14,true),ForeColor=accent?paper:white,
            BackColor=accent?mint:field,UseVisualStyleBackColor=false,Cursor=Cursors.Hand,TabStop=true,UseMnemonic=false};
        b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=accent?Color.FromArgb(151,241,218):Color.FromArgb(58,73,88);
        b.Click+=(_,_)=>action();return Put(host,b,x,y,w,h);
    }
    void Style(Button b,bool selected) {
        b.BackColor=selected?Color.FromArgb(37,64,67):field;b.ForeColor=selected?mint:soft;
        b.FlatAppearance.BorderColor=selected?mint:field;b.FlatAppearance.BorderSize=selected?1:0;
    }
    void Box(Control host,TextBox tb,string tip,int x,int y,int w,int h,int max=12000,bool multiline=false){
        tb.Multiline=multiline;tb.AcceptsReturn=multiline;tb.ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None;
        tb.AutoSize=false;tb.Font=Face(15);tb.MaxLength=max;tb.BorderStyle=BorderStyle.FixedSingle;tb.PlaceholderText=tip;
        tb.ForeColor=white;tb.BackColor=field;tb.WordWrap=true;Put(host,tb,x,y,w,h);
    }
    void Choice(Control host,ComboBox cb,string[] items,int index,int x,int y,int w) {
        cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.FlatStyle=FlatStyle.Flat;cb.ForeColor=white;
        cb.BackColor=field;cb.Font=Face(14,true);cb.Items.AddRange(items);cb.SelectedIndex=index;Put(host,cb,x,y,w,34);
    }
    void Options(Control host,CheckBox c,string text,bool initial,int x,int y,int w) {
        c.AutoSize=false;c.Font=Face(15,true);c.BackColor=Color.Transparent;c.ForeColor=white;
        c.Text=text;c.Checked=initial;Put(host,c,x,y,w,33);
    }
    void Choices(Control host,ListBox list,int x,int y,int w,int h){
        list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=Unit(31);list.IntegralHeight=false;list.ForeColor=white;
        list.BackColor=field;list.BorderStyle=BorderStyle.None;list.Font=Face(14);
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=list.Items.Count)return;
            var value=list.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            using var bg=new SolidBrush(selected?Color.FromArgb(34,71,72):e.Index%2==0?field:Color.FromArgb(29,37,48));
            e.Graphics.FillRectangle(bg,e.Bounds);
            var r=e.Bounds;r.Inflate(-Unit(9),0);
            string label=value is Product pr&&pr.Kind=="currency"?pr.Kr+"    /    "+pr.En:value?.ToString()??"";
            TextRenderer.DrawText(e.Graphics,label,list.Font,r,selected?mint:white,
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        Put(host,list,x,y,w,h);
    }
    void SetTab(int i){
        for(int j=0;j<tabs.Count;j++){panels[j].Visible=j==i;Style(tabs[j],j==i);}
        currentPanel=i;if(i==1){SetComparisonItem();UpdateRates();}if(i==2&&guide.Current!=null)ShowGuideInMain();if(i==4)RefreshListings();
    }
    public MainWindow(Rectangle? workArea=null,int? initialDpi=null,IPriceLookup? lookup=null) {
        market=new(book);autoPrice=lookup??new PriceCheck(book,trade,market);
        var screen=workArea??Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,1280,720);
        // WinForms PerMonitorV2 supplies physical pixels. Allow larger text at
        // high DPI, but leave room for the non-client frame and the taskbar.
        float ratio=Math.Clamp((initialDpi??DeviceDpi)/96f,1f,3f);
        float fit=Math.Min((screen.Width-36f*ratio)/988,(screen.Height-Math.Max(75f,52f*ratio))/666);
        ui=Math.Clamp(Math.Min(fit,Math.Max(ratio,screen.Height/1060f)),.68f,1.7f);
        SuspendLayout();AutoScaleMode=AutoScaleMode.None;BackColor=paper;ForeColor=white;Font=Face(14);
        Text="REDLINE   v1.2.0    /    POE 2   1.0     ·     Windows";MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedSingle;
        StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(Unit(988),Unit(666));DoubleBuffered=true;
        try{Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!);}catch{ShowIcon=false;}
        var logo=Caption(this,"REDLINE",25,13,154,42,26,true,coral);
        logo.AutoEllipsis=false;
        logo.Font=Fit("REDLINE",148,40,26,true);
        var version=Caption(this,"v1.2.0",181,20,65,34,13,true,cream);
        version.Font=Fit(version.Text,63,32,13,true);
        var league=Caption(this,"POE 2    /    "+book.Db.League,250,19,342,34,14,true,soft);
        league.Font=Fit(league.Text,340,32,14,true);
        stateLabel=Caption(this,"게임을 기다리는 중",595,16,362,34,14,true,mint);stateLabel.TextAlign=ContentAlignment.MiddleRight;
        string[] names=["Ctrl + D    시세","수동 비교","Tab    길잡이","설정 · 도움말","거래소 매물"];
        int[] order=[0,2,3,4,1];
        for(int j=0;j<names.Length;j++){
            int i=j;tabs.Add(Push(this,names[j],25+order[j]*190,65,178,42,()=>SetTab(i)));
            Put(this,panels[j],25,120,939,482);
        }
        BuildSearch();BuildCompare();BuildBook();BuildSettings();BuildListings();RefreshListings();
        Put(this,new Panel{BackColor=muted},25,609,938,1);
        engineLabel=Caption(this,"화면 인식 준비 중",26,616,625,35,13,true,cream);
        Push(this,"브라우저 수첩",678,620,147,32,LaunchNotebook);
        Push(this,"종료",834,620,128,32,Close);
        SetTab(0);UpdateInputs();ResumeLayout(false);
        Shown+=(_,_)=>{
            timer.Tick+=Tick;timer.Start();StartEngine();
            guide=book.SelectPage(book.Pages.First(g=>g.Kr=="발굴터")) with {Note="미리보기"};ShowGuideInMain();
            RefreshZones();item.Focus();
        };
        FormClosing+=(_,_)=>Shutdown();
        Disposed+=(_,_)=>{foreach(var font in typefaces.Values)font.Dispose();typefaces.Clear();};
    }
    void BuildSearch() {
        var p=panels[0];
        Caption(p,"아이템 이름 또는 복사한 설명",0,0,400,28,16,true,white);
        Box(p,item,"예) 엑잘 12개, 전쟁광 활 82렙 3홈",0,35,404,69,12000,true);
        item.TextChanged+=(_,_)=>{if(!changing&&(product!=null||itemList.Items.Count>0||lastHit.Message.Length>0))ClearSelectedItem();};
        item.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter&&!e.Shift){e.SuppressKeyPress=true;ManualSearch();}};
        Push(p,"검색",0,113,85,35,ManualSearch,true);
        Push(p,"제왕",94,113,70,35,()=>FillExample("제왕 2개"));
        Push(p,"슬리버텅",172,113,98,35,()=>FillExample("슬리버텅"));
        Push(p,"3홈 전쟁광 활",278,113,126,35,()=>FillExample("전쟁광 활 82렙 3홈"));
        itemStatus=Caption(p,"한글·영어로 검색하거나 Ctrl + V로 붙여넣으세요.",0,154,404,34,13,false,soft);
        Choices(p,itemList,0,190,404,158);
        itemList.SelectedIndexChanged+=(_,_)=>{if(!changing&&itemList.SelectedItem is Product sel)ChooseProduct(sel,lastHit.Info with{NameEstimated=false},screenSource,false);};
        string[] labels=["수량","아이템 레벨","홈 수","품질 %"];TextBox[] boxes=[count,level,sockets,quality];
        for(int i=0;i<4;i++){
            Caption(p,labels[i],i*103,354,98,25,13,true,soft);Box(p,boxes[i],i==0?"1":"미확인",i*103,383,95,31,i==0?5:3);
            boxes[i].TextChanged+=(_,_)=>EditDetails();
            boxes[i].KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ApplyDetails();}};
        }
        detailsButton=Push(p,"거래소 매물 보기",0,428,228,41,ApplyDetails,true);
        mainWeb=Push(p,"카카오 거래소 ↗",236,428,168,41,OpenMarket);
        Put(p,priceDisplay,430,5,508,344);
        AddScopes(p);
    }
    void BuildCompare() {
        var p=panels[1];
        Caption(p,"즉시 구매 매물",0,0,398,27,16,true,cream);
        Caption(p,"판매자 답변을 기다리지 않고 바로 살 수 있는 매물",0,28,410,24,13);
        Box(p,instant,"예) 30신성\r\n29신성",0,57,404,109,4000,true);
        Caption(p,"직접 거래 매물",0,178,398,28,16,true,mint);
        Caption(p,"판매자에게 귓속말을 보내고 만나서 사는 매물",0,205,410,24,13);
        Box(p,direct,"예) 2엑잘\r\n1엑잘",0,235,404,108,4000,true);
        instant.TextChanged+=(_,_)=>RefreshComparison();direct.TextChanged+=(_,_)=>RefreshComparison();
        compareStatus=Caption(p,"한 줄에 수량과 화폐를 적으면 자동으로 환산해요.",0,348,404,34,13,false,soft);
        Push(p,"카카오 거래소 열기 ↗",0,392,222,40,OpenMarket,true);
        Push(p,"가격 비우기",230,392,174,40,ClearPrices);
        Caption(p,"검색 결과에서 가격을 확인한 뒤 두 칸에 나눠 적으세요.",0,439,409,33,13);
        justInstant=Push(p,"즉시 구매만",430,5,211,45,()=>{showDirect=false;RefreshComparison();});
        includeDirect=Push(p,"즉시 구매 + 직접 거래",650,5,288,45,()=>{showDirect=true;RefreshComparison();});
        Put(p,offerDisplay,430,66,508,344);
        Caption(p,"입력한 매물에서만 최저가를 계산해요.",430,421,502,26,15,true,cream);
        Caption(p,"아이템·레벨·홈·옵션이 같은 매물끼리 비교하세요.",430,450,502,27,13);
    }
    void BuildBook(){
        var p=panels[2];
        Caption(p,"지역 · 퀘스트 검색",0,0,243,29,16,true,white);
        Choice(p,act,["모든 장","1장","2장","3장","4장","5장","6장"],0,265,2,139);
        Box(p,zone,"예) 발굴터, The Excavation, 베네딕투스",0,46,404,34,130);
        Choices(p,zoneList,0,97,404,276);
        zone.TextChanged+=(_,_)=>RefreshZones();act.SelectedIndexChanged+=(_,_)=>RefreshZones();
        zoneList.SelectedIndexChanged+=(_,_)=>{
            if(changing||zoneList.SelectedItem is not Page g)return;
            guide=book.SelectPage(g);ShowGuideInMain();manualZone=true;
        };
        guideStatus=Caption(p,"지도를 열면 화면 오른쪽 위 지역을 읽어요.",0,379,410,34,13);
        Push(p,"이전 단계",0,424,124,42,()=>TurnGuide(-1,false));
        Push(p,"다음 단계",132,424,124,42,()=>TurnGuide(1,false));
        pinButton=Push(p,"선택한 안내 고정",264,424,140,42,()=>{pinned=!pinned;UpdatePin();});
        Put(p,guideDisplay,430,4,508,432);
        Caption(p,"Ctrl + Shift + Space로 마지막 안내를 다시 열거나 닫을 수 있어요.",430,444,507,33,13);
    }
    void BuildSettings(){
        var p=panels[3];
        Caption(p,"게임 단축키 및 화면 읽기",0,0,400,36,18,true,cream);
        Options(p,shortcutsOn,"게임이 앞에 있을 때 단축키 사용",true,0,43,409);
        Options(p,tabOn,"Tab으로 길잡이 열고 닫기",true,0,84,408);
        Options(p,ocrOn,"Ctrl + D와 Tab에서 화면 한 번 읽기",true,0,125,417);
        Options(p,clipOn,"Ctrl + Shift + D로 복사한 설명 읽기",true,0,166,418);
        Options(p,online,"poe.ninja에서 화폐·환율 갱신",true,0,207,410);
        Options(p,tradeOn,"장비·젬 거래소 최저가 자동 조회 (비공식)",true,0,246,423);
        Caption(p,"게임 언어",0,284,146,32,14,true);
        Choice(p,language,["한국어","English"],0,160,283,245);
        Caption(p,"안내 크기",0,326,147,32,14,true);
        Choice(p,scale,["작게","기본","크게","아주 크게"],1,160,325,245);
        Caption(p,"지도 표시 대기",0,368,149,32,14,true);
        Choice(p,delay,["빠르게  ·  100 ms","기본  ·  180 ms","여유 있게  ·  350 ms"],1,160,367,245);
        Push(p,"시세 참고 사이트 ↗",0,422,197,41,()=>Desktop.OpenLink(market.NinjaUrl));
        Push(p,"인식 테스트 · 재시도",205,422,200,41,RunChecks,true);
        Caption(p,"PC방에서 쓰는 순서",430,0,504,36,18,true,cream);
        string[] help=[
            "1. 카카오 POE 2를 전체 창 모드로 실행하세요.",
            "2. 아이템 위에 마우스를 두고 Ctrl + D를 누르세요.",
            "3. 시세 창에서 Ctrl + Shift + ← 즉시 구매만, → 직접 거래 포함",
            "4. Tab으로 지도를 열면 왼쪽에 지역 안내가 나와요.",
            "5. 길잡이에서 Ctrl + Shift + ← / → 단계 이동, ↓ 다시 읽기",
            "6. 인식이 어려우면 Ctrl + C 후 Ctrl + Shift + D로 조회하세요."
        ];
        for(int i=0;i<help.Length;i++)Caption(p,help[i],430,45+36*i,509,33,14,false,white);
        Caption(p,"거래소 시세와 개인정보",430,264,504,34,17,true,mint);
        Caption(p,"가격순 최대 10건 중 조건이 맞는 매물을 비교해요. 10엑잘 이상은 그레이트, 1엑잘 이상은 굿, 그 미만은 노멀입니다.",430,303,506,53,14);
        Caption(p,"거래소에는 아이템 이름과 검색 조건만 보내요. 화면과 복사한 설명 원문은 저장하거나 전송하지 않아요. 계정이나 쿠키를 사용하지 않아요.",430,357,506,71,14);
        Caption(p,"비공식 조회가 막히면 카카오 거래소를 열어 확인하세요.",430,435,506,37,14,true,cream);
        shortcutsOn.CheckedChanged+=(_,_)=>StopHud();
        tabOn.CheckedChanged+=(_,_)=>StopHud();ocrOn.CheckedChanged+=(_,_)=>StopHud();
        online.CheckedChanged+=(_,_)=>MarketOptionsChanged();
        tradeOn.CheckedChanged+=(_,_)=>MarketOptionsChanged();
        language.SelectedIndexChanged+=(_,_)=>{StopHud();PrepareLanguage();};
    }
    void LaunchNotebook() {
        string path=Path.Combine(AppContext.BaseDirectory,"REDLINE-PC.html");
        if(!File.Exists(path))path=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","REDLINE-PC.html"));
        if(!File.Exists(path)){engineLabel.Text="압축본에서 REDLINE-PC.html을 직접 열어 주세요.";return;}
        try{Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}catch{engineLabel.Text="REDLINE-PC.html을 브라우저로 열어 주세요.";}
    }
}

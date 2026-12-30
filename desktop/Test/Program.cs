using Redline;
using System.Diagnostics;
using System.Globalization;
using SkiaSharp;
using Microsoft.ML.OnnxRuntime;
using System.Text;

var catalog=new Catalog();
using var market=new Market(catalog);
int runs=0;
void Is(bool ok,string label){runs++;if(!ok)throw new Exception("FAIL "+label);}
Product prod(string text)=>catalog.Parse(text).Chosen??throw new Exception("no exact result "+text);
if(args.Contains("inspect")) {
    Console.WriteLine("ORT "+string.Join(" ",typeof(OrtEnv).GetMethods().Select(p=>p.Name).Where(n=>n.Contains("elemetry")||n.Contains("IsCreated"))));
    Console.WriteLine("Skia typefaces "+string.Join(" / ",SKFontManager.Default.FontFamilies.Where(n=>n.Contains("Gothic"))));
    foreach(var lang in new[]{"detect","en","ko"}){
        using var s=new InferenceSession("models/"+lang+".onnx");
        Console.WriteLine(lang+" "+string.Join(" ",s.InputMetadata.Concat(s.OutputMetadata).Select(k=>k.Key+"["+string.Join(",",k.Value.Dimensions)+"]")));
    }
}
foreach(var p in catalog.Items){
    Is(catalog.Exact(p.En).Contains(p),p.En);
    Is(catalog.Exact(p.Kr).Contains(p),p.Kr);
}
foreach(var p in catalog.Pages) {
    Is(catalog.FindPages(p.Kr).Contains(p),p.Kr);
    Is(catalog.FindPages(p.En).Contains(p),p.En);
    Is(catalog.DetectZone([p.En]).Pages.Contains(p),p.En);
    Is(catalog.DetectZone([p.Kr]).Pages.Contains(p),p.Kr);
}
Is(catalog.DetectZone(["The Excavation","Witness the Hooded One"]).Index==1,"English quest");
Is(catalog.DetectZone(["발굴터","베네딕투스"]).Index==0,"Korean quest");
Is(catalog.DetectZone(["알수없는 지역"]).Current==null,"unknown area");
Is(catalog.Parse("제왕 12개").Info.Count==12&&prod("제왕 12개").En=="Regal Orb","stack");
Is(catalog.Parse("10 엑잘").Info.Count==10&&prod("10 엑잘").En=="Exalted Orb","ex");
Is(catalog.Parse("슬리버텅").Rows.Length==2&&catalog.Parse("슬리버텅").Chosen==null,"unique choices");
Is(prod("슬리버텅 맹신자 활").Base=="Zealot Bow","specific");
Is(prod("Rarity: Unique\nSlivertongue\nRuneforged Zealot Bow\n--------\nItem Level: 82").Base=="Runeforged Zealot Bow","tooltip");
Is(catalog.Parse("Rarity: Unique\nSlivertongue\nOther Bow\n--------").Chosen==null,"no false base");
var corrupted=catalog.Parse("Rarity: Unique\nSlivertongue\nZealot Bow\n--------\nCorrupted");
Is(corrupted.Info.Corrupt&&corrupted.Chosen is Product good&&TradeSpec.Make(catalog,good,corrupted.Info,Scope.Instant)?.Corrupt==true&&Cards.Build(catalog,good,corrupted.Info,market.Local(good)).Tier==0,"no false corrupt");
Is(prod("등급: 일반\n전쟁광 활\n--------\n아이템 레벨: 82\n홈: S S S").Kind=="base","base");
foreach(string example in new[]{"전쟁광 활 82렙 3홈","Warmonger Bow ilvl 82 3홈","등급: 일반\n전쟁광 활\n--------\n아이템 레벨: 82\n홈: S S S","Rarity: Normal\nWarmonger Bow\n--------\nItem Level: 82\nSockets: S-S-S"}){
    var hit=catalog.Parse(example);Is(catalog.Evaluate(hit.Chosen!,hit.Info).Matched?.Grade=="SSS","white "+example);
}
foreach(var text in new[]{"희귀도: 희귀\n종말의 웃음\n전쟁광 활\n--------\n아이템 레벨: 82\n홈: S S S","Rarity: Magic\nBrutal Warmonger Bow\n--------\nItem Level: 82","Rarity: Normal\nWarmonger Bow\n--------\nItem Level: 82\nMirrored"}){
    var hit=catalog.Parse(text);Is(hit.Chosen!=null&&catalog.Evaluate(hit.Chosen!,hit.Info).Blocked,"protected "+text);
}
Is(catalog.Evaluate(prod("전쟁광 활"),new()).Missing!="","ask level first");
Is(catalog.Evaluate(prod("전쟁광 활"),new(82,3,0,Special:true)).Matched==null,"rare");
Is(catalog.Evaluate(prod("전쟁광 활"),new(82,3,0,Corrupt:true)).Matched==null,"corrupt");
Is(catalog.Parse("Item Class: Stackable Currency\nRarity: Currency\nRegal Orb\n--------\nStack Size: 13/20").Info.Count==13,"tooltip quantity");
Is(catalog.Parse("Rarity: Gem\nUncut Support Gem\n--------\nLevel: 3").Chosen?.En=="Uncut Support Gem (Level 3)","gem");
Is(market.Local(prod("엑잘"))!.Unit==1m&&market.Local(prod("제왕"))!.Unit!=1m,"not same currency");
foreach(var (n,k) in new[]{(0m,0),(.9999m,1),(1m,2),(9.999m,2),(10m,3)})Is(Catalog.Grade(n)==k,"grades");
var cv=await market.Rates(false);
var min=cv.Compare("12엑잘\n30신성\n10 엑잘","8 엑잘\n1엑잘\n82레벨");
Is(min.Instant?.Price==10&&min.Both?.Price==1&&min.Invalid==1,"min not first listing");
Is(cv.Compare("","3ex").Instant==null,"no instant");
Is(cv.Parse("1제왕")?.Price==market.Local(prod("제왕"))!.Unit,"regal conversion");
Is(cv.Parse("3.5 divine")?.Price==3.5m*cv.Info.Rate,"divine");
Is(cv.Parse("3홈")==null&&cv.Parse("갑옷 30")==null&&cv.Parse("0엑잘")==null,"reject non price");
Is(cv.Parse("1/3신성")==null&&cv.Compare("1/3신성","").Instant==null,"exclude fractional notation");
Is(cv.Parse("~b/o 1 divine")?.Price==cv.Info.Rate,"valid b/o");
Is(cv.Parse("1 제왕의 오브")?.Price==cv.Parse("1제왕")?.Price,"regal");
Is(cv.Parse("0.5 신성한 오브")?.Price==cv.Info.Rate/2m,"fraction");
foreach(var (p,threshold) in catalog.Db.Bases.Where(p=>p.Rules!.Contains(37)||p.Rules!.Contains(38)).Select(p=>(p,p.Rules!.Contains(37)?75:82))){
    Is(catalog.Evaluate(p,new(threshold,0,0)).Matched?.Grade=="A","threshold "+p.Kr);
    Is(catalog.Evaluate(p,new(threshold-1,0,0)).Matched==null,"below "+p.Kr);
}
foreach(var p in catalog.Db.Bases){
    var w=catalog.Evaluate(p,new(82,Catalog.InputError(new(82,3,25),p)==""?3:0,25));
    Is(!w.Blocked&&w.Missing=="",p.En+" white");
    Is(catalog.Evaluate(p,new(82,3,25,Corrupt:true)).Matched==null,p.En+" corrupt");
}
foreach(var p in catalog.Db.Prices.Where(p=>p.Kind=="currency")){
    var card=Cards.Build(catalog,p,new(),market.Local(p));
    Is(card.Tag.Contains("화폐거래용")&&card.Tier>=1,p.En+" currency badge");
}
Is(Cards.Build(catalog,prod("슬리버텅 맹신자 활"),new(),market.Local(prod("슬리버텅 맹신자 활"))).Tag.Contains("옵션 확인"),"unique caution");
Is(Cards.Build(catalog,prod("엑잘"),new(Count:10),market.Local(prod("엑잘"))).Tier==3,"stack tier");
var testkey=new Shortcuts();
Is(testkey.Poll(KeysDown.Tab)==ActionKey.None,"suppress held on focus");
testkey.Poll(0);
Is(testkey.Poll(KeysDown.Tab)==ActionKey.Tab,"map opens");
for(int i=0;i<32;i++)Is(testkey.Poll(KeysDown.Tab)==ActionKey.None,"held tab");
testkey.Poll(0);
Is(testkey.Poll(KeysDown.Tab|KeysDown.Alt)==ActionKey.None,"alt tab");
Is(testkey.Poll(KeysDown.Tab)==ActionKey.None,"alt released first");
testkey.Poll(0);Is(testkey.Poll(KeysDown.Tab,false)==ActionKey.None,"disable tab");
testkey.Poll(0);Is(testkey.Poll(KeysDown.Ctrl|KeysDown.D)==ActionKey.Price,"ctrl d");
testkey.Poll(0);Is(testkey.Poll(KeysDown.Ctrl|KeysDown.Shift|KeysDown.D)==ActionKey.ClipboardPrice,"manual copy");
testkey.Poll(0);Is(testkey.Poll(KeysDown.Ctrl|KeysDown.Shift|KeysDown.D,true,false)==ActionKey.None,"clipboard off");
testkey.Leave();Is(testkey.Poll(KeysDown.Ctrl|KeysDown.D)==ActionKey.None,"focus");
foreach(var (k,expect) in new[]{(KeysDown.Left,ActionKey.Previous),(KeysDown.Right,ActionKey.Next),(KeysDown.Down,ActionKey.Rescan),(KeysDown.Space,ActionKey.LastGuide)}){
    testkey.Poll(0);Is(testkey.Poll(KeysDown.Ctrl|KeysDown.Shift|k)==expect,"mapping "+expect);
}
Is(GameWindow.Accept("Path of Exile 2","PathOfExile_KG"),"kakao");
Is(GameWindow.Accept("Path of Exile 2","PathOfExileSteam"),"steam");
Is(GameWindow.Accept("패스 오브 엑자일 2","PathOfExile_x64_KG"),"ko");
Is(!GameWindow.Accept("Path of Exile 2 - Chrome","chrome"),"browser");
Is(!GameWindow.Accept("GeForce NOW","GeForceNOW"),"unrelated streaming");
Is(!GameWindow.Accept("email","PathOfExile_KG"),"wrong title");
Is(!Catalog.IsTooltip("personal unrelated data"),"private clipboard");
Is(catalog.DetectZone(["집정관의 등묘"]).Current?.Kr=="집정관의 능묘"&&!catalog.DetectZone(["집정관의 등묘"]).Certain,"uncertain label");
Is(catalog.DetectZone(["강목"]).Current==null,"short unclear");
Console.WriteLine($"OK {runs} checks • {catalog.Items.Length} items / {catalog.Pages.Length} quests / {catalog.Db.Rules.Length} rules");
if(args.Contains("live")){
  foreach(string query in new[]{"엑잘","제왕","신성","슬리버텅 맹신자 활","슬리버텅 룬벼림 맹신자 활","미가공 보조 젬 (3레벨)"}){
    var p=prod(query);var v=await market.Lookup(p);
    Console.WriteLine(query+" => "+v);Is(v?.Updated==true,"online "+query);
  }
}

if(args.Contains("regions")||args.Contains("ocr")||args.Contains("fixture"))OcrTests.Run(catalog,args);

if(args.Contains("render")){
    Console.WriteLine("Korean font "+KoreanFont.Family);
    Directory.CreateDirectory(".build/design");
    foreach(var (file,text) in new[]{("great","엑잘 12개"),("good","엑잘"),("normal","제왕"),("base","전쟁광 활 82렙 3홈"),("unique","슬리버텅 룬벼림 맹신자 활"),("uniquealt","슬리버텅 맹신자 활"),("ask","전쟁광 활"),("miss","슬리버텅")}){
        var hit=catalog.Parse(text);var p=hit.Chosen;var card=p==null?Cards.Missing(hit):Cards.Build(catalog,p,hit.Info,market.Local(p),false,true);
        using var img=Render.Price(card,1.4f);Render.SavePng(img,".build/design/"+file+".png");
    }
    using(var img=Render.Price(Cards.Offers(min,cv,true,"전쟁광 활"),1.4f))Render.SavePng(img,".build/design/compare.png");
    int maxRoute=0,maxTip=0;
    foreach(var g in catalog.Pages){
        using var img=Render.Guide(catalog.SelectPage(g),1.4f);
        maxRoute=Math.Max(maxRoute,Render.Wrap(g.Route,460,13).Count);
        maxTip=Math.Max(maxTip,Render.Wrap(g.Tip,460,13).Count);
        if(g.Kr=="발굴터"&&g.Quest.Contains("대장간"))Render.SavePng(img,".build/design/guide.png");
    }
    Console.WriteLine($"rendered all guides (max route lines {maxRoute}, tip {maxTip})");
    using var icon=new BinaryWriter(File.Create("windows/redline.ico"));
    int[] sizes=[16,24,32,48,64,128,256];int offset=6+16*sizes.Length;
    icon.Write((short)0);icon.Write((short)1);icon.Write((short)sizes.Length);List<byte[]> images=[];
    foreach(var px in sizes){
        using var bitmap=Render.Icon(px);using var data=bitmap.Encode(SKEncodedImageFormat.Png,100);
        var bytes=data.ToArray();images.Add(bytes);
        icon.Write((byte)(px%256));icon.Write((byte)(px%256));icon.Write((short)0);
        icon.Write((short)1);icon.Write((short)32);icon.Write(bytes.Length);icon.Write(offset);offset+=bytes.Length;
    }
    foreach(var bytes in images)icon.Write(bytes);
}

if(args.Contains("trade"))await LiveTrade.Check(catalog,market,args);

if(args.Contains("unit")){SearchTests.Run(catalog);await TradeTests.Run(catalog);PriceTests.Run(catalog,cv,args.Contains("render"));}

if(args.Contains("pipe"))await Pipeline.Run(catalog,market,args.Contains("webquote"),args.Contains("bench"));

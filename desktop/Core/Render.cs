using SkiaSharp;

namespace Redline;

public static class Render {
    public const int Width=508;
    public const int PriceHeight=344;
    public const int GuideHeight=432;
    static SKTypeface regular=>KoreanFont.Normal;
    static SKTypeface bold=>KoreanFont.Bold;
    static SKColor C(string c)=>SKColor.Parse("#"+c);
    const string ink="F4F3EF",ivory="FFE2AC",sub="BDC6D0",quiet="97A5B4",sea="60E1C1",rose="FF7E72",sand="E6BB76";
    public static string Accent(int tier)=>tier switch{3=>ivory,2=>sea,1=>"B9C1C8",_=>"ADCFF6"};
    static SKColor Edge(int tier)=>C(tier==3?rose:tier==2?"3ABDA6":tier==1?"545C67":"698FB3");
    static SKPaint Paint(string col)=>new(){Color=C(col),IsAntialias=true};
    static void Rect(SKCanvas c,float x,float y,float w,float h,string col,float round=0){
        using var a=Paint(col);
        if(round>0)c.DrawRoundRect(SKRect.Create(x,y,w,h),round,round,a);else c.DrawRect(x,y,w,h,a);
    }
    static void Line(SKCanvas c,float left,float y,float right,string col)=>Rect(c,left,y,right-left,1,col);
    static float Text(SKCanvas c,string s,float x,float y,float size,string col,bool strong=false,float max=457,SKTextAlign align=SKTextAlign.Left) {
        using var f=new SKFont(strong?bold:regular,size){Edging=SKFontEdging.Antialias};
        using var p=Paint(col);
        while(f.MeasureText(s)>max&&f.Size>Math.Max(12,size*.73f))f.Size-=.5f;
        if(f.MeasureText(s)>max){
            int lo=0,hi=s.Length;
            while(lo<hi){
                int mid=(lo+hi+1)/2;
                if(f.MeasureText(s[..mid]+"…")<=max)lo=mid;else hi=mid-1;
            }
            if(lo>0&&char.IsHighSurrogate(s[lo-1]))lo--;
            s=s[..lo]+"…";
        }
        c.DrawText(s,x,y,align,f,p);
        return f.MeasureText(s);
    }
    public static List<string> Wrap(string value,float width,float size,bool strong=false) {
        using var f=new SKFont(strong?bold:regular,size);
        List<string> rows=[];string line="";
        foreach(var part in value.Split(' ',StringSplitOptions.RemoveEmptyEntries)){
            string trial=(line==""?"":line+" ")+part;
            if(f.MeasureText(trial)>width&&line!=""){rows.Add(line);line=part;}else line=trial;
            while(f.MeasureText(line)>width&&line.Length>1) {
                int cut=line.Length-1;while(cut>1&&f.MeasureText(line[..cut])>width)cut--;
                rows.Add(line[..cut]);line=line[cut..];
            }
        }
        if(line!="")rows.Add(line);return rows;
    }
    static float Paragraph(SKCanvas c,string s,float x,float y,int limit,float width,float size,float spacing,string col,bool strong=false) {
        var list=Wrap(s,width,size,strong);
        while(list.Count>limit&&size>12){size-=.5f;list=Wrap(s,width,size,strong);}
        int i=0;
        foreach(var row in list.Take(limit)){
            Text(c,row+(++i==limit&&list.Count>limit?"…":""),x,y,size,col,strong,width);y+=spacing;
        }
        return y;
    }
    static void Poly(SKCanvas c,string color,params SKPoint[] pts){
        using var p=Paint(color);using var path=new SKPathBuilder();
        path.MoveTo(pts[0]);
        for(int i=1;i<pts.Length;i++)path.LineTo(pts[i]);path.Close();
        using var built=path.Detach();c.DrawPath(built,p);
    }
    public static void Logo(SKCanvas c,float x,float y,float size,string top="FFA27E",string baseColor="FF574F") {
        c.Save();c.Translate(x,y);c.Scale(size/32f);
        Poly(c,baseColor,new(16,0),new(30,9),new(16,32),new(2,9));
        Poly(c,"191F29",new(16,5),new(24,10),new(16,24),new(8,10));
        Poly(c,top,new(16,9),new(20,12),new(16,19),new(12,12));
        c.Restore();
    }
    public static SKBitmap Icon(int px){
        var img=LocalOcr.Surface(px,px);using var c=new SKCanvas(img);c.Clear(SKColors.Transparent);
        Rect(c,0,0,px,px,"181D26",px*.22f);Logo(c,px*.12f,px*.12f,px*.76f,"FFE5B3");return img;
    }
    static void Gem(SKCanvas c,float x,float y,int tier) {
        using var paint=Paint(Accent(tier));
        if(tier==3) {
            SKPoint[] star=Enumerable.Range(0,10).Select(i=>{double a=i*Math.PI/5-Math.PI/2;float r=i%2==0?10:4.8f;return new SKPoint(x+(float)Math.Cos(a)*r,y+(float)Math.Sin(a)*r);}).ToArray();
            Poly(c,ivory,star);
        }else if(tier==2){
            Poly(c,sea,new(x,y-8),new(x+7,y),new(x,y+8),new(x-7,y));
            Poly(c,"227869",new(x,y-4),new(x+3.5f,y),new(x,y+4),new(x-3.5f,y));
        }else{
            paint.Style=SKPaintStyle.Stroke;paint.StrokeWidth=1.7f;c.DrawCircle(x,y,5,paint);
        }
    }
    static SKCanvas Frame(SKBitmap img,int height,float scale,int tier,string category,string key) {
        var c=new SKCanvas(img);c.Clear(C("121820"));c.Scale(scale);
        using var grad=SKShader.CreateLinearGradient(new(0,0),new(Width,height),
           [C(tier==3?"34202A":tier==2?"12292D":tier==4?"1B2532":"1C232C"),C("121720"),C("0F141B")],null,SKShaderTileMode.Clamp);
        using var fill=new SKPaint{Shader=grad};
        c.DrawRect(0,0,Width,height,fill);
        using var edge=new SKPaint{Color=tier==4?C(sand):Edge(tier),Style=SKPaintStyle.Stroke,StrokeWidth=tier==3?3:1.6f};
        c.DrawRect(1,1,Width-2,height-2,edge);
        Rect(c,1,1,Width-2,tier==3?4:2,tier==3?"F65F56":tier==4?sand:Accent(tier));
        Logo(c,21,14,21,tier==4?ivory:"FFB897");
        Text(c,category,51,30,14,tier==4?sand:sub,true,330);
        Rect(c,Width-99,13,75,23,"2B3440",5);
        Text(c,key,Width-61,29,12.5f,ink,true,71,SKTextAlign.Center);
        Line(c,23,46,Width-23,"36404C");return c;
    }
    public static SKBitmap Price(Card card,float scale=1) {
        var img=LocalOcr.Surface((int)Math.Ceiling(Width*scale),(int)Math.Ceiling(PriceHeight*scale));
        int tier=card.Tier;string ac=Accent(tier);using var c=Frame(img,PriceHeight,scale,tier,card.Category,"Ctrl + D");
        Text(c,card.Title,23,83,26,ink,true);
        Text(c,card.Sub,24,107,15,sub,false,460);
        var tagColor=tier==3?"8A282B":tier==2?"13473F":"2A333F";
        using var f=new SKFont(bold,16);
        Rect(c,23,122,Math.Min(460,f.MeasureText(card.Tag)+53),32,tagColor,6);
        Gem(c,40,138,tier);
        Text(c,card.Tag,57,144,16,ac,true,416);
        Text(c,card.Primary,22,195,tier==3?34:30,tier==1?"C2CCD2":ac,true);
        Text(c,card.Detail,24,221,16,ink,true);
        Paragraph(c,card.Hint,24,247,2,460,15,20,sub);
        Text(c,card.Source,24,290,13,card.Source.Contains("내장")?sand:quiet,false,460);
        Line(c,23,302,Width-23,"313A43");
        Text(c,card.Keys,24,328,13.5f,sub,true,458);
        return img;
    }
    public static SKBitmap Guide(ZoneSelection result,float scale=1) {
        var img=LocalOcr.Surface((int)Math.Ceiling(Width*scale),(int)Math.Ceiling(GuideHeight*scale));
        var g=result.Current;
        using var c=Frame(img,GuideHeight,scale,4,"캠페인 길잡이   /   POE 2   1.0","Tab");
        if(g==null){
            Text(c,result.Note==""?"지도에서 지역 확인 중":result.Note,24,100,24,ivory,true);
            Paragraph(c,"지도 오른쪽 위에 지역 이름이 보일 때 Ctrl + Shift + ↓ 를 누르면 한 번 더 읽어요.",24,146,3,456,17,26,ink);
            Paragraph(c,"Alt + Tab으로 REDLINE을 연 뒤 ‘길잡이’에서 한글 또는 영어로 지역을 찾을 수 있어요.",24,242,3,456,17,26,sub);
            Text(c,"Ctrl + Shift + Space    마지막 안내 다시 열기",24,363,15,sea,true);
        }else {
            string pos=$"{result.Index+1}  /  {result.Pages.Length}";
            Text(c,$"{g.Act}장    {g.Kr}",23,84,26,ivory,true,368);
            Text(c,pos,Width-24,82,16,ink,true,78,SKTextAlign.Right);
            Text(c,g.En,24,108,15,sub,false,280);
            Text(c,result.Note,Width-24,108,13,result.Certain?sea:sand,true,165,SKTextAlign.Right);
            Rect(c,23,125,462,66,"27303A",7);
            Rect(c,23,125,3,66,sand);
            Text(c,g.Quest,38,149,15,sand,true,430);
            Text(c,g.Goal,38,177,19,ink,true,430);
            Paragraph(c,g.Route,24,222,4,460,16.7f,22.5f,ink);
            Line(c,24,306,484,"34414D");
            Text(c,g.Tag,24,331,15,sea,true,455);
            Paragraph(c,g.Tip,24,355,2,460,15.5f,21,sub);
        }
        Line(c,24,391,484,"34414D");
        Text(c,"Ctrl + Shift + ← / →   단계    Ctrl + Shift + ↓   다시 읽기    Tab   닫기",24,416,14,sub,true,459);
        return img;
    }
    public static void SavePng(SKBitmap bm,string path){
        using var data=bm.Encode(SKEncodedImageFormat.Png,100);using var f=File.Create(path);data.SaveTo(f);
    }
}

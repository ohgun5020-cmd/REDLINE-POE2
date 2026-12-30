using SkiaSharp;
using System.Diagnostics;

namespace Redline;

public sealed record Diagnostic(bool Price,bool Guide,long Elapsed){
    public bool Passed=>Price&&Guide;
    public string Report=>$"시세 {(Price?"통과":"확인 필요")}   ·   길잡이 {(Guide?"통과":"확인 필요")}   /   예시 2장에 {Elapsed}ms";
}
public static class Diagnostics {
    // Two generated samples. No desktop, game process, clipboard, or network access.
    public static SKBitmap Sample(bool guide,bool english,string title,string line2,int px=23,string line3="",string line4="") {
        int w=guide?640:1120,h=guide?540:840;
        var img=LocalOcr.Surface(w,h);
        using var c=new SKCanvas(img);c.Clear(new SKColor(27,32,34));
        using var paint=new SKPaint{IsAntialias=true,Color=new SKColor(9,11,14)};
        int mid=guide?w-192:w/2;
        if(!guide)c.DrawRect(mid-230,100,460,270,paint);
        using var face=SKTypeface.FromFamilyName(OperatingSystem.IsWindows()?"Malgun Gothic":"Apple SD Gothic Neo",SKFontStyle.Normal);
        using var font=new SKFont(face,px);
        paint.Color=SKColor.Parse(guide?"#ead19a":"#ded4b4");
        c.DrawText(title,mid,guide?48:145,SKTextAlign.Center,font,paint);
        font.Size=px*.86f;
        paint.Color=new SKColor(202,207,212);
        c.DrawText(line2,mid,guide?84:185,SKTextAlign.Center,font,paint);
        if(line3!="")c.DrawText(line3,mid,guide?130:226,SKTextAlign.Center,font,paint);
        if(line4!="")c.DrawText(line4,mid,guide?165:256,SKTextAlign.Center,font,paint);
        return img;
    }
    public static Diagnostic Run(Catalog book,LocalOcr ocr,bool en) {
        var watch=Stopwatch.StartNew();
        using var v=Sample(false,en,en?"Exalted Orb":"엑잘티드 오브",en?"Stack Size: 12/20":"중첩 개수: 12/20");
        using var g=Sample(true,en,en?"The Excavation":"발굴터",en?"Monster Level 56":"몬스터 레벨 56",23,en?"Witness the Hooded One":"두건 쓴 자와 대화");
        var hit=book.DetectItem(ocr.Read(v,false,en,550,340),550,340);
        var zone=book.DetectZone(ocr.Read(g,true,en,0,0).Select(l=>l.Text));
        return new(hit.Chosen?.En=="Exalted Orb"&&hit.Info.Count==12,zone.Current?.Kr=="발굴터"&&zone.Index==1,watch.ElapsedMilliseconds);
    }
}

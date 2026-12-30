using SkiaSharp;

namespace Redline;

// One verified family for the overlay, recognition samples, and Windows controls.
public static class KoreanFont {
    const string Probe="REDLINE 엑잘티드 오브 발굴터 시세 퀘스트 한글";
    static readonly Lazy<(SKTypeface Normal,SKTypeface Bold)> Faces=new(Resolve);
    public static SKTypeface Normal=>Faces.Value.Normal;
    public static SKTypeface Bold=>Faces.Value.Bold;
    public static string Family=>Normal.FamilyName;
    static bool Supports(SKTypeface? face) {
        if(face==null)return false;
        using var check=new SKFont(face,18);
        return check.ContainsGlyphs(Probe)&&check.MeasureText("한글")>0;
    }
    static (SKTypeface,SKTypeface) Resolve() {
        var manager=SKFontManager.Default;
        string[] names=["Malgun Gothic","맑은 고딕","Noto Sans CJK KR","Noto Sans KR","Apple SD Gothic Neo","NanumGothic","Gulim","Arial Unicode MS"];
        foreach(var name in names.Concat(manager.FontFamilies).Distinct(StringComparer.OrdinalIgnoreCase)){
            var normal=manager.MatchFamily(name,SKFontStyle.Normal);
            if(!Supports(normal)){normal?.Dispose();continue;}
            var bold=manager.MatchFamily(name,SKFontStyle.Bold);
            if(!Supports(bold)){bold?.Dispose();bold=normal;}
            return (normal!,bold!);
        }
        throw new InvalidOperationException("한글을 표시할 글꼴이 없어요. 맑은 고딕 또는 Noto Sans CJK KR을 확인하세요.");
    }
}

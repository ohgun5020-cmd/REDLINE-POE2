namespace Redline;

/// <summary>All values are positive and in one unit. Equal prices are distinct listings.</summary>
public sealed record PriceSample(int Count, decimal? First, decimal? Second, decimal? Third,
                                 decimal? Median, int Invalid=0, int Unknown=0) {
    public bool LargeGap=>First is decimal first && Second is decimal second && first<=second/3m;
    public bool Sparse=>Count is 1 or 2;
    public bool Hold=>Count==0||LargeGap||Sparse||Unknown>0||Invalid>0;
    public string Warning=>string.Join("  ·  ",new string?[]{
        LargeGap?"가격 편차 주의 · 2위가 3배 이상":null,
        Sparse?"표본 부족":null,Unknown>0?$"환율 미확인 {Unknown}건":null,Invalid>0?$"잘못된 가격 {Invalid}건":null
    }.OfType<string>());
    public string Detail(string? unit=null) {
        string Print(decimal? n)=>n is not decimal v?"—":unit==null?Catalog.Ex(v):Catalog.Number(v)+" "+unit;
        return $"2위 {Print(Second)}   /   3위 {Print(Third)}   /   중앙값 {Print(Median)}";
    }
    public static PriceSample From(IEnumerable<decimal> values,int invalid=0,int unknown=0) {
        var sorted=values.Where(v=>v>0).Order().ToArray();
        int n=sorted.Length;
        decimal? Pick(int i)=>i<n?sorted[i]:null;
        decimal? mid=n==0?null:n%2==1?sorted[n/2]:sorted[n/2-1]+(sorted[n/2]-sorted[n/2-1])/2m;
        return new(n,Pick(0),Pick(1),Pick(2),mid,invalid,unknown);
    }
}

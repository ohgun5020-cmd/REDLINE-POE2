namespace Redline;

public sealed record TradeView(TradeSpec Spec,Card Card,PricedPage? Listings=null,PricedPage? Comparison=null) {
    public string Url=>Listings?.Page.Web??Spec.Url();
    public bool Current=>Listings?.Page.IsCurrent(DateTimeOffset.UtcNow)==true;
}

public interface IPriceLookup {
    Task<TradeView> Read(TradeSpec spec,ItemInfo info,bool updateRates,CancellationToken token);
}

// One lookup per item or chosen scope. Rates and search are independent so a slow
// exchange quote cannot postpone the initial request to the trade service.
public sealed class PriceCheck(Catalog catalog,TradeClient trade,Market market):IPriceLookup {
    public async Task<TradeView> Read(TradeSpec spec,ItemInfo info,bool updateRates,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        Quote? fallback=spec.Unique&&spec.Corrupt==spec.Item.Corrupt&&!spec.Mirrored?market.Local(spec.Item):null;
        using var work=CancellationTokenSource.CreateLinkedTokenSource(token);
        var ratesJob=market.Rates(updateRates,work.Token);
        try {
            var page=await trade.Find(spec,token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var rates=await ratesJob.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var result=PricedPage.Price(page,rates);
            var otherPage=trade.Recent(spec with {Scope=spec.Scope.Other()});
            var other=otherPage!=null?PricedPage.Price(otherPage,rates):null;
            var card=TradeCards.Result(catalog,info,result,other,fallback);
            return new(spec,card,result,other);
        }catch(TradeProblem problem){
            token.ThrowIfCancellationRequested();
            return new(spec,TradeCards.Unavailable(catalog,spec,info,fallback,problem.Readable));
        }finally{
            work.Cancel();
            if(!ratesJob.IsCompletedSuccessfully){
                try{await ratesJob.ConfigureAwait(false);}catch(Exception){/* A trade error already has its own message. */}
            }
        }
    }
}

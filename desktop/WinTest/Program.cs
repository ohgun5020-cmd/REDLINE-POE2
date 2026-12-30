using System.Diagnostics;

namespace Redline;

internal sealed partial class MainWindow {
    static void Check(bool test, string label) {
        if(!test) throw new InvalidOperationException(label);
    }
    void LayoutCheck(int w,int h,int scale) {
        Check(Width<=w && Height<=h, $"window {w}x{h} at {scale}");
        var labels=Controls.OfType<Label>().Where(l=>l.Text=="REDLINE"||l.Text.StartsWith("v1."));
        foreach(var logo in labels) {
            var size=TextRenderer.MeasureText(logo.Text,logo.Font,Size.Empty,MeasureFlags);
            Check(size.Width<=logo.Width && size.Height<=logo.Height,"Brand clipping "+logo.Text);
        }
        foreach(var root in panels.Cast<Control>().Append(this)) {
            foreach(var b in root.Controls.OfType<Button>()) {
                var size=TextRenderer.MeasureText(b.Text,b.Font,Size.Empty,MeasureFlags);
                Check(size.Width<=b.Width && size.Height<=b.Height,$"Button clipping at {w} {scale} {b.Text} {size} {b.Size}");
                Check(b.Left>=0 && b.Right<=root.ClientSize.Width+1 && b.Bottom<=root.ClientSize.Height+1,"Button bounds "+b.Text);
            }
        }
        foreach(var (a,b) in tabs.SelectMany(a=>tabs.Where(b=>b!=a).Select(b=>(a,b))))
            Check(!a.Bounds.IntersectsWith(b.Bounds),"Overlapping tabs");
    }
    sealed class DelayedLookup : IPriceLookup {
        public readonly List<(TradeSpec Spec,CancellationToken Token,TaskCompletionSource<TradeView> Job)> Pending=[];
        public Task<TradeView> Read(TradeSpec spec,ItemInfo info,bool updateRates,CancellationToken token){
            // Deliberately ignore cancellation to exercise the UI's stale-response guard.
            var job=new TaskCompletionSource<TradeView>();
            Pending.Add((spec,token,job));
            return job.Task;
        }
    }
    void ReversedResponses(DelayedLookup service){
        shortcutsOn.Checked=false;online.Checked=false;tradeOn.Checked=true;
        foreach(string name in new[]{"전쟁광 활 82렙 3홈","슬리버텅 맹신자 활","슬리버텅 룬벼림 맹신자 활"})
            FillExample(name);
        var q=service.Pending;
        Check(q.Count==3 && q[0].Token.IsCancellationRequested&&q[1].Token.IsCancellationRequested,"older tasks cancelled");
        var expected=new TradeView(q[2].Spec,Cards.Help("C","fixture","current"));
        q[2].Job.SetResult(expected);
        Application.DoEvents();
        Check(live==expected && !waiting,"latest result accepted");
        q[0].Job.SetResult(new(q[0].Spec,Cards.Help("A","fixture","stale")));
        q[1].Job.SetException(new HttpRequestException("late B"));
        Application.DoEvents();
        Check(live==expected && product?.Base=="Runeforged Zealot Bow","A or B replaced C");
        Console.WriteLine("WinForms C response, A late success, B late failure OK");
    }
    void Simulate() {
        // No foreground game, network request, hooks, clipboard or synthetic key presses.
        shortcutsOn.Checked=false; online.Checked=false; tradeOn.Checked=false;
        conversion=market.Rates(false, CancellationToken.None).GetAwaiter().GetResult();
        FillExample("전쟁광 활 82렙 3홈"); SetComparisonItem();
        Check(product?.En=="Warmonger Bow" && level.Text=="82" && sockets.Text=="3","item preset");
        instant.Text="15엑잘\r\n10엑잘\r\n12엑잘";
        direct.Text="1엑잘";
        var comparison=conversion.Compare(instant.Text,direct.Text);
        Check(comparison.Instant?.Price==10 && comparison.Both?.Price==1 && comparison.BothSample.Hold,"offers");
        scope=Scope.All;
        FillExample("슬리버텅");
        Check(scope==Scope.Instant,"reset trade scope on item change");
        Check(instant.Text=="" && direct.Text=="" && product==null && itemList.Items.Count==2,"changed item");
        itemList.SelectedIndex=0;
        instant.Text="0.99엑잘";
        itemList.SelectedIndex=1;
        Check(instant.Text.Length==0 && product?.Kind=="unique","changed base");
        FillExample("3홈 전쟁광활"); SetComparisonItem();
        Check(level.Text==""&&sockets.Text=="3","no implicit ilvl");
        instant.Text="1엑잘";level.Text="81";
        Check(instant.Text.Length==0,"changed level");
        FillExample("전쟁광 활 82렙 7홈");
        Check(product==null,"invalid sockets");
        zone.Text="발굴터";
        Check(zoneList.Items.Count>=2,"campaign");
        zoneList.SelectedIndex=0;
        var before=guide.Current;
        TurnGuide(1,false);
        Check(guide.Current!=null && before!=guide.Current,"next step");
        TurnGuide(-1,false);
        Check(guide.Current==before,"previous step");
        FillExample("전쟁광 활 82렙 3홈");
        SetComparisonItem();
        var proc=Process.GetCurrentProcess();
        for(int j=0;j<5;j++){instant.Text=$"{j+1}엑잘";RefreshComparison();}
        long initial=GC.GetTotalMemory(true);
        proc.Refresh();
        long rss=proc.WorkingSet64;
        var cpu=proc.TotalProcessorTime;
        long peak=rss;
        var timer=Stopwatch.StartNew();
        for(int n=0;n<100;n++){
            instant.Text=$"{n+1}엑잘\r\n12엑잘\r\n15엑잘";
            showDirect=n%2==0;
            RefreshComparison();
            proc.Refresh();
            peak=Math.Max(peak,proc.WorkingSet64);
        }
        timer.Stop();
        long final=GC.GetTotalMemory(true);
        proc.Refresh();
        Console.WriteLine($"WinForms 100 local edits and redraws {timer.Elapsed.TotalMilliseconds:F0}ms CPU {(proc.TotalProcessorTime-cpu).TotalMilliseconds:F0}ms managed {initial} -> {final} B, RSS {rss} -> {proc.WorkingSet64} B peak {peak} B");
        Check(final-initial<24*1024*1024,"unexpected retained managed allocations");
    }
    [STAThread] public static int Main(string[] args) {
        ApplicationConfiguration.Initialize();
        try {
            foreach(var (w,h) in new[]{(1280,720),(1366,768),(1920,1080),(2560,1440)})
            foreach(int scale in new[]{100,125,150,175,200}) {
                int area=h-(int)Math.Ceiling(44*scale/100.0);
                var lookup=new DelayedLookup();
                using var window=new MainWindow(new(0,0,w,area),96*scale/100,lookup);
                try {
                    window.LayoutCheck(w,area,scale);
                    if(w==1366 && scale==100)window.Simulate();
                    if(w==1920 && scale==125)window.ReversedResponses(lookup);
                } finally {window.Shutdown();}
            }
            Console.WriteLine("WinForms 20 simulated display settings and offline UI changes OK");
            if(args.Length==1)PackageTest.TestZip(args[0]);
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

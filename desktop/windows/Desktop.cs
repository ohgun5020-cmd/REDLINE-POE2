using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace Redline;
internal readonly record struct GameView(nint Window,Rectangle Bounds,Point Cursor);
internal static class Desktop {
    [StructLayout(LayoutKind.Sequential)]struct Box{public int L,T,R,B;}
    [DllImport("user32.dll")]internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool IsIconic(nint h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(nint h,StringBuilder title,int len);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(nint h,out uint pid);
    [DllImport("user32.dll")]static extern bool GetClientRect(nint h,out Box b);
    [DllImport("user32.dll")]static extern bool ClientToScreen(nint h,ref Point p);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    static nint previous;static long checkedAt;static bool allowed;
    internal static nint ActiveGame(){
        nint h=GetForegroundWindow();
        if(h==0||IsIconic(h)){previous=0;allowed=false;return 0;}
        if(previous!=h||Environment.TickCount64-checkedAt>650) {
            allowed=false;previous=h;checkedAt=Environment.TickCount64;
            GetWindowThreadProcessId(h,out uint pid);
            if(pid==Environment.ProcessId||pid==0)return 0;
            var b=new StringBuilder(257);GetWindowText(h,b,b.Capacity);
            if(b.Length==0||!GameWindow.PossibleTitle(b.ToString()))return 0;
            try{
                using var proc=Process.GetProcessById((int)pid);
                allowed=GameWindow.Accept(b.ToString(),proc.ProcessName);
            }catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or NotSupportedException){allowed=false;}
        }
        return allowed?h:0;
    }
    internal static KeysDown ReadShortcuts() {
        KeysDown held=0;
        void Check(Keys k,KeysDown bit){if((GetAsyncKeyState((int)k)&0x8000)!=0)held|=bit;}
        Check(Keys.ControlKey,KeysDown.Ctrl);Check(Keys.ShiftKey,KeysDown.Shift);Check(Keys.Menu,KeysDown.Alt);
        Check(Keys.LWin,KeysDown.Win);Check(Keys.RWin,KeysDown.Win);
        Check(Keys.Tab,KeysDown.Tab);Check(Keys.D,KeysDown.D);Check(Keys.Escape,KeysDown.Esc);
        Check(Keys.Left,KeysDown.Left);Check(Keys.Right,KeysDown.Right);Check(Keys.Down,KeysDown.Down);Check(Keys.Space,KeysDown.Space);
        return held;
    }
    internal static GameView? View(nint h){
        if(h==0||ActiveGame()!=h||!GetClientRect(h,out Box b))return null;
        var point=new Point();if(!ClientToScreen(h,ref point))return null;
        var full=new Rectangle(point.X,point.Y,b.R-b.L,b.B-b.T);
        var screen=Screen.FromHandle(h).Bounds;
        var rect=Rectangle.Intersect(full,screen);
        if(rect.Width<580||rect.Height<365)return null;
        return new GameView(h,rect,Cursor.Position);
    }
    internal static Rectangle Region(GameView v,bool guide) {
        var a=v.Bounds;
        if(guide){
            int width=Math.Min(a.Width,Math.Max(410,(int)(a.Height*.65)));
            return new(a.Right-width,a.Top,width,(int)(a.Height*.65));
        }
        var (left,right)=GameWindow.ItemBounds(a.Width,a.Height,v.Cursor.X-a.Left);
        return new Rectangle(a.Left+left,a.Y,right-left,a.Height);
    }
    internal static SKBitmap CaptureOnce(GameView v,Rectangle region) {
        if(region.Width<=0||region.Height<=0||region.Width>10000||region.Height>5400||ActiveGame()!=v.Window)throw new OperationCanceledException();
        var bitmap=new SKBitmap(new SKImageInfo(region.Width,region.Height,SKColorType.Bgra8888,SKAlphaType.Opaque));
        try {
            using(var desktop=new Bitmap(bitmap.Width,bitmap.Height,bitmap.RowBytes,PixelFormat.Format32bppRgb,bitmap.GetPixels()))
            using(var g=Graphics.FromImage(desktop)){
                g.CopyFromScreen(region.Location,Point.Empty,region.Size,CopyPixelOperation.SourceCopy);
                g.Flush();
            }
            if(GetForegroundWindow()!=v.Window)throw new OperationCanceledException();
            bitmap.NotifyPixelsChanged();return bitmap;
        }catch{bitmap.Dispose();throw;}
    }
    internal static void OpenLink(string link) {
        if(!Uri.TryCreate(link,UriKind.Absolute,out var u)||u.Scheme!="https"||u.Host is not ("poe2.kakaogames.com" or "poe.ninja"))return;
        try {Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});}
        catch{MessageBox.Show("기본 브라우저를 열 수 없어요. 카카오 POE 2 거래소에서 아이템을 직접 찾아 주세요.","REDLINE");}
    }
}

internal sealed class PictureSurface:Control {
    SKBitmap? image;
    public PictureSurface(){DoubleBuffered=true;BackColor=Color.FromArgb(18,23,30);TabStop=false;}
    public void Change(SKBitmap next){
        var old=image;image=next;old?.Dispose();Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        if(image==null)return;
        using var copy=new Bitmap(image.Width,image.Height,image.RowBytes,PixelFormat.Format32bppPArgb,image.GetPixels());
        if(Width==image.Width&&Height==image.Height)e.Graphics.DrawImageUnscaled(copy,0,0);
        else e.Graphics.DrawImage(copy,ClientRectangle);
    }
    protected override void Dispose(bool disposing){if(disposing){image?.Dispose();image=null;}base.Dispose(disposing);}
}
internal sealed class Floating:Form {
    readonly PictureSurface picture=new(){Dock=DockStyle.Fill};
    public Floating() {
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;ShowInTaskbar=false;
        TopMost=true;AutoScaleMode=AutoScaleMode.None;Opacity=.987;ControlBox=false;Text="REDLINE 안내";
        Controls.Add(picture);
    }
    protected override bool ShowWithoutActivation=>true;
    protected override CreateParams CreateParams{get{var param=base.CreateParams;param.ExStyle|=0x08000000|0x80|0x20;return param;}}
    protected override void WndProc(ref Message m) {
        if(m.Msg==0x84){m.Result=(nint)(-1);return;}
        if(m.Msg==0x21){m.Result=(nint)3;return;}
        base.WndProc(ref m);
    }
    public void DrawCard(GameView view,bool guide,Func<float,SKBitmap> draw,float userScale) {
        if(Desktop.GetForegroundWindow()!=view.Window)return;
        var b=view.Bounds;
        float scale=Math.Min(Math.Min((b.Width-32f)/Render.Width,(b.Height-35f)/(guide?Render.GuideHeight:Render.PriceHeight)),
            Math.Clamp(b.Height/1020f,.84f,1.85f)*userScale);
        var next=draw(scale);
        int gap=Math.Max(10,(int)(20*scale));
        bool left=guide||view.Cursor.X>b.Left+b.Width/2;
        int x=left?b.Left+gap:b.Right-next.Width-gap;
        int y=guide?b.Top+(int)(b.Height*.094):view.Cursor.Y-next.Height/2;
        y=Math.Clamp(y,b.Top+8,Math.Max(b.Top+8,b.Bottom-next.Height-8));
        Bounds=new Rectangle(x,y,next.Width,next.Height);
        picture.Change(next);if(!Visible)Show();
        picture.Update();
    }
}

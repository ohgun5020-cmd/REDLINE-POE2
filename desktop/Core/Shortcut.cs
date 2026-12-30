namespace Redline;

[Flags]
public enum KeysDown { None=0,Ctrl=1,Shift=2,Alt=4,Tab=8,D=16,Esc=32,Left=64,Right=128,Down=256,Space=512,Win=1024 }
public enum ActionKey { None,Price,ClipboardPrice,Tab,Hide,Previous,Next,Rescan,LastGuide }
public sealed class Shortcuts {
    KeysDown before;
    bool focus;
    public void Leave(){focus=false;before=KeysDown.None;}
    public ActionKey Poll(KeysDown keys,bool useTab=true,bool clipboard=true) {
        var edge=keys&~before;before=keys;
        if(!focus){focus=true;return ActionKey.None;}
        if((keys&(KeysDown.Alt|KeysDown.Win))!=0)return ActionKey.None;
        bool ctrl=keys.HasFlag(KeysDown.Ctrl),shift=keys.HasFlag(KeysDown.Shift);
        if(edge.HasFlag(KeysDown.Esc))return ActionKey.Hide;
        if(ctrl&&edge.HasFlag(KeysDown.D)){
            if(shift)return clipboard?ActionKey.ClipboardPrice:ActionKey.None;
            return ActionKey.Price;
        }
        if(!ctrl&&!shift&&useTab&&edge.HasFlag(KeysDown.Tab))return ActionKey.Tab;
        if(ctrl&&shift){
            if(edge.HasFlag(KeysDown.Space))return ActionKey.LastGuide;
            if(edge.HasFlag(KeysDown.Left))return ActionKey.Previous;
            if(edge.HasFlag(KeysDown.Right))return ActionKey.Next;
            if(edge.HasFlag(KeysDown.Down))return ActionKey.Rescan;
        }
        return ActionKey.None;
    }
}
public static class GameWindow {
    // When the pointer sits near an edge, keep enough width for the entire
    // tooltip on its opposite side, staying entirely inside the game.
    public static (int start,int end) ItemBounds(int width,int height,int cursorX) {
        int span=Math.Min(width,2*Math.Max(490,(int)(height*.70)));
        int left=Math.Clamp(cursorX-span/2,0,width-span);
        return(left,left+span);
    }
    public static bool PossibleTitle(string title){
        var t=Catalog.Fold(title);
        return t.StartsWith("pathofexile",StringComparison.Ordinal)||t.StartsWith("패스오브엑자일",StringComparison.Ordinal)
            ||t.Contains("pathofexile2")||t.Contains("패스오브엑자일2");
    }
    public static bool Accept(string title,string process) {
        string t=Catalog.Fold(title), p=Catalog.Fold(process);
        bool title2=t.Contains("pathofexile2")||t.Contains("패스오브엑자일2")||t.Contains("패스오브엑자일ii");
        bool client=p.StartsWith("pathofexile",StringComparison.Ordinal)||p is "poe2" or "poe2kg";
        if(client&&(title2||t is "pathofexile" or "패스오브엑자일"||t.StartsWith("pathofexilekg")))return true;
        return title2&&p is "geforcenow" or "geforcenowcontainer" or "geforcenowstreamer";
    }
}

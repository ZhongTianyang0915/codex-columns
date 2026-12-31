using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Window slots are stable across close/reopen. Slot zero keeps the original paths.
internal static class FramePolicy
{
    internal const int Limit=8;
    internal static int Next(IEnumerable<int> taken)
    {
        var used=new HashSet<int>(taken);
        for(int i=0;i<Limit;i++)if(!used.Contains(i))return i;
        return -1;
    }
    internal static string PathFor(string file,int index)
    {
        return index==0 ? file : Path.GetFileNameWithoutExtension(file)+"-"+(index+1)+Path.GetExtension(file);
    }
    internal static string Monitor(string[] all,string[] used,string saved,string fallback)
    {
        if(all.Contains(saved))return saved;
        return all.FirstOrDefault(n=>!used.Contains(n)) ?? (all.Contains(fallback)?fallback:all.First());
    }
    internal static int Tag(int index,int slot){return index*3+slot+1;}
    internal static bool Match(int tag,int index,int slot,bool unassigned)
    {
        return tag==0 ? unassigned : tag==Tag(index,slot);
    }
    internal static long Fresh(long[] current,long[] before)
    {
        var diff=current.Except(before).Take(2).ToArray();
        return diff.Length==1 ? diff[0] : 0;
    }
    internal const int OpenTimeout=30000;
    internal static bool OpenExpired(long elapsed){return elapsed>=OpenTimeout;}
    internal static bool AllowUnmarked(bool onlyGroup,bool firstAvailable,bool anyAttached)
    {
        return onlyGroup || (firstAvailable && !anyAttached);
    }
    internal static bool SourceAvailable(bool attached,bool visible,bool minimizedOwner,int tag)
    {
        return attached ? visible || minimizedOwner : visible && tag>0;
    }
    internal static int StartupPaneCount(int configured,int saved,out int restoreTitles)
    {
        int count=configured>=1&&configured<=3 ? configured : saved>0 ? saved : 3;
        restoreTitles=Math.Min(count,saved);
        return count;
    }
}

#if !POLICY_TEST
partial class Columns
{
    internal int WindowIndex;
    static readonly List<Columns> Groups=new List<Columns>();
    static readonly List<Workspace> SavedWorkspaces=new List<Workspace>();
    Action<int> setLocale;
    Action reloadSpaces;
    static void RefreshSpaces(){
        foreach(var group in Groups.ToArray())
            if(!group.closing && group.reloadSpaces!=null)group.reloadSpaces();
    }
    public override string Text {
        get{return base.Text;}
        set{
            string name="Codex Columns";
            if(WindowIndex>0 && value!=null && value.StartsWith(name,StringComparison.Ordinal) && !value.StartsWith(name+" #",StringComparison.Ordinal))
                value=name+" #"+(WindowIndex+1)+value.Substring(name.Length);
            base.Text=value;
        }
    }

    // A window property disappears with the HWND. It contains only a small slot
    // number, never a chat title. This also protects panes released by closing
    // one frame from being taken by an unrelated frame during recovery.
    const string PaneSlotProperty="CodexColumns.FrameSlot.v1";
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr hwnd,string name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr hwnd,string name,IntPtr value);
    static int Mark(IntPtr h){return unchecked((int)GetProp(h,PaneSlotProperty).ToInt64());}
    void MarkPane(IntPtr h,int index){
        if(Attached(h))SetProp(h,PaneSlotProperty,new IntPtr(FramePolicy.Tag(WindowIndex,index)));
    }
    bool ReservePane(IntPtr h,int index){
        if(h==IntPtr.Zero||GetParent(h)!=IntPtr.Zero)return false;
        int tag=Mark(h),wanted=FramePolicy.Tag(WindowIndex,index);
        if(tag!=wanted && (tag!=0 || !SetProp(h,PaneSlotProperty,new IntPtr(wanted))))return false;
        pendingWindow[index]=h;
        return true;
    }
    bool OtherOpening(){
        return Groups.Any(g=>g!=this&&!g.closing&&g.opening>=0);
    }
    bool FirstAvailable(){
        return Groups.Where(g=>!g.closing&&g.CanReadAccount()&&g.Visible&&g.WindowState!=FormWindowState.Minimized)
            .OrderBy(g=>g.WindowIndex).FirstOrDefault()==this;
    }
    bool MayTake(IntPtr h,int index){
        var tag=Mark(h);
        if(tag!=0){
            int slot=(tag-1)%3;
            return slot>=0 && FramePolicy.Match(tag,WindowIndex,index<0?slot:index,false) &&
                (index>=0 || (needsResume[slot] && menus[slot]!=null && menus[slot].Visible&&!Attached(views[slot])));
        }
        // An active request must identify and reserve its window before attachment.
        return opening<0&&!OtherOpening()&&FramePolicy.AllowUnmarked(
            Groups.Count(g=>!g.closing)==1,FirstAvailable(),Groups.Any(g=>!g.closing&&g.views.Any(g.Attached)));
    }
    int openingPid;
    IntPtr FreshCandidate(int pid){
        if(!invoked||openingPid!=pid||priorWindows==null||OtherOpening())return IntPtr.Zero;
        var handles=AppWindows(pid).Where(x=>GetParent(x)==IntPtr.Zero&&Mark(x)==0&&IsWindowVisible(x)&&Valid(x))
            .Select(x=>x.ToInt64()).ToArray();
        return new IntPtr(FramePolicy.Fresh(handles,priorWindows.Select(x=>x.ToInt64()).ToArray()));
    }
    IntPtr WindowSource(){
        if(closing||signedOut||!CanReadAccount()||OtherOpening())return IntPtr.Zero;
        // Borrow only the File > New Window command. The source pane stays owned.
        foreach(var group in Groups.OrderBy(g=>g.WindowState==FormWindowState.Minimized).ThenByDescending(g=>g==this)){
            if(group.closing||group.signedOut||!group.CanReadAccount()||!group.Enabled)continue;
            bool minimized=group.WindowState==FormWindowState.Minimized;
            for(int i=0;i<3;i++){
                var h=group.views[i];
                if(h==IntPtr.Zero||group.menus[i]==null||group.menus[i].Busy||!group.menus[i].Enabled||
                   group.menus[i].DroppedDown||!group.Attached(h)||
                   !FramePolicy.SourceAvailable(true,IsWindowVisible(h),minimized,0))continue;
                if(replacementPid!=0&&OwnerPid(h)!=replacementPid)continue;
                if(group!=this&&!SameDesktop(desktopPath,group.desktopPath))continue;
                return h;
            }
        }
        // A closed frame can leave healthy Codex windows reserved for its slots.
        // They can issue the command without changing their pane ownership.
        foreach(var h in AppWindows(replacementPid)){
            int tag=Mark(h);
            if(GetParent(h)==IntPtr.Zero&&FramePolicy.SourceAvailable(false,IsWindowVisible(h),false,tag)&&
               !Groups.Any(g=>!g.closing&&g.WindowIndex==(tag-1)/3)&&Valid(h)&&
               SameDesktop(desktopPath,ProcessPath(OwnerPid(h))))return h;
        }
        return IntPtr.Zero;
    }
    void OpenGroup(){
        if(closing || !Enabled)return;
        int slot=FramePolicy.Next(Groups.Select(g=>g.WindowIndex));
        if(slot<0){
            Text=L("Codex Columns   |   Eight windows are open","Codex Columns   |   已打开八个窗口","Codex Columns   |   已開啟八個視窗");return;
        }
        if(signedOut||!CanReadAccount()||String.IsNullOrEmpty(desktopPath)||!views.Any(Attached)){
            Text=L("Codex Columns   |   Wait for a connected pane","Codex Columns   |   请等待分栏连接","Codex Columns   |   請等候分欄連線");return;
        }
        CreateWindow(slot,this,false);
    }
    void PreparePlacement(Columns source){
        string path=FramePolicy.PathFor("monitor.txt",WindowIndex);
        string saved=null;
        try{if(File.Exists(path))saved=File.ReadAllText(path).Trim();}catch(IOException){}catch(UnauthorizedAccessException){}
        var screens=Screen.AllScreens;
        string fallback=source==null?Screen.PrimaryScreen.DeviceName:Screen.FromControl(source).DeviceName;
        var occupied=Groups.Where(g=>!g.closing).Select(g=>Screen.FromControl(g).DeviceName).ToArray();
        if(source==null && !screens.Any(s=>s.DeviceName==saved))saved=fallback;
        var selected=FramePolicy.Monitor(screens.Select(s=>s.DeviceName).ToArray(),occupied,saved,fallback);
        var bounds=screens.First(s=>s.DeviceName==selected).WorkingArea;
        StartPosition=FormStartPosition.Manual;
        Bounds=new Rectangle(bounds.Left+bounds.Width/10,bounds.Top+bounds.Height/10,
            Math.Max(320,bounds.Width*8/10),Math.Max(200,bounds.Height*8/10));
        WindowState=FormWindowState.Maximized;
        FormClosing+=delegate{
            if(!IsHandleCreated)return;
            var screen=WindowState==FormWindowState.Minimized?Screen.FromRectangle(RestoreBounds):Screen.FromHandle(Handle);
            try{File.WriteAllText(path,screen.DeviceName);}catch(IOException){}catch(UnauthorizedAccessException){}
        };
    }
}
#endif

using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;
using Action=System.Action;
using Control=System.Windows.Forms.Control;

// All UI Automation work runs off the WinForms thread. Never open the sidebar
// just to poll it. The web document has the title even when the sidebar is hidden.
sealed class ChatReader {
 static Condition Names(params string[] names){
   return new OrCondition(names.Select(n=>(Condition)new PropertyCondition(AutomationElement.NameProperty,n)).ToArray());
 }
 static readonly string[] Show={"Show sidebar","显示侧边栏","顯示側邊欄","打开侧边栏","開啟側邊欄"};
 static readonly string[] Hide={"Hide sidebar","隐藏侧边栏","隱藏側邊欄","折叠侧边栏","收起側邊欄"};
 static readonly Condition DocumentFilter=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
   new PropertyCondition(AutomationElement.AutomationIdProperty,"RootWebArea"));
 static readonly Condition SidebarFilter=Names(Show.Concat(Hide).ToArray());
 static readonly Condition HistoryFilter=Names("Chat history","聊天历史记录","聊天记录","對話記錄","聊天記錄","对话历史记录");
 static readonly Condition ToolbarFilter=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolBar),
   Names("Chat toolbar","聊天工具栏","對話工具列","聊天工具列"));
 static readonly Condition RowFilter=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group),
   new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty,true));
 AutomationElement document,toggle;
 long nextRead;
 string previous,verifiedTitle;
 public string Title;
 public string[] History;
 public bool IsChat {get{return IsTitle(Title)&&Title==verifiedTitle;}}
 public static bool IsTitle(string s){
   return !String.IsNullOrWhiteSpace(s)&&s.IndexOfAny(new[]{'\r','\n'})<0&&s!="ChatGPT"&&s!="Codex"&&!new[]{"New chat","新聊天","新对话","新對話","新增聊天","新增對話","暂无聊天","沒有對話"}.Contains(s)
     &&s!="Drop chats, pages, or projects here"&&!s.EndsWith("No chats")
     &&!System.Text.RegularExpressions.Regex.IsMatch(s,@"^(.+?)\1\d+[smhdwy](?:Next run:.*)?$");
 }
 static string RowTitle(string s){
   return System.Text.RegularExpressions.Regex.Replace(s??"","^(Unread|未读|未讀)","");
 }
 static AutomationElement Document(IntPtr h){
   return AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,DocumentFilter);
 }
 public static bool OpenWindow(IntPtr source,Func<bool> stillNeeded){
   ExpandCollapsePattern menu=null;
   try{
     var root=AutomationElement.FromHandle(source);
     var file=root.FindFirst(TreeScope.Descendants,new AndCondition(
       new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem),
       Names("File","文件","檔案","文件(&F)","檔案(&F)")));
     if(file==null||!stillNeeded())return false;
     menu=(ExpandCollapsePattern)file.GetCurrentPattern(ExpandCollapsePattern.Pattern);
     menu.Expand();
     for(int i=0;i<24&&stillNeeded();i++){
       System.Threading.Thread.Sleep(125);
       var item=root.FindFirst(TreeScope.Descendants,Names("New Window","新建窗口","新窗口","新視窗","新增視窗"));
       object action;
       if(item==null||!item.TryGetCurrentPattern(InvokePattern.Pattern,out action))continue;
       if(!stillNeeded())break;
       ((InvokePattern)action).Invoke();
       menu=null;
       return true;
     }
   }catch(Exception){}
   finally{if(menu!=null)try{menu.Collapse();}catch(Exception){}}
   return false;
 }
 static AutomationElement Toggle(AutomationElement d,string name){
   return d.FindFirst(TreeScope.Descendants,new AndCondition(
     new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
     Names(name=="Show sidebar"?Show:Hide)));
 }
 static ScrollPattern SidebarScroll(AutomationElement history){
   var start=history.FindFirst(TreeScope.Descendants,Names("Pinned","已固定","已釘選"));
   if(start==null)start=history.FindFirst(TreeScope.Descendants,RowFilter);
   for(var node=start;node!=null&&!Automation.Compare(node,history);node=TreeWalker.RawViewWalker.GetParent(node)){
     object scroll;
     if(node.TryGetCurrentPattern(ScrollPattern.Pattern,out scroll)&&((ScrollPattern)scroll).Current.VerticallyScrollable)
       return (ScrollPattern)scroll;
   }
   return null;
 }
 static AutomationElementCollection Matches(AutomationElement history,string wanted){
   return history.FindAll(TreeScope.Descendants,new AndCondition(RowFilter,
     Names(wanted,"Unread"+wanted,"未读"+wanted,"未讀"+wanted)));
 }
 public const string Duplicate="Duplicate chat title - use sidebar";
 public const string Missing="Chat unavailable - expand its sidebar section";
 static bool Confirm(AutomationElement doc,string wanted){
   return doc!=null&&doc.Current.Name==wanted&&doc.FindFirst(TreeScope.Descendants,ToolbarFilter)!=null;
 }
 static string Verify(AutomationElement doc,string wanted){
   var list=doc.FindFirst(TreeScope.Descendants,HistoryFilter);
   if(list!=null&&Matches(list,wanted).Count>1)return Duplicate;
   return Confirm(doc,wanted)?null:"Chat switch not confirmed";
 }
 public static string Switch(IntPtr h,string wanted,Func<bool> valid){
   bool opened=false;
   ScrollPattern scroller=null;
   double previousScroll=-1,nextScroll=0;
   long scanAt=300;
   bool confirmed=false;
   try{
     if(!valid()||!IsTitle(wanted))return "Window changed";
     var doc=Document(h);
     if(doc==null)return "Chat view unavailable";
     if(doc.Current.Name==wanted)return Verify(doc,wanted);
     var show=Toggle(doc,"Show sidebar");
     if(show!=null&&valid()){
       ((ExpandCollapsePattern)show.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
       opened=true;
     }
     var clock=Stopwatch.StartNew();
     bool invoked=false;
     while(valid()&&clock.ElapsedMilliseconds<5000){
       System.Threading.Thread.Sleep(125);
       try{
         doc=Document(h);
         if(doc==null)continue;
         if(doc.Current.Name==wanted){var result=Verify(doc,wanted);confirmed=result==null;return result;}
         // A sidebar can be partially populated. Look up the requested chat
         // again after rendering instead of trusting the first row or index.
         var history=doc.FindFirst(TreeScope.Descendants,HistoryFilter);
         if(history==null)continue;
         var hits=Matches(history,wanted);
         if(hits.Count==0){
           // Chromium may expose only an empty spacer for offscreen groups.
           // Page the sidebar inside THIS document, never the conversation.
           if(clock.ElapsedMilliseconds>=scanAt&&nextScroll<=100&&valid()){
             scroller=SidebarScroll(history);
             scanAt=clock.ElapsedMilliseconds+320;
             if(scroller!=null){
               if(previousScroll<0)previousScroll=scroller.Current.VerticalScrollPercent;
               scroller.SetScrollPercent(ScrollPattern.NoScroll,nextScroll);
               double step=Math.Max(5,Math.Min(80,scroller.Current.VerticalViewSize*0.8));
               nextScroll=nextScroll>=100?101:Math.Min(100,nextScroll+step);
             }
           }
           continue;
         }
         if(hits.Count>1)return Duplicate;
         // A lazy-loaded group may expose a second match just after the first.
         System.Threading.Thread.Sleep(180);
         if(!valid())return "Window changed";
         hits=Matches(history,wanted);
         if(hits.Count>1)return Duplicate;
         if(hits.Count==0)continue;
         var row=hits[0];
         object pattern;
         if(!row.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
         if(!valid()||RowTitle(row.Current.Name)!=wanted)continue;
         ((InvokePattern)pattern).Invoke();
         invoked=true;break;
       }catch(ElementNotAvailableException){}
     }
     if(!invoked)return Missing;
     clock.Restart();
     while(valid()&&clock.ElapsedMilliseconds<4500){
       System.Threading.Thread.Sleep(130);
       try{
         doc=Document(h);
         if(doc==null||doc.Current.Name!=wanted)continue;
         System.Threading.Thread.Sleep(180);
         if(!valid())return "Window changed";
         doc=Document(h);
         if(!Confirm(doc,wanted))continue;
         string result=Verify(doc,wanted);
         confirmed=result==null;return result;
       }catch(ElementNotAvailableException){}
     }
     return "Chat switch not confirmed";
   }catch(Exception ex){return "Switch failed ("+ex.GetType().Name+")";}
   finally{
     if(!confirmed&&scroller!=null&&previousScroll>=0&&valid())try{
       scroller.SetScrollPercent(ScrollPattern.NoScroll,previousScroll);
     }catch(Exception){}
     if(opened&&valid())try{
       var hide=Toggle(Document(h),"Hide sidebar");
       if(hide!=null)((ExpandCollapsePattern)hide.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
     }catch(Exception){}
   }
 }
 public void Read(IntPtr window){
   Title=null;History=null;
   try{
     if(document==null)document=AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,DocumentFilter);
     if(document==null)return;
     Title=document.Current.Name;
     if(Title!=verifiedTitle&&IsTitle(Title))
       verifiedTitle=document.FindFirst(TreeScope.Descendants,ToolbarFilter)!=null?Title:null;
     if(toggle==null)toggle=document.FindFirst(TreeScope.Descendants,SidebarFilter);
     if(toggle==null||!Hide.Contains(toggle.Current.Name)){nextRead=0;return;}
     long now=Stopwatch.GetTimestamp();
     if(now<nextRead&&previous==Title)return;
     var history=document.FindFirst(TreeScope.Descendants,HistoryFilter);
     if(history==null)return;
     var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
     cache.Add(AutomationElement.NameProperty);
     using(cache.Activate()){
       History=history.FindAll(TreeScope.Descendants,RowFilter).Cast<AutomationElement>()
        .Select(e=>RowTitle(e.Cached.Name))
        .Where(s=>IsTitle(s)&&!s.EndsWith("No chats")&&s.IndexOfAny(new[]{'/','\\'})<0).Distinct().ToArray();
     }
     nextRead=now+Stopwatch.Frequency*4;previous=Title;
   }catch(Exception){document=null;toggle=null;nextRead=0;verifiedTitle=null;}
 }
}
sealed class PaneMenu:ComboBox {
 public bool Busy;
 public Action<string> Choose;
 public PaneMenu(){IntegralHeight=false;}
 protected override void OnDropDown(EventArgs e){
   var area=Screen.FromControl(this).WorkingArea;
   var field=RectangleToScreen(ClientRectangle);
   int space=Math.Max(area.Bottom-field.Bottom,field.Top-area.Top);
   int rows=Math.Max(1,Math.Min(Items.Count,(space-2)/ItemHeight));
   DropDownHeight=rows*ItemHeight+2;
   base.OnDropDown(e);
 }
 protected override void OnMouseWheel(MouseEventArgs e){
   if(DroppedDown)base.OnMouseWheel(e);
   else if(e is HandledMouseEventArgs)((HandledMouseEventArgs)e).Handled=true;
 }
 protected override void WndProc(ref Message m){
   if(Busy&&(m.Msg==0x201||m.Msg==0x203||m.Msg==0x100||m.Msg==0x102))return;
   base.WndProc(ref m);
 }
}
class Columns:Form {
 static int lang;
 static string L(string en,string cn,string tw){return lang==1?cn:lang==2?tw:en;}
 enum Result { None, Checking, Confirmed, Missing, Duplicate, Detached, Reconnected, Unconfirmed, Changed }
 static Result Outcome(string error,bool attached){
   if(!attached||error=="Window changed")return Result.Detached;
   if(error==null)return Result.Confirmed;
   if(error==ChatReader.Missing)return Result.Missing;
   if(error==ChatReader.Duplicate)return Result.Duplicate;
   return Result.Unconfirmed;
 }
 static string Caption(Result state){
   switch(state){
     case Result.Checking:return L("Checking…","正在核对…","正在確認…");
     case Result.Confirmed:return L("Title confirmed","标题已确认","標題已確認");
     case Result.Duplicate:return L("Duplicate title · choose in sidebar","同名，请从侧栏选择","同名，請從側邊欄選取");
     case Result.Missing:return L("Not found · expand sidebar groups","未找到，请展开侧栏分组","找不到，請展開側邊欄群組");
     case Result.Detached:return L("Disconnected · reopen this pane","窗口断开，请先补开","視窗已中斷，請先重新開啟");
     case Result.Reconnected:return L("Window reconnected · retry chat","窗口已重连，请重试会话","視窗已重新連線，請重試對話");
     case Result.Changed:return L("Chat changed","会话已变更","對話已變更");
     case Result.Unconfirmed:return L("Not confirmed · check the chat","未确认，请检查会话","未確認，請檢查對話");
     default:return "";
   }
 }
 sealed class PaneResult {
   public string Target;
   public Result State;
   public Action Render;
   public bool Retryable { get{return State==Result.Missing||State==Result.Unconfirmed||State==Result.Reconnected||State==Result.Changed;} }
   public void Set(Result state,string title){
     Target=title;State=String.IsNullOrEmpty(title)?Result.None:state;
     if(Render!=null)Render();
   }
   public void Observe(string title){
     if(State==Result.Confirmed&&title!=Target)Set(Result.Changed,Target);
   }
 }
 readonly PaneResult[] results={new PaneResult(),new PaneResult(),new PaneResult()};
 readonly ToolTip hints=new ToolTip{AutoPopDelay=12000};
 string workspace;
 void Summary(){
   if(workspace==null)return;
   int total=results.Count(r=>r.State!=Result.None);
   int verified=results.Count(r=>r.State==Result.Confirmed);
   int waiting=results.Count(r=>r.State==Result.Checking);
   Text="Codex Columns   |   "+workspace+"   ·   "+(total==0?L("Layout only","仅布局","僅配置"):
     verified+"/"+total+" "+L("titles confirmed","标题已确认","標題已確認")+
     (waiting>0?" · "+Caption(Result.Checking):verified<total?" · "+L("Check panes","请检查各栏","請檢查各欄"):""));
 }
 static int Ratio(SplitContainer s){
   return Math.Max(1,Math.Min(9999,(int)Math.Round(s.SplitterDistance*10000.0/Math.Max(1,s.Width-s.SplitterWidth))));
 }
 static void ApplyRatio(SplitContainer s,int ratio){
   int total=s.Width-s.SplitterWidth;
   if(total>s.Panel1MinSize+s.Panel2MinSize)
     s.SplitterDistance=Math.Max(s.Panel1MinSize,Math.Min(total-s.Panel2MinSize,(int)Math.Round(total*ratio/10000.0)));
 }
 sealed class Workspace{
   public string Name;
   public int Count,Left,Middle;
   public string[] Chats;
   public override string ToString(){return Name;}
   static string Encode(string s){return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s??""));}
   static string Decode(string s){return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(s));}
   public string Pack(){return String.Join("|",new[]{Encode(Name),Count.ToString(),Left.ToString(),Middle.ToString()}.Concat(Chats.Select(Encode)));}
   public static Workspace Parse(string line){
     try{
       var v=line.Split('|');int n,a,b;
       if(v.Length!=7||!int.TryParse(v[1],out n)||n<1||n>3||!int.TryParse(v[2],out a)||a<1||a>9999||!int.TryParse(v[3],out b)||b<1||b>9999)return null;
       string name=Decode(v[0]);if(String.IsNullOrWhiteSpace(name)||name.Length>64)return null;
       return new Workspace{Name=name,Count=n,Left=a,Middle=b,Chats=v.Skip(4).Select(Decode).ToArray()};
     }catch(FormatException){return null;}
   }
 }
 static void Store(string file,IEnumerable<Workspace> items){
   string tmp=file+".new";
   File.WriteAllLines(tmp,items.Select(x=>x.Pack()),System.Text.Encoding.UTF8);
   if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
 }
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr dpi);
 [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr h,IntPtr p);
 [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int cmd);
 static IntPtr GetParent(IntPtr h){return GetWindow(h,4);}
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int n);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int n,int v);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,int flags);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rectangle rect);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int command);
 static bool Valid(IntPtr h){
   int pid;
   if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out pid)==0)return false;
   try{using(var process=Process.GetProcessById(pid))return process.ProcessName=="ChatGPT";}
   catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
 }
 [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h,int n,IntPtr v);
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 static Icon mainIcon=new Icon("MatrixColumns.ico",32,32);
 static Icon smallIcon=new Icon("MatrixColumns.ico",16,16);
 static void Brand(IntPtr h){SendMessage(h,128,IntPtr.Zero,smallIcon.Handle);SendMessage(h,128,new IntPtr(1),mainIcon.Handle);}
 bool closing;
 Action restore=delegate{};
 SplitContainer Split(Control p){
 var s=new SplitContainer{Dock=DockStyle.Fill,SplitterWidth=7,BackColor=Color.FromArgb(36,88,52)};
 p.Controls.Add(s);return s;
 }
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string title);
 IntPtr[] views=new IntPtr[3];
 readonly PaneMenu[] menus=new PaneMenu[3];
 readonly string[] current=new string[3];
 string[] names=File.Exists("names.txt")?File.ReadAllLines("names.txt").Where(ChatReader.IsTitle).Distinct().ToArray():new string[0];
 int generation;
 void RefreshMenus(){
   var options=names.Concat(current.Where(ChatReader.IsTitle)).Distinct().ToArray();
   for(int i=0;i<menus.Length;i++){
     var box=menus[i];
     if(box==null||!box.Enabled||box.DroppedDown||box.Busy)continue;
     if(!box.Items.Cast<string>().SequenceEqual(options)){
       box.BeginUpdate();
       try{box.Items.Clear();box.Items.AddRange(options);}
       finally{box.EndUpdate();}
     }
     int selected=Array.IndexOf(options,current[i]);
     if(box.SelectedIndex!=selected)box.SelectedIndex=selected;
   }
 }
 void MergeHistory(string[] history){
   if(history==null||history.Length==0)return;
   // Preserve chats in sections that are currently collapsed.
   var merged=history.Concat(names).Distinct().ToArray();
   if(merged.Length==names.Length)return;
   names=merged;
   try{File.WriteAllLines("names.txt",names,System.Text.Encoding.UTF8);}
   catch(IOException){}catch(UnauthorizedAccessException){}
 }
 // A single request at a time prevents two empty panes claiming the same new window.
 volatile int opening=-1;
 volatile int sequence;
 volatile bool invoked;
 HashSet<IntPtr> priorWindows;
 readonly Stopwatch openClock=new Stopwatch();
 IEnumerable<IntPtr> AppWindows(int pid){
   IntPtr cand=IntPtr.Zero;
   while((cand=FindWindowEx(IntPtr.Zero,cand,"Chrome_WidgetWin_1","ChatGPT"))!=IntPtr.Zero){
     int current;GetWindowThreadProcessId(cand,out current);
     if(current==pid)yield return cand;
   }
 }
 IntPtr FindReplacement(int pid,Rectangle last,int index){
   IntPtr best=IntPtr.Zero,fresh=IntPtr.Zero;long min=long.MaxValue;
   int created=0;
   foreach(var cand in AppWindows(pid)){
     if(GetParent(cand)!=IntPtr.Zero||!IsWindowVisible(cand)||Array.IndexOf(views,cand)>=0)continue;
     Rectangle rect;if(!GetWindowRect(cand,out rect))continue;
     if(opening>=0&&!priorWindows.Contains(cand)){
       if(opening!=index)continue;
       fresh=cand;created++;
     }
     long diff=Math.Abs(rect.X-last.X)+Math.Abs(rect.Y-last.Y)+Math.Abs(rect.Width-last.Width)+Math.Abs(rect.Height-last.Height);
     if(diff<min && diff<320){min=diff;best=cand;}
   }
   if(best==IntPtr.Zero&&invoked&&created==1)return fresh;
   return best;
 }
 void Attach(Control p,IntPtr h,int index){
 if(!Valid(h)||GetParent(h)!=IntPtr.Zero)throw new Exception("Window unavailable");
 var panel=new Panel{Dock=DockStyle.Fill,BackColor=Color.Black};
 var box=new PaneMenu{Dock=DockStyle.Top,Font=new Font("Segoe UI",11),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(11,27,17),ForeColor=Color.LightGreen,AccessibleName="Chat "+(index+1)};
 menus[index]=box;RefreshMenus();
 var reader=new ChatReader();
 bool reading=false;
 int ticks=0,version=0,pid;
 var result=results[index];
 var strip=new Panel{Dock=DockStyle.Top,Height=32,BackColor=Color.FromArgb(12,30,23),Visible=false};
 var message=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,Padding=new Padding(8,0,2,0),Font=new Font("Segoe UI",9)};
 var again=new Button{Dock=DockStyle.Right,Width=92,FlatStyle=FlatStyle.Flat,ForeColor=Color.LightGreen,Font=message.Font};
 var dismiss=new Button{Dock=DockStyle.Right,Width=35,Text="×",ForeColor=Color.Gainsboro,FlatStyle=FlatStyle.Flat,Font=message.Font};
 again.FlatAppearance.BorderSize=dismiss.FlatAppearance.BorderSize=0;
 strip.Controls.Add(message);strip.Controls.Add(again);strip.Controls.Add(dismiss);
 result.Render=delegate{
   strip.Visible=result.State!=Result.None;
   message.Text=Caption(result.State)+"   ·   "+result.Target;
   hints.SetToolTip(message,message.Text);
   message.ForeColor=result.State==Result.Confirmed?Color.LightGreen:result.State==Result.Checking?Color.WhiteSmoke:Color.Wheat;
   again.Text=L("Retry","重试","重試");again.Visible=result.Retryable;
   dismiss.Enabled=result.State!=Result.Checking;
   Summary();
 };
 again.Click+=delegate{
   if(result.Retryable&&!box.Busy&&box.Enabled&&panel.Visible)box.Choose(result.Target);
 };
 dismiss.Click+=delegate{if(!box.Busy)result.Set(Result.None,null);};
 GetWindowThreadProcessId(h,out pid);
 Action poll=delegate{
   if(reading||closing||!box.Enabled||box.Busy||box.DroppedDown||!panel.Visible||WindowState==FormWindowState.Minimized)return;
   IntPtr target=h;int start=version,session=generation;
   var source=reader;reading=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     source.Read(target);
     try{BeginInvoke((Action)delegate{
       reading=false;
       if(closing||target!=h||start!=version||session!=generation||GetParent(h)!=Handle)return;
       if(source.Title!=null){
         current[index]=source.IsChat?source.Title:null;
         if(source.IsChat||!ChatReader.IsTitle(source.Title))result.Observe(current[index]);
       }
       MergeHistory(source.History);
       if(source.IsChat&&!names.Contains(source.Title))MergeHistory(new[]{source.Title});
       RefreshMenus();
     });}catch(InvalidOperationException){}
   });
 };
 p.Controls.Add(panel);p.Controls.Add(strip);p.Controls.Add(box);
 var reopen=new Button{Text=L("Open new window","打开新窗口","開啟新視窗"),AutoSize=true,Padding=new Padding(16,9,16,9),
   FlatStyle=FlatStyle.Flat,ForeColor=Color.FromArgb(169,235,186),BackColor=Color.FromArgb(11,35,20),
   Font=new Font("Segoe UI",11),Visible=false,AccessibleName="Open new window in pane "+(index+1)};
 reopen.FlatAppearance.BorderColor=Color.FromArgb(56,160,90);
 panel.Controls.Add(reopen);
 Action center=delegate{reopen.Location=new Point(Math.Max(0,(panel.Width-reopen.Width)/2),Math.Max(0,(panel.Height-reopen.Height)/2));};
 panel.Resize+=delegate{center();};reopen.SizeChanged+=delegate{center();};
 bool retry=false;
 reopen.Click+=delegate{
   if(closing||opening>=0||GetParent(h)==Handle||!panel.Visible)return;
   var owner=Handle;
   var source=views.FirstOrDefault(x=>Valid(x)&&GetParent(x)==owner&&IsWindowVisible(x));
   if(source==IntPtr.Zero){reopen.Text=L("Open Codex first","先打开 Codex","先開啟 Codex");return;}
   priorWindows=new HashSet<IntPtr>(AppWindows(pid));
   int token=++sequence;
   invoked=false;opening=index;openClock.Restart();
   reopen.Enabled=false;reopen.Text=L("Opening...","正在打开…","正在開啟…");
   var old=h;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     bool ok=ChatReader.OpenWindow(source,delegate{
       return opening==index&&sequence==token&&GetParent(source)==owner&&GetParent(old)!=owner;
     });
     try{BeginInvoke((Action)delegate{
       if(closing||opening!=index||sequence!=token||h!=old)return;
       if(ok)invoked=true;
       else{opening=-1;retry=true;}
     });}catch(InvalidOperationException){}
   });
 };
 Action<string,bool> navigate=delegate(string wanted,bool restoring){
   if(closing||box.Busy)return;
   if(!restoring){workspace=null;result.Set(Result.None,null);}
   if(String.IsNullOrWhiteSpace(wanted)){result.Set(Result.None,null);return;}
   if(!box.Enabled||!Valid(h)||GetParent(h)!=Handle){
     result.Set(Result.Detached,wanted);return;
   }
   if(restoring)result.Set(Result.Checking,wanted);
   IntPtr original=h,owner=Handle;
   int request=++version;
   // Disabling a focused WinForms selector hands focus to a different pane.
   // Keep focus here and block only repeated commits in this selector.
   box.Busy=true;box.UseWaitCursor=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     string error=ChatReader.Switch(original,wanted,delegate{
       return !closing&&System.Threading.Volatile.Read(ref version)==request&&GetParent(original)==owner;
     });
     try{BeginInvoke((Action)delegate{
       if(closing||original!=h||version!=request)return;
       box.Busy=false;box.UseWaitCursor=false;
       Result outcome=Outcome(error,Valid(original)&&GetParent(original)==owner);
       if(outcome==Result.Confirmed){
         current[index]=wanted;
         if(!restoring){
           Text="Codex Columns   |   Close to detach";
           if(box.Focused&&!box.DroppedDown&&GetForegroundWindow()==owner&&GetParent(h)==owner)SetForegroundWindow(h);
         }
       }
       if(restoring||outcome!=Result.Confirmed)result.Set(outcome,wanted);
       RefreshMenus();poll();
     });}catch(InvalidOperationException){}
   });
 };
 box.Choose=delegate(string wanted){navigate(wanted,true);};
 box.SelectionChangeCommitted+=delegate{if(box.SelectedIndex>=0)navigate((string)box.SelectedItem,false);};
 ShowWindow(h,9);Rectangle r;GetWindowRect(h,out r);int style=GetWindowLong(h,-16);int ex=GetWindowLong(h,-20);
 restore+=delegate{if(!Valid(h)||GetParent(h)!=Handle)return;SetWindowLongPtr(h,-8,IntPtr.Zero);SetWindowLong(h,-20,ex);SetWindowLong(h,-16,style);SetWindowPos(h,IntPtr.Zero,r.X,r.Y,r.Width-r.X,r.Height-r.Y,0x74);};
 SetWindowLongPtr(h,-8,Handle);
 if(GetParent(h)!=Handle)throw new Exception("Cannot assign owner");
 SetWindowLong(h,-16,(style&0x3f30ffff)|unchecked((int)0x80000000));
 SetWindowLong(h,-20,ex&~0x40000);
 Brand(h);
 views[index]=h;
 Rectangle last=r;bool hidden=false;
 Action size=delegate{
   if(closing||GetParent(h)!=Handle||WindowState==FormWindowState.Minimized)return;
   if(!panel.Visible){if(!hidden)ShowWindow(h,0);hidden=true;return;}
   var pt=panel.PointToScreen(Point.Empty);
   if(panel.Width>0&&panel.Height>0)SetWindowPos(h,IntPtr.Zero,pt.X,pt.Y,panel.Width,panel.Height,0x270);
   GetWindowRect(h,out last); hidden=false;
 };
 Action raise=delegate{if(!closing&&panel.Visible&&WindowState!=FormWindowState.Minimized&&GetParent(h)==Handle)SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x213);};
 Activated+=delegate{if(!closing)BeginInvoke(raise);};
 box.DropDownClosed+=delegate{if(!closing)BeginInvoke(raise);};
 panel.Resize+=delegate{size();};panel.VisibleChanged+=delegate{size();};
 Move+=delegate{size();};Resize+=delegate{size();};
 var timer=new Timer{Interval=300};
 timer.Tick+=delegate{
   if(closing){timer.Stop();return;}
   if(!Valid(h)||GetParent(h)!=Handle){
     if(box.Enabled){
       version++;box.Busy=false;box.UseWaitCursor=false;
       result.Set(Result.Detached,result.Target??current[index]);current[index]=null;
     }
     box.Enabled=false;box.SelectedIndex=-1;
     if(!Valid(h))views[index]=IntPtr.Zero;
     var next=FindReplacement(pid,last,index);
     if(next==IntPtr.Zero){
       if(opening==index&&openClock.ElapsedMilliseconds>15000){opening=-1;retry=true;}
       bool ready=views.Any(x=>Valid(x)&&GetParent(x)==Handle&&IsWindowVisible(x));
       reopen.Text=opening==index?L("Opening...","正在打开…","正在開啟…"):!ready?L("Open Codex first","先打开 Codex","先開啟 Codex"):retry?L("Retry opening window","重试打开窗口","重試開啟視窗"):L("Open new window","打开新窗口","開啟新視窗");
       reopen.Enabled=opening<0&&ready;reopen.Visible=true;center();
       Text="Codex Columns   |   Waiting for Codex windows";return;
     }
     h=next;views[index]=h;reader=new ChatReader();version++;generation++;
     box.Busy=false;box.UseWaitCursor=false;
     current[index]=null;RefreshMenus();
     GetWindowRect(h,out r);style=GetWindowLong(h,-16);ex=GetWindowLong(h,-20);
     SetWindowLongPtr(h,-8,Handle);
     if(GetParent(h)!=Handle){views[index]=IntPtr.Zero;return;}
     if(opening==index){opening=-1;invoked=false;}
     retry=false;reopen.Visible=false;
     SetWindowLong(h,-16,(style&0x3f30ffff)|unchecked((int)0x80000000));SetWindowLong(h,-20,ex&~0x40000);
     Brand(h);hidden=false;size();raise();box.Enabled=true;RefreshMenus();poll();
     if(Array.IndexOf(views,IntPtr.Zero)<0){
       File.WriteAllLines("handles.txt",Array.ConvertAll(views,x=>x.ToString()));
       Text="Codex Columns   |   Reconnected - select chats";
     }
     if(result.Target!=null)result.Set(Result.Reconnected,result.Target);
     return;
   }
   if(WindowState==FormWindowState.Minimized)return;
   if(++ticks>=3){ticks=0;poll();}
   Rectangle bounds;GetWindowRect(h,out bounds);var pt=panel.PointToScreen(Point.Empty);
   if(hidden==panel.Visible||bounds.X!=pt.X||bounds.Y!=pt.Y||bounds.Width-pt.X!=panel.Width||bounds.Height-pt.Y!=panel.Height)size();
 };
 timer.Start();BeginInvoke(raise);FormClosed+=delegate{timer.Dispose();};size();BeginInvoke(poll);
 }
 [STAThread]static void Main(){
 SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
 var f=new Columns{Icon=new Icon("MatrixColumns.ico"),Text="Codex Columns   |   Close to detach",Width=1400,Height=820,WindowState=FormWindowState.Maximized};
 var a=f.Split(f);var b=f.Split(a.Panel2);
 var bar=new FlowLayoutPanel{Dock=DockStyle.Top,BackColor=Color.FromArgb(3,6,3),Height=42,WrapContents=false};
 f.Controls.Add(bar);
 var buttons=new Button[3];
 bool test=Array.IndexOf(Environment.GetCommandLineArgs(),"--check")>=0;
 string config=test?"test-layout.txt":"layout.txt";
 int paneCount=3;
 Action<int> layout=delegate(int count){
   paneCount=count;
   if(count<1||count>3)count=3;
   a.Panel2Collapsed=count==1;
   b.Panel2Collapsed=count<3;
   if(count>1)a.SplitterDistance=Math.Max(30,(a.Width-a.SplitterWidth*(count-1))/count);
   if(count==3)b.SplitterDistance=Math.Max(30,(b.Width-b.SplitterWidth)/2);
   for(int j=0;j<3;j++)buttons[j].BackColor=j+1==count?Color.FromArgb(27,99,52):Color.FromArgb(11,27,17);
   try{File.WriteAllText(config,count.ToString());}catch(IOException){}
 };
 for(int i=0;i<3;i++){
   int n=i+1;
   var btn=new Button{Text=n==1?"1  Single":n==2?"2  Split":"3  Triple",Width=124,Height=36,ForeColor=Color.FromArgb(169,235,186),FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",10)};
   btn.FlatAppearance.BorderSize=0;buttons[i]=btn;bar.Controls.Add(btn);
   btn.Click+=delegate{layout(n);};
 }
 string spaces=test?"check-spaces.txt":"workspaces.txt";
 var list=new List<Workspace>();
 if(!test&&File.Exists(spaces))list.AddRange(File.ReadAllLines(spaces).Select(Workspace.Parse).Where(x=>x!=null));
 var locale=new ComboBox{Width=118,DropDownStyle=ComboBoxStyle.DropDownList,Font=new Font("Segoe UI",10),AccessibleName="Language"};
 locale.Items.AddRange(new[]{"English","简体中文","繁體中文"});
 var select=new ComboBox{Width=180,MaxLength=64,Font=locale.Font,AccessibleName="Workspace",DropDownStyle=ComboBoxStyle.DropDown};
 select.Items.AddRange(list.ToArray());
 bar.Controls.Add(select);
 Func<Button> action=delegate{
   var button=new Button{FlatStyle=FlatStyle.Flat,Height=36,Width=80,Font=locale.Font,BackColor=Color.FromArgb(11,35,20),ForeColor=Color.LightGreen};
   bar.Controls.Add(button);return button;
 };
 var save=action();var load=action();var remove=action();bar.Controls.Add(locale);
 bar.AutoScroll=true;
 foreach(var button in buttons)button.Width=95;
 int language=0;
 if(!test&&File.Exists("language.txt"))int.TryParse(File.ReadAllText("language.txt"),out language);
 locale.SelectedIndexChanged+=delegate{
   lang=locale.SelectedIndex;
   buttons[0].Text=L("1  Single","1  单栏","1  單欄");buttons[1].Text=L("2  Split","2  双栏","2  雙欄");buttons[2].Text=L("3  Triple","3  三栏","3  三欄");
   save.Text=L("Save","保存","儲存");load.Text=L("Load","还原","還原");remove.Text=L("Delete","删除","刪除");
   select.AccessibleName=L("Workspace name","工作区名称","工作區名稱");
   f.Text="Codex Columns   |   "+L("Type a workspace name, then Save","输入工作区名称后保存","輸入工作區名稱後儲存");
   foreach(var status in f.results)if(status.Render!=null)status.Render();
 };
 locale.SelectedIndex=language>=0&&language<=2?language:0;
 locale.SelectionChangeCommitted+=delegate{try{File.WriteAllText("language.txt",lang.ToString());}catch(IOException){}};
 Func<Workspace> selected=()=>list.FirstOrDefault(x=>String.Equals(x.Name,select.Text.Trim(),StringComparison.OrdinalIgnoreCase));
 Func<bool> available=()=>test||!f.menus.Any(m=>m==null||m.Busy||m.DroppedDown);
 Action missing=delegate{f.Text=L("Choose a saved workspace","请选择已保存的工作区","請選擇已儲存的工作區");};
 save.Click+=delegate{
   if(!available())return;
   string name=select.Text.Trim();
   if(name.Length==0||name.Length>64){select.Focus();f.Text=L("Enter a name (1-64 characters)","输入 1 至 64 个字符","輸入 1 至 64 個字元");return;}
   var old=selected();
   if(old!=null&&MessageBox.Show(f,L("Replace workspace ","替换工作区 ","取代工作區 ")+name+"?","Codex Columns",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   var item=new Workspace{Name=name,Count=paneCount,Left=Ratio(a),Middle=Ratio(b),Chats=f.current.Select((v,i)=>i<paneCount&&ChatReader.IsTitle(v)?v:"").ToArray()};
   var next=list.Where(x=>x!=old).Concat(new[]{item}).ToList();
   try{Store(spaces,next);}catch(Exception e){f.Text=e.Message;return;}
   list=next;select.Items.Clear();select.Items.AddRange(list.ToArray());select.SelectedItem=item;
   f.Text=L("Saved locally · ","已在本地保存 · ","已儲存於本機 · ")+name;
 };
 load.Click+=delegate{
   var item=selected();if(item==null){missing();return;}if(!available())return;
   layout(item.Count);f.PerformLayout();
   if(item.Count>1)ApplyRatio(a,item.Left);
   if(item.Count>2)ApplyRatio(b,item.Middle);
   f.workspace=item.Name;
   if(!test)for(int j=0;j<3;j++){
     if(j<item.Count)f.menus[j].Choose(item.Chats[j]);
     else f.results[j].Set(Result.None,null);
   }
   f.Summary();
 };
 remove.Click+=delegate{
   var item=selected();if(item==null){missing();return;}
   if(MessageBox.Show(f,L("Delete workspace ","删除工作区 ","刪除工作區 ")+item.Name+"?","Codex Columns",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
   var next=list.Where(x=>x!=item).ToList();
   try{Store(spaces,next);}catch(Exception e){f.Text=e.Message;return;}
   list=next;select.Items.Remove(item);select.Text="";
 };
 if(test){
   f.WindowState=FormWindowState.Normal;f.ShowInTaskbar=false;f.Opacity=0;
   f.Shown+=delegate{
      foreach(int n in new[]{3,1,2,3,2,1,3}){
        buttons[n-1].PerformClick();f.PerformLayout();
        if(!a.Panel1.Visible||b.Panel1.Visible!=(n>=2)||b.Panel2.Visible!=(n==3)||File.ReadAllText(config)!=n.ToString()||a.Top<bar.Bottom)Environment.Exit(2);
      }
      f.current[1]="工作 | A";select.Text="Left | 1";a.SplitterDistance=420;b.SplitterDistance=505;save.PerformClick();
     int left=a.SplitterDistance,mid=b.SplitterDistance;
     layout(1);select.Text="Solo";save.PerformClick();select.SelectedIndex=0;load.PerformClick();
     if(paneCount!=3||Math.Abs(a.SplitterDistance-left)>1||Math.Abs(b.SplitterDistance-mid)>1)Environment.Exit(4);
     var entries=File.ReadAllLines(spaces).Select(Workspace.Parse).ToArray();
     if(entries.Length!=2||entries[0].Chats[1]!="工作 | A"||entries[1].Count!=1||Workspace.Parse("bad")!=null)Environment.Exit(5);
     for(int i=0;i<3;i++){locale.SelectedIndex=i;if(lang!=i)Environment.Exit(6);}
     var state=new PaneResult();
     state.Set(Outcome(null,true),"A");
     state.Observe("A");
     if(state.State!=Result.Confirmed||state.Retryable)Environment.Exit(7);
     state.Observe("B");
     if(state.State!=Result.Changed||!state.Retryable||state.Target!="A")Environment.Exit(8);
     state.Set(Outcome(ChatReader.Duplicate,true),"A");
     if(state.State!=Result.Duplicate||state.Retryable)Environment.Exit(9);
     state.Set(Outcome(ChatReader.Missing,true),"A");
     if(state.State!=Result.Missing||!state.Retryable)Environment.Exit(10);
     state.Set(Outcome(null,false),"A");
     if(state.State!=Result.Detached||state.Retryable)Environment.Exit(11);
     state.Set(Result.Reconnected,"A");
     if(!state.Retryable)Environment.Exit(12);
     state.Set(Result.Checking,"");
     if(state.State!=Result.None)Environment.Exit(13);
     f.Close();
   };Application.Run(f);return;
 }
 f.Shown+=delegate{try{
 a.SplitterDistance=a.Width/3;b.SplitterDistance=b.Width/2;
 var ps=new[]{a.Panel1,b.Panel1,b.Panel2};var ids=File.ReadAllLines("handles.txt");
 for(int i=0;i<3;i++)f.Attach(ps[i],new IntPtr(int.Parse(ids[i])),i);
 int count=3;if(File.Exists(config))int.TryParse(File.ReadAllText(config),out count);layout(count);
 }catch(Exception e){File.WriteAllText("error.log",e.Message);f.Close();}};
 f.FormClosing+=delegate{f.closing=true;f.opening=-1;f.restore();};Application.Run(f);
 }
}

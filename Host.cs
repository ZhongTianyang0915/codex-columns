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
public sealed class ChatReader {
 static Condition Names(params string[] names){
   return new OrCondition(names.Select(n=>(Condition)new PropertyCondition(AutomationElement.NameProperty,n)).ToArray());
 }
 static readonly string[] Show={"Show sidebar","显示侧边栏","顯示側邊欄","打开侧边栏","開啟側邊欄"};
 static readonly string[] Hide={"Hide sidebar","隐藏侧边栏","隱藏側邊欄","折叠侧边栏","收起側邊欄"};
 static readonly string[] NewChatNames={"New chat","New Chat","新聊天","新对话","新對話","新增聊天","新增對話","新建聊天","新建对话"};
 static readonly Condition NewChatButton=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
   new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty,true),Names(NewChatNames));
 static readonly Condition EditorFilter=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit);
 static readonly Condition DocumentFilter=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
   new PropertyCondition(AutomationElement.AutomationIdProperty,"RootWebArea"));
 static readonly Condition SidebarFilter=Names(Show.Concat(Hide).ToArray());
 static readonly Condition HistoryFilter=Names("Chat history","聊天历史记录","聊天记录","對話記錄","聊天記錄","对话历史记录");
 static readonly Condition ToolbarFilter=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolBar),
   Names("Chat toolbar","聊天工具栏","對話工具列","聊天工具列"));
 static readonly Condition LegacyRow=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group),
   new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty,true));
 static readonly Condition RowFilter=new OrCondition(LegacyRow,
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
 static readonly Condition RowButton=new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
   new PropertyCondition(AutomationElement.IsInvokePatternAvailableProperty,true));
 AutomationElement document,toggle;
 long nextRead;
 string previous,verifiedTitle;
 public string Title;
 public bool IsNewChat;
 public string[] History;
 public bool IsChat {get{return IsTitle(Title)&&Title==verifiedTitle;}}
 public static bool IsTitle(string s){
   return !String.IsNullOrWhiteSpace(s)&&s.IndexOfAny(new[]{'\r','\n'})<0&&!NewChatTitle(s)&&s!="暂无聊天"&&s!="沒有對話"
     &&s!="Drop chats, pages, or projects here"&&!s.EndsWith("No chats")
     &&!System.Text.RegularExpressions.Regex.IsMatch(s,@"^(.+?)\1\d+[smhdwy](?:Next run:.*)?$");
 }
 static string RowTitle(string s){
   return System.Text.RegularExpressions.Regex.Replace(s??"","^(Unread|未读|未讀)\\s*","");
 }
 static AutomationElement Document(IntPtr h){
   return AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants,DocumentFilter);
 }
 static bool NewChatTitle(string s){
   return s=="ChatGPT"||s=="Codex"||NewChatNames.Contains(s);
 }
 static bool HasNewComposer(AutomationElement doc){
   if(doc==null||!NewChatTitle(doc.Current.Name))return false;
   // Electron appends ProseMirror-focused while the editor has keyboard focus.
   foreach(AutomationElement editor in doc.FindAll(TreeScope.Descendants,EditorFilter)){
     var info=editor.Current;
     if(!info.IsOffscreen&&(info.ClassName??"").Split(' ').Contains("ProseMirror"))return true;
   }
   return false;
 }
 // Keep the command scoped to this native window even if another pane has keyboard focus.
 public static string StartNewChat(IntPtr h,Func<bool> valid,Func<bool> beforeInvoke=null){
   try{
     if(!valid())return "Window changed";
     var doc=Document(h);
     if(doc==null)return "Chat view unavailable";
     // Selecting New chat again should leave an unsent draft in place.
     if(HasNewComposer(doc))return null;
     var hide=Toggle(doc,"Hide sidebar");
     var show=Toggle(doc,"Show sidebar");
     bool expanded=hide!=null&&!hide.Current.IsOffscreen;
     bool collapsed=show!=null&&!show.Current.IsOffscreen;
     object action=null;
     foreach(AutomationElement btn in doc.FindAll(TreeScope.Descendants,NewChatButton)){
       if(btn.Current.IsOffscreen||!btn.Current.IsEnabled)continue;
       object pattern;
       if(!btn.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
       if(action!=null)return "Ambiguous new chat button";
       action=pattern;
     }
     if(action==null)return "New chat button unavailable";
     if(!valid())return "Window changed";
     if(beforeInvoke!=null&&!beforeInvoke())return Protected;
     ((InvokePattern)action).Invoke();
     var clock=Stopwatch.StartNew();
     while(valid()&&clock.ElapsedMilliseconds<4500){
       System.Threading.Thread.Sleep(100);
       try{
         if(!HasNewComposer(Document(h)))continue;
         // Codex may re-render the shell and change the sidebar when entering a new chat.
         System.Threading.Thread.Sleep(350);
         if(!valid())return "Window changed";
         var next=Document(h);
         if(!HasNewComposer(next))continue;
         if(expanded!=collapsed){
           var toggleBack=Toggle(next,expanded?"Show sidebar":"Hide sidebar");
           object toggleAction;
           if(toggleBack!=null&&!toggleBack.Current.IsOffscreen&&toggleBack.Current.IsEnabled&&
             toggleBack.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out toggleAction)&&valid()){
             if(expanded)((ExpandCollapsePattern)toggleAction).Expand();
             else ((ExpandCollapsePattern)toggleAction).Collapse();
           }
         }
         return null;
       }
       catch(ElementNotAvailableException){}
     }
     return "New chat not confirmed";
   }catch(Exception){return "New chat unavailable";}
 }
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int cmd);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 public static bool OpenWindow(IntPtr source,Func<bool> stillNeeded){
   ExpandCollapsePattern menu=null;
   try{
     if(!stillNeeded())return false;
     if(IsIconic(source))ShowWindowAsync(source,9);
     SetForegroundWindow(source);
     System.Threading.Thread.Sleep(180);
     var root=AutomationElement.FromHandle(source);
     var file=root.FindFirst(TreeScope.Descendants,new AndCondition(
       new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem),
       Names("File","文件","檔案","文件(&F)","檔案(&F)")));
     if(file==null||!stillNeeded())return false;
     menu=(ExpandCollapsePattern)file.GetCurrentPattern(ExpandCollapsePattern.Pattern);
     menu.Expand();
     for(int i=0;i<24&&stillNeeded();i++){
       System.Threading.Thread.Sleep(125);
       var item=root.FindFirst(TreeScope.Descendants,new AndCondition(
         new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuItem),
         Names("New Window","新建窗口","新窗口","新視窗","新增視窗")));
       object action;
       if(item==null||item.Current.IsOffscreen||!item.Current.IsEnabled||!item.TryGetCurrentPattern(InvokePattern.Pattern,out action))continue;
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
   var start=history.FindFirst(TreeScope.Descendants,RowFilter)??history;
   for(var node=start;node!=null;node=TreeWalker.RawViewWalker.GetParent(node)){
     object scroll;
     if(node.TryGetCurrentPattern(ScrollPattern.Pattern,out scroll)&&((ScrollPattern)scroll).Current.VerticallyScrollable)
       return (ScrollPattern)scroll;
     if(Automation.Compare(node,history))break;
   }
   return null;
 }
 // A modern list item owns a primary chat button and extra actions (including
 // Archive). Only the primary button can ever be the activation target.
 static List<AutomationElement> Matches(AutomationElement history,string wanted){
   var found=new List<AutomationElement>();
   var names=Names(wanted,"Unread"+wanted,"未读"+wanted,"未讀"+wanted,
                   "Unread "+wanted,"未读 "+wanted,"未讀 "+wanted);
   // A narrow pane may append an ellipsized second copy of a long title
   // to the list item's name. Its primary button still has the full title.
   foreach(AutomationElement primary in history.FindAll(TreeScope.Descendants,new AndCondition(new OrCondition(LegacyRow,RowButton),names))){
     if(primary.Current.ControlType==ControlType.Button){
       if(!IsPrimary(primary.Current.ClassName))continue;
       var row=TreeWalker.RawViewWalker.GetParent(primary);
       if(row==null||row.Current.ControlType!=ControlType.ListItem)continue;
       var first=row.FindFirst(TreeScope.Children,RowButton);
       if(first==null||!Automation.Compare(first,primary))continue;
     }
     if(RowTitle(primary.Current.Name)!=wanted)continue;
     found.Add(primary);
   }
   return found;
 }
 static bool IsPrimary(string css){
   return (css??"").Split(' ').Contains("sidebar-item");
 }
 static bool InView(AutomationElement item,AutomationElement history){
   var pos=item.Current.BoundingRectangle;
   var bounds=history.Current.BoundingRectangle;
   return !item.Current.IsOffscreen&&!pos.IsEmpty&&pos.Height>0&&pos.Top+pos.Height/2>=bounds.Top&&pos.Top+pos.Height/2<bounds.Bottom;
 }
 static bool Reveal(AutomationElement item,AutomationElement history,Func<bool> valid){
   if(InView(item,history))return true;
   object scroll;
   if(!item.TryGetCurrentPattern(ScrollItemPattern.Pattern,out scroll)){
     var parent=TreeWalker.RawViewWalker.GetParent(item);
     if(parent==null||parent.Current.ControlType!=ControlType.ListItem||
        !parent.TryGetCurrentPattern(ScrollItemPattern.Pattern,out scroll))return false;
   }
   if(!valid())return false;
   ((ScrollItemPattern)scroll).ScrollIntoView();
   return true;
 }
 public const string Duplicate="Duplicate chat title - use sidebar";
 public const string Missing="Chat unavailable in sidebar";
 static bool Confirm(AutomationElement doc,string wanted){
   return doc!=null&&doc.Current.Name==wanted&&doc.FindFirst(TreeScope.Descendants,ToolbarFilter)!=null;
 }
 static string Verify(AutomationElement doc,string wanted){
   var list=doc.FindFirst(TreeScope.Descendants,HistoryFilter);
   if(list!=null&&Matches(list,wanted).Count>1)return Duplicate;
   return Confirm(doc,wanted)?null:"Chat switch not confirmed";
 }
 public const string Protected="Keep current pane";
 // Never archive text or send keys. The automatic path only needs an empty
 // composer check. Avoid treating an unavailable editor as an empty one.
 static bool EmptyEditor(AutomationElement doc){
   if(doc==null)return false;
   bool seen=false;
   foreach(AutomationElement e in doc.FindAll(TreeScope.Descendants,EditorFilter)){
     var info=e.Current;
     if(info.IsOffscreen||!(info.ClassName??"").Split(' ').Contains("ProseMirror"))continue;
     object value;
     if(seen||!e.TryGetCurrentPattern(TextPattern.Pattern,out value))return false;
     var range=((TextPattern)value).DocumentRange;
     if(!String.IsNullOrWhiteSpace(range.GetText(32))||range.GetChildren().Length>0)return false;
     seen=true;
   }
   return seen;
 }
 public static string Resume(IntPtr h,string wanted,Func<bool> valid){
   bool blank=String.IsNullOrEmpty(wanted);
   var watch=Stopwatch.StartNew();
   string prior=null;
   try{
     while(valid()&&watch.ElapsedMilliseconds<45000){
       System.Threading.Thread.Sleep(190);
       try{
         var doc=Document(h);
         if(doc==null)continue;
         var title=doc.Current.Name;
         bool newPage=HasNewComposer(doc);
         if(blank&&newPage)return null;
         if(!blank&&title==wanted&&Confirm(doc,wanted))return Verify(doc,wanted);
         if(!newPage&&(!IsTitle(title)||!Confirm(doc,title)))continue;
         if(prior==null){prior=title;continue;}
         if(title!=prior)return Protected;
         // Give Codex time to mount the existing chat and any pending draft.
         if(watch.ElapsedMilliseconds<1000)continue;
         Func<bool> safe=delegate{
           if(!valid())return false;
           var now=Document(h);
           return now!=null&&now.Current.Name==prior&&EmptyEditor(now)&&valid();
         };
         if(!safe()){
           if(watch.ElapsedMilliseconds<2600)continue;
           return Protected;
         }
         return blank?StartNewChat(h,valid,safe):Switch(h,wanted,valid,safe);
       }catch(ElementNotAvailableException){}catch(COMException){}
     }
     return valid()?"Chat view unavailable":"Window changed";
   }catch(Exception){return Protected;}
 }
 public static string Switch(IntPtr h,string wanted,Func<bool> valid,Func<bool> beforeInvoke=null){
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
         // Chromium exposes offscreen list items even without a ScrollPattern
         // on the sidebar. Scroll the item, then reacquire it after rendering.
         if(!Reveal(hits[0],history,valid))continue;
         System.Threading.Thread.Sleep(195);
         if(!valid())return "Window changed";
         doc=Document(h);
         if(doc==null)continue;
         history=doc.FindFirst(TreeScope.Descendants,HistoryFilter);
         if(history==null)continue;
         hits=Matches(history,wanted);
         if(hits.Count>1)return Duplicate;
         if(hits.Count==0)continue;
         var row=hits[0];
         object pattern;
         if(!InView(row,history)||!row.Current.IsEnabled||!row.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
         if(!valid()||RowTitle(row.Current.Name)!=wanted)continue;
         if(beforeInvoke!=null&&!beforeInvoke())return Protected;
         ((InvokePattern)pattern).Invoke();
         invoked=true;break;
       }catch(ElementNotAvailableException){}catch(System.Runtime.InteropServices.COMException){}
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
 // The cold-start script and the top menu share matching, scrolling and verification.
 public static string SwitchStartup(int handle,string wanted,bool closeSidebar){
   var hwnd=new IntPtr(handle);
   int pid=AutomationElement.FromHandle(hwnd).Current.ProcessId;
   using(var app=Process.GetProcessById(pid)){
     if(app.ProcessName!="ChatGPT")return "Window changed";
     Func<bool> valid=delegate{
       try{return !app.HasExited&&AutomationElement.FromHandle(hwnd).Current.ProcessId==pid;}
       catch(Exception){return false;}
     };
     try{return Switch(hwnd,wanted,valid);}
     finally{
       if(closeSidebar&&valid())try{
         var hide=Toggle(Document(hwnd),"Hide sidebar");
         if(hide!=null)((ExpandCollapsePattern)hide.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
       }catch(Exception){}
     }
   }
 }
 public static string[] ReadNames(AutomationElement history){
   var cache=new CacheRequest{TreeScope=TreeScope.Element|TreeScope.Children,AutomationElementMode=AutomationElementMode.None};
   cache.Add(AutomationElement.NameProperty);
   cache.Add(AutomationElement.ControlTypeProperty);
   cache.Add(AutomationElement.ClassNameProperty);
   cache.Add(AutomationElement.IsInvokePatternAvailableProperty);
   using(cache.Activate()){
     var titles=new List<string>();
     foreach(AutomationElement row in history.FindAll(TreeScope.Descendants,RowFilter)){
       AutomationElement primary=row;
       if(row.Cached.ControlType==ControlType.ListItem){
         primary=row.CachedChildren.Cast<AutomationElement>().FirstOrDefault(x=>
           x.Cached.ControlType==ControlType.Button&&(bool)x.GetCachedPropertyValue(AutomationElement.IsInvokePatternAvailableProperty));
         if(primary==null||!IsPrimary(primary.Cached.ClassName))continue;
       }
       string title=RowTitle(primary.Cached.Name);
       if(IsTitle(title)&&title.IndexOfAny(new[]{'/','\\'})<0)titles.Add(title);
     }
     return titles.Distinct().ToArray();
   }
 }
 public void Read(IntPtr window){
   Title=null;History=null;IsNewChat=false;
   try{
     if(document==null)document=AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,DocumentFilter);
     if(document==null)return;
     Title=document.Current.Name;
     IsNewChat=HasNewComposer(document);
     if(Title!=verifiedTitle&&IsTitle(Title))
       verifiedTitle=document.FindFirst(TreeScope.Descendants,ToolbarFilter)!=null?Title:null;
     if(toggle==null)toggle=document.FindFirst(TreeScope.Descendants,SidebarFilter);
     if(toggle==null||!Hide.Contains(toggle.Current.Name)){nextRead=0;return;}
     long now=Stopwatch.GetTimestamp();
     if(now<nextRead&&previous==Title)return;
     var history=document.FindFirst(TreeScope.Descendants,HistoryFilter);
     if(history==null)return;
     History=ReadNames(history);
     nextRead=now+Stopwatch.Frequency*4;previous=Title;
   }catch(Exception){document=null;toggle=null;nextRead=0;verifiedTitle=null;}
 }
}
class MatrixCombo:ComboBox {
 public MatrixCombo(){
   FlatStyle=FlatStyle.Flat;
   BackColor=Color.FromArgb(10,25,17);ForeColor=Color.FromArgb(179,237,197);
   DrawMode=DrawMode.OwnerDrawFixed;
 }
 protected override void OnFontChanged(EventArgs e){
   base.OnFontChanged(e);
   ItemHeight=Math.Max(20,Font.Height+4);
 }
 protected override void OnDrawItem(DrawItemEventArgs e){
   if(e.Index<0||e.Index>=Items.Count)return;
   bool hot=(e.State&DrawItemState.Selected)!=0&&(e.State&DrawItemState.ComboBoxEdit)==0;
   using(var bg=new SolidBrush(hot?Color.FromArgb(28,92,58):BackColor))e.Graphics.FillRectangle(bg,e.Bounds);
   var r=e.Bounds;r.X+=5;r.Width-=8;
   TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,r,hot?Color.FromArgb(224,255,235):ForeColor,
     TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
 }
 protected override void WndProc(ref Message m){
   base.WndProc(ref m);
   if(m.Msg!=0xf||!IsHandleCreated||ClientSize.Width<35)return;
   using(var g=Graphics.FromHwnd(Handle)){
     int w=ClientSize.Width,h=ClientSize.Height,aw=SystemInformation.VerticalScrollBarWidth+4;
     using(var fill=new SolidBrush(Color.FromArgb(15,40,27)))g.FillRectangle(fill,w-aw,0,aw,h);
     using(var line=new Pen(Focused?Color.FromArgb(74,187,124):Color.FromArgb(33,72,49)))g.DrawRectangle(line,0,0,w-1,h-1);
     int x=w-aw/2,y=h/2,d=Math.Max(4,aw/6);
     using(var pen=new Pen(Color.FromArgb(142,216,171),Math.Max(1,aw/16)))
       g.DrawLines(pen,new[]{new Point(x-d,y-d/2),new Point(x,y+d/2),new Point(x+d,y-d/2)});
   }
 }
}
sealed class PaneMenu:MatrixCombo {
 public bool Busy;
 public Action<string> Choose;
 public Action<string> ResumeLast;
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
 [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
 static void ThemeCaption(Form f){
   if(SystemInformation.HighContrast)return;
   int dark=1,edge=ColorTranslator.ToWin32(Color.FromArgb(29,67,43)),
       title=ColorTranslator.ToWin32(Color.FromArgb(5,14,9)),ink=ColorTranslator.ToWin32(Color.FromArgb(169,235,186));
   DwmSetWindowAttribute(f.Handle,20,ref dark,4);
   DwmSetWindowAttribute(f.Handle,34,ref edge,4);
   DwmSetWindowAttribute(f.Handle,35,ref title,4);
   DwmSetWindowAttribute(f.Handle,36,ref ink,4);
 }
 static Form Guide(Icon icon){
   var page=new Form{Text="Codex Columns   ·   "+L("Quick guide","使用指南","使用指南"),Icon=icon,
     BackColor=Color.FromArgb(5,14,9),ForeColor=Color.FromArgb(174,218,191),StartPosition=FormStartPosition.CenterParent,
     ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,KeyPreview=true,FormBorderStyle=FormBorderStyle.FixedDialog};
   page.HandleCreated+=delegate{ThemeCaption(page);};
   page.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.KeyCode==Keys.Escape)page.Close();};
   var titleFont=new Font("Segoe UI",15,FontStyle.Bold);
   var headingFont=new Font("Segoe UI",10,FontStyle.Bold);
   var bodyFont=new Font("Segoe UI",10);
   page.Disposed+=delegate{titleFont.Dispose();headingFont.Dispose();bodyFont.Dispose();};
   var area=Screen.FromPoint(Cursor.Position).WorkingArea;
   int unit=Math.Max(14,bodyFont.Height),pad=unit,width=Math.Min(unit*32,area.Width-4*pad);
   var body=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=page.BackColor};
   page.Controls.Add(body);
   int top=pad;
   Action<string,Font,Color,int> label=delegate(string s,Font font,Color color,int space){
     int w=width-2*pad-SystemInformation.VerticalScrollBarWidth;
     var l=new Label{Text=s,AutoSize=false,UseMnemonic=false,Font=font,ForeColor=color,Left=pad,Top=top,Width=w};
     l.Height=l.GetPreferredSize(new Size(w,0)).Height+3;
     body.Controls.Add(l);top+=l.Height+space;
   };
   label(L("Get started with Columns","快速上手 Columns","快速上手 Columns"),titleFont,Color.FromArgb(193,255,210),unit/2);
   Action<string,string> section=delegate(string name,string explanation){
     label(name,headingFont,Color.FromArgb(111,230,160),3);
     label(explanation,bodyFont,page.ForeColor,unit*2/3);
   };
   section(L("Arrange your windows","调整分栏","調整分欄"),
     L("Choose Single, Split or Triple. Drag a divider to resize the panes. Closing Columns detaches the Codex windows and keeps them open.",
       "选择单栏、双栏或三栏，拖动分隔线调整宽度。关闭 Columns 后，原来的 Codex 窗口会独立显示。",
       "選擇單欄、雙欄或三欄，拖曳分隔線調整寬度。關閉 Columns 後，原本的 Codex 視窗會獨立顯示。"));
   section(L("Switch chats","切换会话","切換對話"),
     L("Pick a title above a pane or choose ＋ New chat. The title follows changes in the Codex sidebar. For duplicate titles, use the sidebar.",
       "在每栏上方选择会话或「＋ 新聊天」。从 Codex 侧栏切换时，顶部标题也会更新。遇到同名会话，请从侧栏选择。",
       "在每欄上方選取對話或「＋ 新對話」。從 Codex 側邊欄切換時，上方標題也會更新。同名對話請從側邊欄選取。"));
   section(L("Save a workspace","保存工作区","儲存工作區"),
     L("Type a name in the workspace box and click Save. Select a name and click Load to restore its layout and chats. Delete removes only that saved layout and its chat references.",
       "在工作区框输入名称后点「保存」。选中名称后点「还原」，即可恢复布局和会话。「删除」只移除工作区记录，会话仍保留。",
       "在工作區欄位輸入名稱後按「儲存」。選取名稱後按「還原」，即可恢復配置與對話。「刪除」只移除工作區紀錄，對話仍保留。"));
   section(L("Resume automatically","自动恢复","自動還原"),
     L("Columns remembers your last layout and chat titles separately from named workspaces. It does not save message text or drafts.",
       "上次实际使用的布局和会话标题会单独保存在本机。无需点「保存」，不会覆盖命名工作区，也不记录消息正文或草稿。",
       "上次使用的配置與對話標題會另外儲存在本機。無須按「儲存」，不會覆寫命名工作區，也不會記錄訊息內容或草稿。"));
   section(L("After switching accounts","切换账号后","切換帳號後"),
     L("Keep Columns open while you sign in. It waits for a chat window, then reconnects. If a chat is missing, check the current account and sidebar, then click Retry in that pane.",
       "登录期间保持 Columns 开启。进入聊天界面后会自动重连。若某栏找不到会话，请核对当前账号和侧栏，再点该栏的「重试」。",
       "登入期間保持 Columns 開啟。進入對話畫面後會自動重新連線。若某欄找不到對話，請核對目前帳號與側邊欄，再按該欄的「重試」。"));
   var close=new Button{Text=L("Close","关闭","關閉"),FlatStyle=FlatStyle.Flat,Font=bodyFont,BackColor=Color.FromArgb(24,72,48),
     ForeColor=page.ForeColor,Width=unit*5,Height=unit*2,Left=pad,Top=top};
   close.FlatAppearance.BorderColor=Color.FromArgb(44,104,72);
   close.Click+=delegate{page.Close();};page.CancelButton=close;body.Controls.Add(close);
   body.AutoScrollMinSize=new Size(0,close.Bottom+pad);
   page.ClientSize=new Size(width,Math.Min(close.Bottom+pad,area.Height-4*pad));
   return page;
 }
 enum Result { None, Checking, Confirmed, Missing, Duplicate, Detached, Reconnected, Unconfirmed, Changed, Kept }
 static Result Outcome(string error,bool attached){
   if(!attached||error=="Window changed")return Result.Detached;
   if(error==null)return Result.Confirmed;
   if(error==ChatReader.Missing)return Result.Missing;
   if(error==ChatReader.Duplicate)return Result.Duplicate;
   if(error==ChatReader.Protected)return Result.Kept;
   return Result.Unconfirmed;
 }
 static string Caption(Result state){
   switch(state){
     case Result.Checking:return L("Checking…","正在核对…","正在確認…");
     case Result.Confirmed:return L("Title confirmed","标题已确认","標題已確認");
     case Result.Duplicate:return L("Duplicate title · choose in sidebar","同名，请从侧栏选择","同名，請從側邊欄選取");
     case Result.Missing:return L("Chat not found in sidebar","侧栏中未找到会话","側邊欄中找不到對話");
     case Result.Detached:return L("Disconnected · reopen this pane","窗口断开，请先补开","視窗已中斷，請先重新開啟");
     case Result.Reconnected:return L("Window reconnected · retry chat","窗口已重连，请重试会话","視窗已重新連線，請重試對話");
     case Result.Changed:return L("Chat changed","会话已变更","對話已變更");
     case Result.Kept:return L("Current chat kept · check draft","保留当前会话，请检查草稿","保留目前對話，請檢查草稿");
     case Result.Unconfirmed:return L("Not confirmed · check the chat","未确认，请检查会话","未確認，請檢查對話");
     default:return "";
   }
 }
 sealed class PaneResult {
   public string Target;
   public Result State;
   public Action Render;
   public bool Retryable { get{return State==Result.Missing||State==Result.Unconfirmed||State==Result.Reconnected||State==Result.Changed||State==Result.Kept;} }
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
 // A session is not a named workspace. Null means no reliable reading yet,
 // an empty string means a verified New chat page. Never persist a draft.
 const string SessionFile="last-session.txt";
 const string SessionTag="Columns/session/1";
 static Workspace ReadSession(string path){
   try{
     if(!File.Exists(path)||new FileInfo(path).Length>65536)return null;
     string[] lines=File.ReadAllLines(path);
     if(lines.Length!=1)return null;
     var item=Workspace.Parse(lines[0]);
     if(item==null||item.Name!=SessionTag||item.Pack()!=lines[0])return null;
     if(item.Chats.Any(x=>x.Length>0&&(!ChatReader.IsTitle(x)||x.IndexOf('\0')>=0)))return null;
     return item;
   }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 readonly string[] remembered=new string[3],failedAt=new string[3];
 readonly bool[] keeping=new bool[3];
 readonly int[] newReads=new int[3];
 void Remember(int i,string title,bool confirmed){
   if(title==null)return;
   if(keeping[i]&&!confirmed&&title!=remembered[i]){
     if(failedAt[i]==null)failedAt[i]=title;
     if(title==failedAt[i])return;
   }
   if(!confirmed&&title.Length==0&&++newReads[i]<2)return;
   newReads[i]=0;keeping[i]=false;failedAt[i]=null;
   remembered[i]=title;
 }
 Workspace Snapshot(int count,SplitContainer a,SplitContainer b){
   if(count<1||count>3||remembered.Take(count).Any(s=>s==null))return null;
   return new Workspace{Name=SessionTag,Count=count,Left=count>1?Ratio(a):5000,
     Middle=count>2?Ratio(b):5000,Chats=remembered.Select((s,i)=>i<count?s:"").ToArray()};
 }
 string lastSaved,pending;
 void Checkpoint(string path,int count,SplitContainer a,SplitContainer b,bool flush){
   if(WindowState==FormWindowState.Minimized||(!flush&&menus.Any(x=>x!=null&&x.Busy)))return;
   var item=Snapshot(count,a,b);
   if(item==null)return;
   string data=item.Pack();
   if(lastSaved==data){pending=null;return;}
   if(!flush&&pending!=data){pending=data;return;}
   try{Store(path,new[]{item});lastSaved=data;pending=null;}
   catch(Exception ex){
     if(!(ex is IOException||ex is UnauthorizedAccessException))throw;
     Text=L("Could not save last session","无法保存上次会话","無法儲存上次工作階段");
   }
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
 static int OwnerPid(IntPtr h){
   int pid;return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out pid)!=0?pid:0;
 }
 static string ProcessPath(int pid){
   try{using(var proc=Process.GetProcessById(pid))return proc.MainModule.FileName;}
   catch(Exception){return null;}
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
 [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string title);
 IntPtr[] views=new IntPtr[3];
 readonly PaneMenu[] menus=new PaneMenu[3];
 readonly string[] current=new string[3];
 readonly bool[] onNewChat=new bool[3];
 string[] names=File.Exists("names.txt")?File.ReadAllLines("names.txt").Where(ChatReader.IsTitle).Distinct().ToArray():new string[0];
 int generation;
 void RefreshMenus(){
   var options=names.Concat(current.Where(ChatReader.IsTitle)).Distinct().ToArray();
   var command=L("＋ New chat","＋ 新聊天","＋ 新對話");
   for(int i=0;i<menus.Length;i++){
     var box=menus[i];
     if(box==null||!box.Enabled||box.DroppedDown||box.Busy)continue;
     if(box.Items.Count==0||!Equals(box.Items[0],command)||!box.Items.Cast<string>().Skip(1).SequenceEqual(options)){
       box.BeginUpdate();
       try{box.Items.Clear();box.Items.Add(command);box.Items.AddRange(options);}
       finally{box.EndUpdate();}
     }
     int selected=Array.IndexOf(options,current[i]);
     if(selected>=0)selected++;
     else if(onNewChat[i])selected=0;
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
 // Only reconstitute the whole workspace when ALL previous windows are gone.
 // A user closing one pane still has the ordinary per-pane reopen button.
 string desktopPath;
 bool recovering,probing;
 int replacementPid,epoch;
 IntPtr primaryWindow;
 readonly bool[] needsResume=new bool[3];
 readonly int[] openAttempts=new int[3];
 readonly IntPtr[] pendingWindow=new IntPtr[3];
 readonly Stopwatch recoveryClock=Stopwatch.StartNew();
 long nextProbe,nextOpen;
 int probeCursor;
 bool Attached(IntPtr h){return h!=IntPtr.Zero&&GetParent(h)==Handle&&Valid(h);}
 void BeginRecovery(){
   recovering=true;replacementPid=0;primaryWindow=IntPtr.Zero;epoch++;sequence++;opening=-1;invoked=false;
   probing=false;probeCursor=0;nextProbe=nextOpen=0;
   Array.Clear(pendingWindow,0,3);Array.Clear(openAttempts,0,3);
   for(int n=0;n<3;n++)needsResume[n]=true;
   recoveryClock.Restart();
 }
 bool Eligible(IntPtr h){
   if(h==IntPtr.Zero||!IsWindowVisible(h)||GetParent(h)!=IntPtr.Zero||views.Contains(h))return false;
   int id=OwnerPid(h);
   return id!=0&&(replacementPid==0||id==replacementPid)&&Valid(h)&&desktopPath!=null&&
     String.Equals(ProcessPath(id),desktopPath,StringComparison.OrdinalIgnoreCase);
 }
 // Do not take login windows. A normal chat toolbar or a new-chat editor
 // must be present. UIA can block while Electron starts, so probe off-thread.
 void ScanForDesktop(){
   if(probing||pendingWindow.Any(x=>x!=IntPtr.Zero)||closing||WindowState==FormWindowState.Minimized)return;
   long now=recoveryClock.ElapsedMilliseconds;
   if(now<nextProbe)return;
   nextProbe=now+700;
   var available=AppWindows(replacementPid).Where(Eligible).ToArray();
   if(available.Length==0)return;
   // The main window is known to be ready. A new window that it opened
   // can be attached as soon as it exists, even while its DOM is loading.
   if(opening>=0&&invoked&&replacementPid!=0&&priorWindows!=null){
     var fresh=available.Where(x=>!priorWindows.Contains(x)).ToArray();
     if(fresh.Length==1){
       pendingWindow[opening]=fresh[0];nextOpen=now+1450;
       return;
     }
   }
   var candidate=available[probeCursor++%available.Length];
   int id=OwnerPid(candidate),round=epoch;
   probing=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object ignored){
     var info=new ChatReader();info.Read(candidate);
     try{BeginInvoke((Action)delegate{
       if(round!=epoch)return;
       probing=false;
       if(closing||!recovering||(!info.IsChat&&!info.IsNewChat)||!Eligible(candidate)||OwnerPid(candidate)!=id)return;
       int slot=-1;
       string title=info.IsChat?info.Title:"";
       for(int n=0;n<3;n++){
         if(!needsResume[n]||Attached(views[n])||menus[n]==null||!menus[n].Visible)continue;
         if(slot<0)slot=n;
         if(remembered[n]==title){slot=n;break;}
       }
       if(slot<0)return;
       if(opening>=0&&needsResume[opening])slot=opening;
       if(replacementPid==0)primaryWindow=candidate;
       replacementPid=id;pendingWindow[slot]=candidate;
       nextOpen=recoveryClock.ElapsedMilliseconds+1250;
     });}catch(InvalidOperationException){}
   });
 }
 void RestoreWhenReady(){
   if(!recovering||closing||probing||opening>=0)return;
   for(int i=0;i<3;i++)if(menus[i].Visible&&!Attached(views[i]))return;
   recovering=false;
   Text="Codex Columns";
   for(int i=0;i<3;i++){
     if(!needsResume[i]||!Attached(views[i]))continue;
     needsResume[i]=false;
     if(remembered[i]!=null)menus[i].ResumeLast(remembered[i]);
     else results[i].Set(Result.None,null);
   }
 }
 IEnumerable<IntPtr> AppWindows(int pid){
   IntPtr cand=IntPtr.Zero;
   while((cand=FindWindowEx(IntPtr.Zero,cand,"Chrome_WidgetWin_1","ChatGPT"))!=IntPtr.Zero){
     int current;GetWindowThreadProcessId(cand,out current);
     if(pid==0||current==pid)yield return cand;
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
 if(h!=IntPtr.Zero&&(!Valid(h)||GetParent(h)!=IntPtr.Zero))throw new Exception("Window unavailable");
 var panel=new Panel{Dock=DockStyle.Fill,BackColor=Color.Black};
 var box=new PaneMenu{Dock=DockStyle.Top,Font=new Font("Segoe UI",11),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(11,27,17),ForeColor=Color.LightGreen,AccessibleName="Chat "+(index+1)};
 menus[index]=box;RefreshMenus();
 var reader=new ChatReader();
 bool reading=false;
 int ticks=0,version=0,pid;
 var result=results[index];
 bool resumeRetry=false;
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
   if(result.Retryable&&!box.Busy&&box.Enabled&&panel.Visible){
     if(resumeRetry)box.ResumeLast(remembered[index]);else box.Choose(result.Target);
   }
 };
 dismiss.Click+=delegate{if(!box.Busy){keeping[index]=false;resumeRetry=false;result.Set(Result.None,null);}};
 pid=OwnerPid(h);
 if(desktopPath==null&&pid!=0)desktopPath=ProcessPath(pid);
 Action poll=delegate{
   if(reading||closing||needsResume[index]||!box.Enabled||box.Busy||box.DroppedDown||!panel.Visible||WindowState==FormWindowState.Minimized)return;
   IntPtr target=h;int start=version,session=generation;
   var source=reader;reading=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     source.Read(target);
     try{BeginInvoke((Action)delegate{
       reading=false;
       if(closing||needsResume[index]||target!=h||start!=version||session!=generation||GetParent(h)!=Handle)return;
       if(source.Title!=null){
         current[index]=source.IsChat?source.Title:null;
         onNewChat[index]=source.IsNewChat;
         if(source.IsChat||source.IsNewChat){
           Remember(index,source.IsNewChat?"":source.Title,false);
           if(resumeRetry&&!keeping[index]){resumeRetry=false;result.Set(Result.None,null);}
         }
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
   var source=recovering&&Attached(primaryWindow)&&IsWindowVisible(primaryWindow)?primaryWindow:
     views.FirstOrDefault(x=>Valid(x)&&GetParent(x)==owner&&IsWindowVisible(x));
   if(source==IntPtr.Zero){reopen.Text=L("Open Codex first","先打开 Codex","先開啟 Codex");return;}
   int sourcePid=OwnerPid(source);
   var existing=new HashSet<IntPtr>(AppWindows(sourcePid));
   priorWindows=existing;
   int token=++sequence;
   invoked=false;opening=index;openClock.Restart();
   reopen.Enabled=false;reopen.Text=L("Opening...","正在打开…","正在開啟…");
   var old=h;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     bool ok=ChatReader.OpenWindow(source,delegate{
       return opening==index&&sequence==token&&GetParent(source)==owner&&GetParent(old)!=owner&&
         !AppWindows(sourcePid).Any(x=>!existing.Contains(x)&&IsWindowVisible(x));
     });
     try{BeginInvoke((Action)delegate{
       if(closing||opening!=index||sequence!=token||h!=old)return;
       if(ok){invoked=true;openClock.Restart();}
       else{opening=-1;retry=true;nextOpen=recoveryClock.ElapsedMilliseconds+2200;}
     });}catch(InvalidOperationException){}
   });
 };
 Action<string,bool,bool,bool> navigate=delegate(string wanted,bool restoring,bool startNew,bool automatic){
   if(closing||box.Busy)return;
   if(!automatic)needsResume[index]=false;
   resumeRetry=false;keeping[index]=false;failedAt[index]=null;
   if(!restoring){workspace=null;result.Set(Result.None,null);}
   if(!startNew&&String.IsNullOrWhiteSpace(wanted)){result.Set(Result.None,null);return;}
   if(!box.Enabled||!Valid(h)||GetParent(h)!=Handle){
     result.Set(Result.Detached,wanted);return;
   }
   string label=startNew?L("New chat","新聊天","新對話"):wanted;
   if(automatic)result.Set(Result.None,null);
   else if(restoring)result.Set(Result.Checking,wanted);
   IntPtr original=h,owner=Handle;
   int request=++version;
   // Disabling a focused WinForms selector hands focus to a different pane.
   // Keep focus here and block only repeated commits in this selector.
   box.Busy=true;box.UseWaitCursor=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     Func<bool> valid=delegate{
       return !closing&&System.Threading.Volatile.Read(ref version)==request&&GetParent(original)==owner;
     };
     string error=automatic?ChatReader.Resume(original,wanted,valid):
        startNew?ChatReader.StartNewChat(original,valid):ChatReader.Switch(original,wanted,valid);
     try{BeginInvoke((Action)delegate{
       if(closing||original!=h||version!=request)return;
       box.Busy=false;box.UseWaitCursor=false;
       Result outcome=Outcome(error,Valid(original)&&GetParent(original)==owner);
       if(outcome==Result.Confirmed){
         current[index]=startNew?null:wanted;
         onNewChat[index]=startNew;
         Remember(index,startNew?"":wanted,true);
         if(!restoring){
           Text="Codex Columns";
           if(box.Focused&&!box.DroppedDown&&GetForegroundWindow()==owner&&GetParent(h)==owner)SetForegroundWindow(h);
         }
       }else if(startNew&&!automatic){
         Text="Codex Columns   |   "+L("Check New chat in pane ","请检查新聊天按钮，栏位 ","請檢查新增對話按鈕，欄位 ")+(index+1);
       }
       if(automatic){
         if(outcome!=Result.Confirmed){
           keeping[index]=true;resumeRetry=true;
           result.Set(outcome,label);
         }
       }else if(!startNew&&(restoring||outcome!=Result.Confirmed))result.Set(outcome,wanted);
       RefreshMenus();poll();
     });}catch(InvalidOperationException){}
   });
 };
 box.Choose=delegate(string wanted){navigate(wanted,true,false,false);};
 box.ResumeLast=delegate(string wanted){navigate(wanted,true,String.IsNullOrEmpty(wanted),true);};
 box.SelectionChangeCommitted+=delegate{
   // Index zero is an action, never a title in names.txt or a saved workspace.
   if(box.SelectedIndex==0)navigate(null,false,true,false);
   else if(box.SelectedIndex>0)navigate((string)box.SelectedItem,false,false,false);
 };
 Rectangle r=new Rectangle();int style=0,ex=0;
 restore+=delegate{if(!Valid(h)||GetParent(h)!=Handle)return;SetWindowLongPtr(h,-8,IntPtr.Zero);SetWindowLong(h,-20,ex);SetWindowLong(h,-16,style);SetWindowPos(h,IntPtr.Zero,r.X,r.Y,r.Width-r.X,r.Height-r.Y,0x74);};
 if(h!=IntPtr.Zero){
 ShowWindow(h,9);GetWindowRect(h,out r);style=GetWindowLong(h,-16);ex=GetWindowLong(h,-20);
 SetWindowLongPtr(h,-8,Handle);
 if(GetParent(h)!=Handle)throw new Exception("Cannot assign owner");
 SetWindowLong(h,-16,(style&0x3f30ffff)|unchecked((int)0x80000000));
 SetWindowLong(h,-20,ex&~0x40000);
 Brand(h);
 views[index]=h;
 }else box.Enabled=false;
 Rectangle last=r;bool hidden=false;
 Action size=delegate{
   if(closing||h==IntPtr.Zero||GetParent(h)!=Handle||WindowState==FormWindowState.Minimized)return;
   if(!panel.Visible){if(!hidden)ShowWindow(h,0);hidden=true;return;}
   if(IsIconic(h))ShowWindow(h,4);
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
   if(!Valid(h)||GetParent(h)!=Handle||OwnerPid(h)!=pid){
     if(!views.Any(Attached)&&(!recovering||(replacementPid!=0&&!AppWindows(replacementPid).Any())))
       BeginRecovery();
     if(box.Enabled){
       version++;reading=false;box.Busy=false;box.UseWaitCursor=false;
       result.Set(Result.Detached,result.Target??current[index]);current[index]=null;onNewChat[index]=false;
     }
     box.Enabled=false;box.SelectedIndex=-1;
     views[index]=IntPtr.Zero;
     if(recovering)needsResume[index]=true;
     if(needsResume[index]&&!recovering&&panel.Visible){
       recovering=true;nextOpen=recoveryClock.ElapsedMilliseconds+1000;
     }
     var next=IntPtr.Zero;
     if(recovering){
       if(!panel.Visible)return;
       if(pendingWindow[index]!=IntPtr.Zero){
         if(Eligible(pendingWindow[index]))next=pendingWindow[index];
         pendingWindow[index]=IntPtr.Zero;
       }
       if(next==IntPtr.Zero)ScanForDesktop();
     }else next=FindReplacement(pid,last,index);
     if(next==IntPtr.Zero){
       if(opening==index&&openClock.ElapsedMilliseconds>30000){opening=-1;retry=true;openAttempts[index]=3;}
       bool ready=views.Any(x=>Valid(x)&&GetParent(x)==Handle&&IsWindowVisible(x));
       reopen.Text=opening==index?L("Opening...","正在打开…","正在開啟…"):!ready?L("Open Codex first","先打开 Codex","先開啟 Codex"):retry?L("Retry opening window","重试打开窗口","重試開啟視窗"):L("Open new window","打开新窗口","開啟新視窗");
       reopen.Enabled=opening<0&&ready;reopen.Visible=true;center();
       if(recovering&&ready&&opening<0&&!probing&&openAttempts[index]<3&&
          !pendingWindow.Any(x=>x!=IntPtr.Zero)&&recoveryClock.ElapsedMilliseconds>=nextOpen&&
          WindowState!=FormWindowState.Minimized&&!AppWindows(replacementPid).Any(Eligible)){
         openAttempts[index]++;
         nextOpen=recoveryClock.ElapsedMilliseconds+2000;
         reopen.PerformClick();
       }
       Text="Codex Columns   |   "+L("Waiting for Codex windows","正在等待 Codex 窗口","正在等待 Codex 視窗");return;
     }
     h=next;pid=OwnerPid(h);views[index]=h;reader=new ChatReader();version++;generation++;
     ShowWindow(h,9);
     box.Busy=false;box.UseWaitCursor=false;
     current[index]=null;onNewChat[index]=false;RefreshMenus();
     GetWindowRect(h,out r);style=GetWindowLong(h,-16);ex=GetWindowLong(h,-20);
     SetWindowLongPtr(h,-8,Handle);
     if(GetParent(h)!=Handle){views[index]=IntPtr.Zero;return;}
     if(opening==index){opening=-1;invoked=false;}
     retry=false;reopen.Visible=false;
     SetWindowLong(h,-16,(style&0x3f30ffff)|unchecked((int)0x80000000));SetWindowLong(h,-20,ex&~0x40000);
     Brand(h);hidden=false;size();raise();box.Enabled=true;RefreshMenus();poll();
     if(Array.IndexOf(views,IntPtr.Zero)<0){
       try{File.WriteAllLines("handles.txt",Array.ConvertAll(views,x=>x.ToString()));}catch(IOException){}catch(UnauthorizedAccessException){}
       Text="Codex Columns";
     }
     if(recovering){result.Set(Result.None,null);RestoreWhenReady();}
     else if(result.Target!=null)result.Set(Result.Reconnected,result.Target);
     return;
   }
   if(recovering)RestoreWhenReady();
   if(WindowState==FormWindowState.Minimized)return;
   if(++ticks>=3){ticks=0;poll();}
   Rectangle bounds;GetWindowRect(h,out bounds);var pt=panel.PointToScreen(Point.Empty);
   if((panel.Visible&&IsIconic(h))||hidden==panel.Visible||bounds.X!=pt.X||bounds.Y!=pt.Y||bounds.Width-pt.X!=panel.Width||bounds.Height-pt.Y!=panel.Height)size();
 };
 timer.Start();BeginInvoke(raise);FormClosed+=delegate{timer.Dispose();};size();BeginInvoke(poll);
 }
 [STAThread]static void Main(){
 if(Array.IndexOf(Environment.GetCommandLineArgs(),"--has-session")>=0){
   Environment.ExitCode=ReadSession(SessionFile)==null?1:0;return;
 }
 SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
 var f=new Columns{Icon=new Icon("MatrixColumns.ico"),Text="Codex Columns",BackColor=Color.FromArgb(3,6,3),Width=1400,Height=820,WindowState=FormWindowState.Maximized};
 f.HandleCreated+=delegate{ThemeCaption(f);};
 var a=f.Split(f);var b=f.Split(a.Panel2);
 var bar=new FlowLayoutPanel{Dock=DockStyle.Top,BackColor=Color.FromArgb(3,6,3),Height=42,WrapContents=false};
 f.Controls.Add(bar);
 var buttons=new Button[3];
 bool test=Array.IndexOf(Environment.GetCommandLineArgs(),"--check")>=0;
 string config=test?"test-layout.txt":"layout.txt";
 int paneCount=3;
 Action<int> layout=delegate(int count){
   if(count<1||count>3)count=3;
   paneCount=count;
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
 var locale=new MatrixCombo{Width=118,DropDownStyle=ComboBoxStyle.DropDownList,Font=new Font("Segoe UI",10),AccessibleName="Language"};
 locale.Items.AddRange(new[]{"English","简体中文","繁體中文"});
 var select=new MatrixCombo{Width=180,MaxLength=64,Font=locale.Font,AccessibleName="Workspace",DropDownStyle=ComboBoxStyle.DropDown};
 select.Items.AddRange(list.ToArray());
 bar.Controls.Add(select);
 Func<Button> action=delegate{
   var button=new Button{FlatStyle=FlatStyle.Flat,Height=36,Width=80,Font=locale.Font,BackColor=Color.FromArgb(11,35,20),ForeColor=Color.LightGreen};
   button.ForeColor=Color.FromArgb(169,235,186);button.FlatAppearance.BorderColor=Color.FromArgb(37,80,54);
   button.FlatAppearance.MouseOverBackColor=Color.FromArgb(22,67,42);
   bar.Controls.Add(button);return button;
 };
 var save=action();var load=action();var remove=action();bar.Controls.Add(locale);
 bar.AutoScroll=true;
 var help=action();help.ForeColor=Color.FromArgb(95,231,180);
 help.Click+=delegate{using(var guide=Guide(f.Icon))guide.ShowDialog(f);};
 f.HelpRequested+=delegate(object sender,HelpEventArgs e){e.Handled=true;help.PerformClick();};
 var actions=buttons.Concat(new[]{save,load,remove,help}).ToArray();
 // WinForms wraps labels when fixed pixel widths meet large text or DPI.
 // Measure each localized caption with the actual button font and border.
 Action fitToolbar=delegate{
   bar.SuspendLayout();
   try{
     int height=36;
     foreach(var button in actions){
       Size text=TextRenderer.MeasureText(button.Text,button.Font,Size.Empty,
         TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
       button.Width=Math.Max(button==remove||button==save||button==load?80:95,text.Width+Math.Max(18,text.Height*2/3));
       height=Math.Max(height,text.Height+Math.Max(10,text.Height/3));
     }
     foreach(var button in actions)button.Height=height;
     var arrow=SystemInformation.VerticalScrollBarWidth+14;
     locale.Width=locale.Items.Cast<string>().Max(x=>TextRenderer.MeasureText(x,locale.Font).Width)+arrow;
     select.Width=Math.Max(160,TextRenderer.MeasureText("Workspace name",select.Font).Width+arrow);
     int row=Math.Max(height,Math.Max(select.PreferredHeight,locale.PreferredHeight));
     foreach(var ctl in bar.Controls.Cast<Control>()){
       int t=3+Math.Max(0,(row-ctl.Height)/2);
       ctl.Margin=new Padding(3,t,3,3);
     }
     bar.Height=row+6;
   }finally{bar.ResumeLayout(true);}
 };
 f.Shown+=delegate{fitToolbar();};
 bar.FontChanged+=delegate{fitToolbar();};
 int language=0;
 if(!test&&File.Exists("language.txt"))int.TryParse(File.ReadAllText("language.txt"),out language);
 locale.SelectedIndexChanged+=delegate{
   lang=locale.SelectedIndex;
   buttons[0].Text=L("1  Single","1  单栏","1  單欄");buttons[1].Text=L("2  Split","2  双栏","2  雙欄");buttons[2].Text=L("3  Triple","3  三栏","3  三欄");
   save.Text=L("Save","保存","儲存");load.Text=L("Load","还原","還原");remove.Text=L("Delete","删除","刪除");
   help.Text=L("?  Help","?  帮助","?  說明");
   f.hints.SetToolTip(help,L("Quick guide  ·  F1","使用指南  ·  F1","使用指南  ·  F1"));
   f.hints.SetToolTip(select,L("Type a workspace name, then Save","输入工作区名称后保存","輸入工作區名稱後儲存"));
   fitToolbar();
   select.AccessibleName=L("Workspace name","工作区名称","工作區名稱");
   f.RefreshMenus();
   f.Text="Codex Columns";
   foreach(var status in f.results)if(status.Render!=null)status.Render();
 };
 locale.SelectedIndex=language>=0&&language<=2?language:0;
 locale.SelectionChangeCommitted+=delegate{try{File.WriteAllText("language.txt",lang.ToString());}catch(IOException){}};
 Func<Workspace> selected=()=>list.FirstOrDefault(x=>String.Equals(x.Name,select.Text.Trim(),StringComparison.OrdinalIgnoreCase));
 Action<Workspace> applyLayout=delegate(Workspace item){
   layout(item.Count);f.PerformLayout();
   if(item.Count>1)ApplyRatio(a,item.Left);
   if(item.Count>2)ApplyRatio(b,item.Middle);
 };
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
   applyLayout(item);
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
     const string scratch="check-session.txt";
     string before=File.ReadAllText(spaces);
     if(f.Snapshot(3,a,b)!=null)Environment.Exit(19);
     f.Remember(0,"A",false);f.Remember(1,"B | 中文",false);f.Remember(2,"C",false);
     f.Checkpoint(scratch,3,a,b,true);
     var session=ReadSession(scratch);
     if(session==null||session.Count!=3||session.Chats[1]!="B | 中文")Environment.Exit(20);
     layout(1);applyLayout(session);
     if(paneCount!=3||Math.Abs(a.SplitterDistance-left)>1||Math.Abs(b.SplitterDistance-mid)>1)Environment.Exit(21);
     f.Remember(0,"Switched in sidebar",false);f.Remember(1,"",false);
     if(f.remembered[1]!="B | 中文")Environment.Exit(22);
     f.Remember(1,"",false);f.keeping[2]=true;f.Remember(2,"Fallback",false);
     f.Checkpoint(scratch,3,a,b,false);f.Checkpoint(scratch,3,a,b,false);
     if(!ReadSession(scratch).Chats.SequenceEqual(new[]{"Switched in sidebar","","C"}))Environment.Exit(23);
     f.Remember(2,"Alternate",false);
     if(f.remembered[2]!="Alternate"||File.ReadAllText(spaces)!=before)Environment.Exit(24);
     foreach(int n in new[]{1,2,3}){
       layout(n);f.Checkpoint(scratch,n,a,b,true);var saved=ReadSession(scratch);
       if(saved.Count!=n||saved.Chats.Skip(n).Any(s=>s!=""))Environment.Exit(25);
     }
     File.WriteAllText(scratch,"broken");
     if(ReadSession(scratch)!=null||ReadSession(spaces)!=null)Environment.Exit(26);
     File.Delete(scratch);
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
     // Keep the command separate from real titles and from workspace blanks.
     f.names=new[]{"First","Last"};
     f.current[0]=null;f.onNewChat[0]=true;
     f.current[1]="Last";f.current[2]="First";
     for(int i=0;i<3;i++)f.menus[i]=new PaneMenu();
     for(int i=0;i<3;i++){
       locale.SelectedIndex=i;
       foreach(var button in actions){
         if(button.Width<TextRenderer.MeasureText(button.Text,button.Font).Width+8||
            button.Height<TextRenderer.MeasureText(button.Text,button.Font).Height)Environment.Exit(18);
       }
       f.RefreshMenus();f.RefreshMenus();
       foreach(var m in f.menus){
         if(m.Items.Count!=3||!Equals(m.Items[0],L("＋ New chat","＋ 新聊天","＋ 新對話")))Environment.Exit(14);
       }
       if(f.menus[0].SelectedIndex!=0||f.menus[1].SelectedIndex!=2||f.menus[2].SelectedIndex!=1)Environment.Exit(15);
     }
     f.onNewChat[0]=false;f.RefreshMenus();
     if(f.menus[0].SelectedIndex!=-1||f.names.Length!=2||f.current[0]!=null)Environment.Exit(16);
     f.names=new string[0];Array.Clear(f.current,0,3);f.RefreshMenus();
     if(f.menus.Any(m=>m.Items.Count!=1))Environment.Exit(17);
     foreach(var m in f.menus)m.Dispose();
     f.Close();
   };Application.Run(f);return;
 }
 bool ready=false;
 var persist=new Timer{Interval=450};
 persist.Tick+=delegate{if(ready&&!f.closing)f.Checkpoint(SessionFile,paneCount,a,b,false);};
 f.Shown+=delegate{try{
 a.SplitterDistance=a.Width/3;b.SplitterDistance=b.Width/2;
 var ps=new[]{a.Panel1,b.Panel1,b.Panel2};
 var args=Environment.GetCommandLineArgs();
 bool reconnect=args.Length==3&&args[1]=="--reconnect";
 if(reconnect){
   int id=int.Parse(args[2]);
   using(var app=Process.GetProcessById(id)){
     if(app.ProcessName!="ChatGPT")throw new Exception("Not a Codex window");
     f.desktopPath=ProcessPath(id);
   }
   if(String.IsNullOrEmpty(f.desktopPath))throw new Exception("Cannot verify the desktop application");
   f.BeginRecovery();
   for(int i=0;i<3;i++)f.Attach(ps[i],IntPtr.Zero,i);
 }else{
   var ids=File.ReadAllLines("handles.txt");
   for(int i=0;i<3;i++)f.Attach(ps[i],new IntPtr(int.Parse(ids[i])),i);
 }
 var saved=ReadSession(SessionFile);
 if(saved==null){
   int count=3;if(File.Exists(config))int.TryParse(File.ReadAllText(config),out count);layout(count);
 }else{
   f.lastSaved=saved.Pack();
   applyLayout(saved);
   // Apply again after WinForms completes its initial DPI and panel layout.
   f.BeginInvoke((Action)delegate{
     if(f.closing||paneCount!=saved.Count)return;
     if(paneCount>1)ApplyRatio(a,saved.Left);
     if(paneCount>2)ApplyRatio(b,saved.Middle);
   });
   for(int i=0;i<saved.Count;i++){
     f.remembered[i]=saved.Chats[i];
     if(!reconnect)f.menus[i].ResumeLast(saved.Chats[i]);
   }
 }
 ready=true;persist.Start();
 }catch(Exception e){File.WriteAllText("error.log",e.Message);f.Close();}};
 f.FormClosing+=delegate{
   f.closing=true;f.opening=-1;persist.Stop();
   try{if(ready)f.Checkpoint(SessionFile,paneCount,a,b,true);}
   finally{f.restore();}
 };Application.Run(f);persist.Dispose();
 }
}

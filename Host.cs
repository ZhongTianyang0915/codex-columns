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

// Category labels and exact titles travel as a single in-memory snapshot.
sealed class ChatCatalog {
 readonly List<string> titles=new List<string>();
 readonly Dictionary<string,string> categories=new Dictionary<string,string>(StringComparer.Ordinal);
 string section;
 public int Length {get{return titles.Count;}}
 public string[] Titles {get{return titles.ToArray();}}
 public void Section(string label){
   section=String.IsNullOrWhiteSpace(label)?null:label.Replace('\r',' ').Replace('\n',' ').Trim();
 }
 public void Add(string title){
   if(!ChatReader.IsTitle(title)||categories.ContainsKey(title))return;
   titles.Add(title);categories.Add(title,section);
 }
 public string Category(string title){
   string value;return title!=null&&categories.TryGetValue(title,out value)?value:null;
 }
 public bool SameAs(ChatCatalog other){
   return other!=null&&titles.SequenceEqual(other.titles)&&titles.All(x=>Category(x)==other.Category(x));
 }
 public ChatCatalog Without(string omitted){
   var subset=new ChatCatalog();
   foreach(var title in titles)if(title!=omitted){subset.Section(Category(title));subset.Add(title);}
   return subset;
 }
}
// The requesting pane consumes only its own worker's snapshot.
static class NavigationList {
 [ThreadStatic] public static ChatCatalog Snapshot;
 public static ChatCatalog Take(){var result=Snapshot;Snapshot=null;return result;}
}
// Only a one-shot capture may open the sidebar. Normal status polls never do.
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
 static readonly Condition CatalogRows=new OrCondition(RowFilter,new AndCondition(
   new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),
   new PropertyCondition(AutomationElement.IsExpandCollapsePatternAvailableProperty,true)));
 AutomationElement document,toggle;
 long nextRead;
 string previous,verifiedTitle;
 public string Title;
 public bool IsNewChat;
 internal ChatCatalog History;
 public bool SignedOut;
 public string[] Signals;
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
 [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,int cmd);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 public static bool OpenWindow(IntPtr source,Func<bool> stillNeeded){
   ExpandCollapsePattern menu=null;
   try{
     if(!stillNeeded())return false;
     bool offscreen=IsIconic(source)||IsIconic(GetWindow(source,4))||!IsWindowVisible(source);
     if(!offscreen)SetForegroundWindow(source);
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
       if(item==null||(!offscreen&&item.Current.IsOffscreen)||!item.Current.IsEnabled||!item.TryGetCurrentPattern(InvokePattern.Pattern,out action))continue;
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
       if(OwningRow(primary)==null)continue;
     }
     if(RowTitle(primary.Current.Name)!=wanted)continue;
     found.Add(primary);
   }
   return found;
 }
 static bool IsPrimary(string css){
   var classes=(css??"").Split(' ');
   return classes.Contains("sidebar-item")&&!classes.Contains("group/folder-row")&&!classes.Contains("group/section-toggle");
 }
 // Recents can wrap the primary button in a group. Never activate a
 // secondary action, a folder or a heading that happens to have the title.
 static AutomationElement OwningRow(AutomationElement button){
   var tree=TreeWalker.ControlViewWalker;
   var parent=tree.GetParent(button);
   if(parent==null)return null;
   var row=parent;
   if(parent.Current.ControlType==ControlType.Group){
     row=tree.GetParent(parent);
     if(row==null||row.Current.ControlType!=ControlType.ListItem)return null;
     var firstGroup=tree.GetFirstChild(row);
     if(firstGroup==null||!Automation.Compare(firstGroup,parent))return null;
   }
   if(row.Current.ControlType!=ControlType.ListItem)return null;
   var first=parent.FindFirst(TreeScope.Children,RowButton);
   return first!=null&&Automation.Compare(first,button)?row:null;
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
     var parent=item.Current.ControlType==ControlType.Button?OwningRow(item):TreeWalker.RawViewWalker.GetParent(item);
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
 static string Verify(AutomationElement doc,string wanted,bool invokedUnique=false){
   if(!Confirm(doc,wanted))return "Chat switch not confirmed";
   var list=doc.FindFirst(TreeScope.Descendants,HistoryFilter);
   int count=list==null?0:Matches(list,wanted).Count;
   if(count>1)return Duplicate;
   return count==1||invokedUnique?null:"Already open by title";
 }
 public const string Protected="Keep current pane";
 // Never archive text or send keys. The automatic path only needs an empty
 // composer check. Avoid treating an unavailable editor as an empty one.
 static bool EmptySnapshot(string text,bool attachment){
   return !attachment&&text!=null&&text.Length<32&&String.IsNullOrWhiteSpace(text);
 }
 static readonly Condition ButtonType=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button);
 static readonly Condition VisibleButton=new AndCondition(ButtonType,
   new PropertyCondition(AutomationElement.IsOffscreenProperty,false));
 static readonly Condition SignedOutButtons=new AndCondition(VisibleButton,
   Names("Sign in","Log in","Log in with ChatGPT","Continue with ChatGPT","登录","登入","使用 ChatGPT 登录","使用 ChatGPT 登入"));
 static readonly Condition PendingControls=new AndCondition(VisibleButton,
   Names("Allow once","Approve once","Allow for this session","Approve for this session","Approve","Deny","Reject","Allow","Decline",
         "允许一次","允许本次","仅允许一次","批准","拒绝","允许","本次会话允许","允許一次","僅允許一次","核准","拒絕","允許",
         "Submit answers","Submit answer","Answer questions","Submit response","Next question","Skip question","Submit review",
         "提交回答","提交答案","回答问题","下一个问题","下一题","跳过问题","提交回覆","回答問題","下一題","略過問題"));
 static readonly Condition PanelButtons=new AndCondition(VisibleButton,new PropertyCondition(AutomationElement.IsEnabledProperty,true));
 static string[] ReadActions(AutomationElement doc){
   var items=new List<string>();
   var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
   cache.Add(AutomationElement.NameProperty);cache.Add(AutomationElement.ClassNameProperty);
   cache.Add(AutomationElement.IsEnabledProperty);
   // Only accept actionable prompts inside a composer, dialog or approval card.
   // A transcript, sidebar title or browser panel can contain the same words.
   foreach(AutomationElement b in doc.FindAll(TreeScope.Descendants,PendingControls)){
     if(!b.Current.IsEnabled||IsPrimary(b.Current.ClassName))continue;
     var node=b;
     for(int i=0;i<8&&node!=null;i++,node=TreeWalker.RawViewWalker.GetParent(node)){
       var m=node.Current;
       if(m.ControlType==ControlType.Document||m.ControlType==ControlType.ListItem)break;
       if(m.ControlType==ControlType.Window||System.Text.RegularExpressions.Regex.IsMatch(
          m.ClassName??"","composer|approval|user-input|userinput|question|permission-request|dialog|request-card",
          System.Text.RegularExpressions.RegexOptions.IgnoreCase)){
         items.Add(b.Current.Name);break;
       }
     }
   }
   AutomationElement edit=null;
   foreach(AutomationElement e in doc.FindAll(TreeScope.Descendants,EditorFilter)){
     if(e.Current.IsOffscreen||!(e.Current.ClassName??"").Split(' ').Contains("ProseMirror"))continue;
     if(edit!=null)return items.ToArray();
     edit=e;
   }
   if(edit==null)return items.ToArray();
   var body=TreeWalker.RawViewWalker.GetParent(edit);
   if(body==null)return items.ToArray();
   using(cache.Activate()){
     foreach(AutomationElement b in body.FindAll(TreeScope.Descendants,PanelButtons)){
       string cls=b.Cached.ClassName??"";
       if(cls.Contains("size-token-button-composer")||cls.Contains("h-token-button-composer"))
         items.Add(b.Cached.Name);
     }
   }
   return items.ToArray();
 }
 static bool HasAttachment(AutomationElement edit){
   var parent=TreeWalker.RawViewWalker.GetParent(edit);
   if(parent==null)return true;
   var area=TreeWalker.RawViewWalker.GetParent(parent)??parent;
   for(int depth=0;depth<4;depth++){
     var up=TreeWalker.RawViewWalker.GetParent(area);
     if(up==null||up.Current.ControlType==ControlType.Document)break;
     if(up.Current.BoundingRectangle.Height>Math.Max(420,parent.Current.BoundingRectangle.Height*3.5))break;
     area=up;
     if((area.Current.ClassName??"").Contains("ComposerChrome"))break;
   }
   var cache=new CacheRequest{TreeScope=TreeScope.Element,AutomationElementMode=AutomationElementMode.None};
   cache.Add(AutomationElement.NameProperty);cache.Add(AutomationElement.ClassNameProperty);
   using(cache.Activate()){
     foreach(AutomationElement e in area.FindAll(TreeScope.Descendants,VisibleButton)){
       var name=e.Cached.Name??"";
       string cls=e.Cached.ClassName??"";
       if(System.Text.RegularExpressions.Regex.IsMatch(name,@"^(Remove|Delete attachment|Cancel upload|Uploading|Detach|Remove file|Clear context|移除|删除附件|刪除附件|取消上傳|取消上传|正在上传|正在上傳|分离附件)",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
          ||cls.Contains("attachment")||cls.Contains("file-chip")||cls.Contains("pending-upload"))return true;
     }
   }
   return false;
 }
 static bool EmptyEditor(AutomationElement doc){
   if(doc==null)return false;
   bool seen=false;
   foreach(AutomationElement e in doc.FindAll(TreeScope.Descendants,EditorFilter)){
     var info=e.Current;
     if(info.IsOffscreen||!(info.ClassName??"").Split(' ').Contains("ProseMirror"))continue;
     object value;
     if(seen||!e.TryGetCurrentPattern(TextPattern.Pattern,out value))return false;
     var range=((TextPattern)value).DocumentRange;
     if(!EmptySnapshot(range.GetText(32),range.GetChildren().Length>0||HasAttachment(e)))return false;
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
     string startingTitle=doc.Current.Name;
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
         NavigationList.Snapshot=ReadCatalog(history);
         object pattern;
         if(!InView(row,history)||!row.Current.IsEnabled||!row.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))continue;
         if(!valid()||RowTitle(row.Current.Name)!=wanted)continue;
         if(doc.Current.Name!=startingTitle||doc.FindFirst(TreeScope.Descendants,SignedOutButtons)!=null)return Protected;
         if(beforeInvoke!=null&&!beforeInvoke())return Protected;
         if(!valid()||RowTitle(row.Current.Name)!=wanted||!InView(row,history))continue;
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
         string result=Verify(doc,wanted,true);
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
     try{var r=Switch(hwnd,wanted,valid);return r=="Already open by title"?null:r;}
     finally{
       if(closeSidebar&&valid())try{
         var hide=Toggle(Document(hwnd),"Hide sidebar");
         if(hide!=null)((ExpandCollapsePattern)hide.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
       }catch(Exception){}
     }
   }
 }
 public static string[] ReadNames(AutomationElement history){
   return ReadCatalog(history).Titles;
 }
 internal static ChatCatalog ReadCatalog(AutomationElement history){
   var cache=new CacheRequest{TreeScope=TreeScope.Subtree,AutomationElementMode=AutomationElementMode.None};
   cache.Add(AutomationElement.NameProperty);
   cache.Add(AutomationElement.ControlTypeProperty);
   cache.Add(AutomationElement.ClassNameProperty);
   cache.Add(AutomationElement.IsInvokePatternAvailableProperty);
   using(cache.Activate()){
     var catalog=new ChatCatalog();
     foreach(AutomationElement row in history.FindAll(TreeScope.Descendants,CatalogRows)){
       if(row.Cached.ControlType==ControlType.Button){
         if((row.Cached.ClassName??"").Split(' ').Contains("group/section-toggle"))
           catalog.Section(row.Cached.Name);
         continue;
       }
       AutomationElement primary=row;
       if(row.Cached.ControlType==ControlType.ListItem){
         var wrapper=row.CachedChildren.Cast<AutomationElement>().FirstOrDefault();
         var content=wrapper!=null&&wrapper.Cached.ControlType==ControlType.Group?wrapper:row;
         primary=content.CachedChildren.Cast<AutomationElement>().FirstOrDefault(x=>
           x.Cached.ControlType==ControlType.Button&&(bool)x.GetCachedPropertyValue(AutomationElement.IsInvokePatternAvailableProperty));
         if(primary==null||!IsPrimary(primary.Cached.ClassName))continue;
       }
       string title=RowTitle(primary.Cached.Name);
       if(title.IndexOfAny(new[]{'/','\\'})<0)catalog.Add(title);
     }
     return catalog;
   }
 }
 public static string[] CaptureNames(IntPtr h,Func<bool> valid){
   return CaptureNames(h,valid,false);
 }
 public static string[] CaptureNames(IntPtr h,Func<bool> valid,bool settle){
   var result=CaptureCatalog(h,valid,settle);
   return result==null?null:result.Titles;
 }
 internal static ChatCatalog CaptureCatalog(IntPtr h,Func<bool> valid,bool settle){
   AutomationElement openedToggle=null;
   try{
     var d=Document(h);
     if(d==null||!valid())return null;
     var show=Toggle(d,"Show sidebar");
     if(show!=null&&!show.Current.IsOffscreen&&valid()){
       ((ExpandCollapsePattern)show.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Expand();
        openedToggle=show;
     }
      ChatCatalog previousNames=null;
      for(int i=0;i<15&&valid();i++){
       System.Threading.Thread.Sleep(165);
       d=Document(h);if(d==null)continue;
       var list=d.FindFirst(TreeScope.Descendants,HistoryFilter);if(list==null)continue;
       var titles=ReadCatalog(list);
        if(titles.Length!=0&&(!settle||(i>=2&&titles.SameAs(previousNames))))return titles;
        if(i>=10&&(titles.Length>0||!settle))return titles;
        previousNames=titles;
     }
   }catch(Exception){}
   finally{
      if(openedToggle!=null)try{
        // On cancellation, touch only the very same control we expanded.
        var hide=valid()?Toggle(Document(h),"Hide sidebar"):openedToggle;
        if(hide!=null&&Hide.Contains(hide.Current.Name))
          ((ExpandCollapsePattern)hide.GetCurrentPattern(ExpandCollapsePattern.Pattern)).Collapse();
     }catch(Exception){}
   }
   return null;
 }
 public void Read(IntPtr window){
   Title=null;History=null;IsNewChat=false;SignedOut=false;Signals=null;
   try{
     if(document==null)document=AutomationElement.FromHandle(window).FindFirst(TreeScope.Descendants,DocumentFilter);
     if(document==null)return;
     Title=document.Current.Name;
     IsNewChat=HasNewComposer(document);
     verifiedTitle=IsTitle(Title)&&document.FindFirst(TreeScope.Descendants,ToolbarFilter)!=null?Title:null;
     if(!IsChat&&!IsNewChat){
       SignedOut=document.FindFirst(TreeScope.Descendants,SignedOutButtons)!=null;
       if(SignedOut){document=null;toggle=null;Title=null;return;}
     }
     Signals=ReadActions(document);
     if(document.Current.Name!=Title){Title=null;Signals=null;IsNewChat=false;return;}
     if(toggle==null)toggle=document.FindFirst(TreeScope.Descendants,SidebarFilter);
     if(toggle==null||!Hide.Contains(toggle.Current.Name)){nextRead=0;return;}
     long now=Stopwatch.GetTimestamp();
     if(now<nextRead&&previous==Title)return;
     var history=document.FindFirst(TreeScope.Descendants,HistoryFilter);
     if(history==null)return;
     History=ReadCatalog(history);
     nextRead=now+Stopwatch.Frequency*3;previous=Title;
   }catch(Exception){document=null;toggle=null;nextRead=0;verifiedTitle=null;Title=null;Signals=null;IsNewChat=false;}
 }
}
// One shared request per workspace. Only accessed on the UI thread.
sealed class SidebarLoad {
 long next,id,active;
 int attempts;
 public bool Pending {get;private set;}
 public void Arm(long now,bool enabled=true){
   Pending=enabled;active=0;attempts=0;next=now+1350;
 }
 public void Satisfied(){Pending=false;}
 public long Start(long now,bool ready,bool avoidForeground){
   if(!Pending||active!=0||!ready||now<next||(avoidForeground&&now-next<1400))return 0;
   attempts++;return active=++id;
 }
 public void Finished(long job,long now){
   if(job==0||active!=job)return;
   active=0;
   if(attempts>=3)Pending=false;
   else next=now+(attempts==1?2200:5200);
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
 // Keep the ComboBox items as exact chat titles. Category captions are a
 // second visual column; they never occupy a selectable row or a saved title.
 string[] groups=new string[0];
 int labelWidth;
 internal string GroupAt(int index){
   return index>0&&index<=groups.Length?groups[index-1]:null;
 }
 internal void SetGroups(string[] next){
   if(groups.SequenceEqual(next))return;
   groups=next;labelWidth=0;Invalidate();
 }
 protected override void OnFontChanged(EventArgs e){
   labelWidth=0;base.OnFontChanged(e);
 }
 protected override void OnDrawItem(DrawItemEventArgs e){
   string group=GroupAt(e.Index);
   bool edit=(e.State&DrawItemState.ComboBoxEdit)!=0;
   if(group==null||edit||e.Index>=Items.Count||e.Bounds.Width<110){
     base.OnDrawItem(e);return;
   }
   bool hot=(e.State&DrawItemState.Selected)!=0;
   var rect=e.Bounds;
   int pad=Math.Max(5,Font.Height/3);
   if(labelWidth==0)labelWidth=groups.Where(x=>x!=null).Distinct()
       .Select(x=>TextRenderer.MeasureText(e.Graphics,x,Font,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width)
       .DefaultIfEmpty(0).Max()+3*pad;
   int split=rect.Left+Math.Min(rect.Width*38/100,Math.Max(labelWidth,5*Font.Height));
   bool first=group!=GroupAt(e.Index-1);
   bool showLabel=first||rect.Top==0;
   var accent=hot?Color.FromArgb(198,255,225):Color.FromArgb(125,211,162);
   using(var fill=new SolidBrush(hot?Color.FromArgb(28,92,58):BackColor))e.Graphics.FillRectangle(fill,rect);
   if(!hot)using(var gutter=new SolidBrush(Color.FromArgb(16,42,30)))
       e.Graphics.FillRectangle(gutter,rect.Left,rect.Top,split-rect.Left,rect.Height);
   using(var divider=new Pen(hot?Color.FromArgb(82,149,112):Color.FromArgb(45,91,67))){
     e.Graphics.DrawLine(divider,split,rect.Top,split,rect.Bottom);
     if(first)e.Graphics.DrawLine(divider,rect.Left,rect.Top,rect.Right,rect.Top);
   }
   var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
   if(showLabel)TextRenderer.DrawText(e.Graphics,group,Font,
        new Rectangle(rect.Left+pad,rect.Top,split-rect.Left-2*pad,rect.Height),accent,flags);
   TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,
        new Rectangle(split+pad,rect.Top,rect.Right-split-pad-3,rect.Height),
        hot?Color.FromArgb(224,255,235):ForeColor,flags);
 }
 public bool Busy;
 public bool CanRefresh;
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
partial class Columns:Form {
 partial void StartQuota();
 partial void ClearQuota();
 partial void StopQuota();
 static int lang;
 static string L(string en,string cn,string tw){return lang==1?cn:lang==2?tw:en;}
 enum Live {Unknown,Ready,Running,Approval,Input,Ended,Offline,Opening,Restoring,Checking,Attention,Login,Refreshing}
 static Live ClassifyTask(string[] signals){
   if(signals==null)return Live.Unknown;
   var names=new HashSet<string>(signals,StringComparer.OrdinalIgnoreCase);
   if(names.Overlaps(new[]{"Allow once","Approve once","Allow for this session","Approve for this session","允许一次","仅允许一次","本次会话允许","允許一次","僅允許一次"})||
     (names.Overlaps(new[]{"Approve","Allow","允许","批准","核准","允許"})&&names.Overlaps(new[]{"Deny","Reject","Decline","拒绝","拒絕"})))return Live.Approval;
   if(names.Overlaps(new[]{"Submit answers","Submit answer","Answer questions","Submit response","Next question","Skip question","Submit review","提交回答","提交答案","回答问题","下一个问题","下一题","跳过问题","提交回覆","回答問題","下一題","略過問題"}))return Live.Input;
   if(names.Overlaps(new[]{"Stop","Stop generating","Stop response","Stop turn","Interrupt","停止","停止生成","停止回答","停止回覆","停止回复","中断","中斷"}))return Live.Running;
   if(names.Overlaps(new[]{"Start voice chat","Start new voice chat","Start voice mode","Send","Send message","Submit","Send prompt","开始语音聊天","开始新的语音聊天","开始语音对话","開始語音聊天","開始新的語音聊天","開始語音對話","发送","发送消息","傳送","送出","提交"}))return Live.Ready;
   return Live.Unknown;
 }
 static string LiveText(Live s){
   switch(s){
     case Live.Running:return L("Running","运行中","執行中");
     case Live.Ready:return L("Ready","就绪","就緒");
     case Live.Ended:return L("Ready ↑","已就绪 ↑","已就緒 ↑");
     case Live.Approval:return L("Approval","待授权","待核准");
     case Live.Input:return L("Needs input","待输入","待輸入");
     case Live.Offline:return L("Disconnected","已断开","已中斷");
     case Live.Opening:return L("Opening","开窗中","開啟中");
     case Live.Restoring:return L("Restoring","恢复中","還原中");
     case Live.Checking:return L("Checking","核对中","確認中");
     case Live.Refreshing:return L("Refreshing","刷新中","更新中");
     case Live.Attention:return L("Check pane","需检查","需檢查");
     case Live.Login:return L("Sign in","待登录","待登入");
     default:return L("Unknown","未知","未知");
   }
 }
 static Color LiveColor(Live s){
   switch(s){
     case Live.Running:return Color.FromArgb(95,243,158);
     case Live.Approval:return Color.FromArgb(255,179,95);
     case Live.Input:return Color.FromArgb(255,223,127);
     case Live.Ended:return Color.FromArgb(128,255,226);
     case Live.Ready:return Color.FromArgb(167,201,184);
     case Live.Offline:case Live.Attention:case Live.Login:return Color.FromArgb(255,143,135);
     case Live.Unknown:return Color.FromArgb(147,167,160);
     default:return Color.FromArgb(135,209,246);
   }
 }
 sealed class TaskCell:Button {
   public string Number,Label,Chat;
   public Color Tone;
   public bool Muted,FocusPane;
   public TaskCell(){
     DoubleBuffered=true;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
     Font=new Font("Segoe UI",9);Cursor=Cursors.Hand;UseMnemonic=false;
     TabStop=true;AccessibleRole=AccessibleRole.PushButton;
   }
   protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
   protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
   protected override void OnPaint(PaintEventArgs e){
     var g=e.Graphics;int w=Width,h=Height;
     var c=Muted?Color.FromArgb(147,170,157):Tone;
     if(w<20||h<12||Label==null){g.Clear(Color.FromArgb(9,24,16));return;}
     bool over=ClientRectangle.Contains(PointToClient(Cursor.Position));
     g.Clear(over?Color.FromArgb(25,54,37):FocusPane?Color.FromArgb(16,43,30):Color.FromArgb(9,24,16));
     using(var line=new Pen(Focused?Tone:Color.FromArgb(30,66,45)))g.DrawRectangle(line,0,0,w-1,h-1);
     int gap=Math.Max(5,h/5),r=Math.Max(6,h/5);
     g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
     using(var dot=new SolidBrush(c))g.FillEllipse(dot,gap,(h-r)/2,r,r);
     int x=gap*2+r;
     var flags=TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix;
     string text=Number+"  "+Label;
     if(TextRenderer.MeasureText(g,text,Font,Size.Empty,flags).Width>w-x-gap)text=Number+" "+Label;
     TextRenderer.DrawText(g,text,Font,new Rectangle(x,0,Math.Max(1,w-x-gap),h),c,flags|TextFormatFlags.EndEllipsis);
     if(FocusPane)using(var pen=new Pen(c,2))g.DrawLine(pen,1,h-2,w-2,h-2);
   }
 }
 readonly TaskCell[] taskCells=new TaskCell[3];
 readonly Live[] states=new Live[3];
 readonly string[] observedTitles=new string[3];
 readonly long[] samples=new long[3],endedUntil=new long[3];
 readonly Stopwatch elapsed=Stopwatch.StartNew();
 static bool Measured(Live s){return s==Live.Running||s==Live.Ready||s==Live.Approval||s==Live.Input;}
 void SetLive(int i,Live state,string title=null){
   long now=elapsed.ElapsedMilliseconds;
   if(state==Live.Ready&&states[i]==Live.Running&&observedTitles[i]==title&&title!=null&&now-samples[i]<4500)
     endedUntil[i]=now+5000;
   if(state!=Live.Ready||observedTitles[i]!=title)endedUntil[i]=0;
   samples[i]=now;observedTitles[i]=title;states[i]=state;
   RenderLive(i);
 }
 void RenderLive(int i){
   var cell=taskCells[i];if(cell==null)return;
   long now=elapsed.ElapsedMilliseconds;Live s=states[i];
   bool hidden=menus[i]!=null&&!menus[i].Visible&&WindowState!=FormWindowState.Minimized;
   bool last=hidden&&Measured(s);
   if(!hidden&&now-samples[i]>5500&&Measured(s))s=Live.Unknown;
   if(s==Live.Ready&&now<endedUntil[i]&&!hidden)s=Live.Ended;
   if(opening==i)s=Live.Opening;
   string label=(last?L("Last ","上次","上次"):"")+LiveText(s);
   string title=current[i]??(onNewChat[i]?L("New chat","新聊天","新對話"):"");
   bool focused=views[i]!=IntPtr.Zero&&GetForegroundWindow()==views[i];
   if(label==cell.Label&&title==cell.Chat&&focused==cell.FocusPane&&hidden==cell.Muted)return;
   cell.Label=label;cell.Chat=title;cell.Tone=LiveColor(s);cell.Muted=hidden;cell.FocusPane=focused;
   cell.AccessibleName=L("Pane ","栏位 ","欄位 ")+(i+1)+" · "+label+"  "+title;
   string tip=cell.AccessibleName+"\n"+(hidden?L("Show pane. Hidden status is the last observation.","点击显示该栏。隐藏时显示上次状态。","按一下顯示此欄。隱藏時顯示上次狀態。"):
     s==Live.Ended?L("Stop is no longer visible. Check the result.","停止按钮已消失，请检查结果。","停止按鈕已消失，請檢查結果。"):L("Focus this pane","点击定位到该栏","按一下切換至此欄"));
   hints.SetToolTip(cell,tip);cell.Invalidate();
 }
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
   section(L("More windows","多窗口","多視窗"),
     L("Select + Window for another independent set of panes. Move it to another monitor or use Alt+Tab. Startup opens one window. Each additional window restores its own layout and chats when you reopen it.",
       "点击「＋ 新窗口」再开一组独立分栏。可拖到其他显示器或按 Alt+Tab 切换。启动时只打开一个窗口，新增窗口时会恢复对应的布局和会话。",
       "按「＋ 新視窗」再開一組獨立分欄。可拖曳至其他螢幕或按 Alt+Tab 切換。啟動時只開一個視窗，新增視窗時會恢復對應的配置和對話。"));
   section(L("Account limits","账号额度","帳號額度"),
     L("The title bar shows remaining quota for the account. Hover over it for usage and reset times. A dash means no current reading. Press Ctrl+Shift+Q with the toolbar focused to hide or show quota.",
       "标题栏显示账号剩余额度。悬停查看已用比例和重置倒计时。横线表示暂无读数。焦点在工具栏时按 Ctrl+Shift+Q 隐藏或显示额度。",
       "標題列顯示帳號剩餘額度。將滑鼠移到上方可查看用量與重設倒數。橫線表示暫無讀值。焦點在工具列時按 Ctrl+Shift+Q 隱藏或顯示額度。"));
   section(L("Task status","任务状态","任務狀態"),
     L("Click a status to show that pane. Ready ↑ means the input is available again. Hidden panes show the last observation. Check the chat for results or approvals.",
       "点击状态可定位到该栏。「已就绪 ↑」表示输入区恢复可用。隐藏栏显示上次状态。任务结果和授权请求请在会话内确认。",
       "按一下狀態可切換至該欄。「已就緒 ↑」表示輸入區恢復可用。隱藏欄顯示上次狀態。請在對話內確認結果及授權要求。"));
   section(L("Switch chats","切换会话","切換對話"),
     L("The menu groups chats by sidebar category. Expanded groups refresh on startup and sign-in. Choose a title or ＋ New chat. For duplicate titles, use the sidebar.",
       "菜单左侧显示分类，右侧选择会话。启动或重新登录后自动读取侧栏中已展开的分组，也可手动刷新。同名会话请从侧栏选择。",
       "選單左側顯示分類，右側選取對話。啟動或重新登入後自動讀取側邊欄中已展開的群組，也可手動重新整理。同名對話請從側邊欄選取。"));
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
 enum Result { None, Checking, Confirmed, Missing, Duplicate, Detached, Reconnected, Unconfirmed, Changed, Kept, Existing }
 static Result Outcome(string error,bool attached){
   if(!attached||error=="Window changed")return Result.Detached;
   if(error==null)return Result.Confirmed;
   if(error=="Already open by title")return Result.Existing;
   if(error==ChatReader.Missing)return Result.Missing;
   if(error==ChatReader.Duplicate)return Result.Duplicate;
   if(error==ChatReader.Protected)return Result.Kept;
   return Result.Unconfirmed;
 }
 static string Caption(Result state){
   switch(state){
     case Result.Checking:return L("Checking…","正在核对…","正在確認…");
     case Result.Confirmed:return L("Title confirmed","标题已确认","標題已確認");
     case Result.Existing:return L("Already open · title only","已打开，仅标题匹配","已開啟，僅標題相符");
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
 int sessionLeft=5000,sessionMiddle=5000;
 void CaptureSessionRatios(int count,SplitContainer a,SplitContainer b){
   if(WindowState==FormWindowState.Minimized)return;
   if(count>1)sessionLeft=Ratio(a);
   if(count>2)sessionMiddle=Ratio(b);
 }
 Workspace Snapshot(int count,SplitContainer a,SplitContainer b){
   if(count<1||count>3||remembered.Take(count).Any(s=>s==null))return null;
   CaptureSessionRatios(count,a,b);
   return new Workspace{Name=SessionTag,Count=count,Left=sessionLeft,
     Middle=sessionMiddle,Chats=remembered.Select((s,i)=>i<count?s:"").ToArray()};
 }
 string lastSaved,pending;
 void Checkpoint(string path,int count,SplitContainer a,SplitContainer b,bool flush){
   if(signedOut||(!flush&&(WindowState==FormWindowState.Minimized||menus.Any(x=>x!=null&&x.Busy))))return;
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
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 static Icon mainIcon=new Icon("MatrixColumns.ico",32,32);
 static Icon smallIcon=new Icon("MatrixColumns.ico",16,16);
 static void Brand(IntPtr h){PostMessage(h,128,IntPtr.Zero,smallIcon.Handle);PostMessage(h,128,new IntPtr(1),mainIcon.Handle);}
 const int WsExAppWindow=0x00040000;
 [ComImport,Guid("56FDF342-FD6D-11D0-958A-006097C9A090"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
 interface ITaskbarList {
   void HrInit();
   void AddTab(IntPtr h);
   void DeleteTab(IntPtr h);
   void ActivateTab(IntPtr h);
   void SetActiveAlt(IntPtr h);
 }
 // Electron can reapply WS_EX_APPWINDOW long after attachment. Only repair
 // the pane we still own, and never hide or activate a live conversation.
 static bool SyncTaskbar(IntPtr pane,IntPtr owner,int processId,bool attaching){
   if(pane==IntPtr.Zero||owner==IntPtr.Zero||processId<=0)return false;
   bool refreshed=false;
   int currentStyle=GetWindowLong(pane,-20);
   bool forced=(currentStyle&WsExAppWindow)!=0;
   if(!attaching&&!forced)return false;
   if(GetParent(pane)!=owner||OwnerPid(pane)!=processId)return false;
   if(forced){
     if(SetWindowLong(pane,-20,currentStyle&~WsExAppWindow)==0)return false;
     // Frame changed, no resize, move, activation, z-order or owner change.
     refreshed=SetWindowPos(pane,IntPtr.Zero,0,0,0,0,0x237);
   }
   if(!IsWindowVisible(pane)||GetParent(pane)!=owner||OwnerPid(pane)!=processId)return refreshed;
   ITaskbarList bar=null;
   try{
     var cls=Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090"));
     bar=(ITaskbarList)Activator.CreateInstance(cls);
     bar.HrInit();
     if(GetParent(pane)==owner&&OwnerPid(pane)==processId&&(GetWindowLong(pane,-20)&WsExAppWindow)==0)
       bar.DeleteTab(pane);
   }catch(COMException){}catch(InvalidCastException){}
   finally{if(bar!=null)Marshal.ReleaseComObject(bar);}
   return refreshed;
 }
 // WM_DISPLAYCHANGE / WM_DPICHANGED can arrive in bursts, with intermediate
 // work areas. The existing pane timer performs the final layout even when no
 // further Resize event follows the last message.
 internal sealed class DisplaySettle {
   long until;
   public int Revision {get;private set;}
   public void Change(long now){until=now+450;Revision++;}
   public bool Ready(long now){return now>=until;}
   public bool CanArrange(long now,bool minimized){return !minimized&&Ready(now);}
 }
 readonly DisplaySettle displaySettle=new DisplaySettle();
 protected override void WndProc(ref Message m){
   if(displaySettle!=null&&elapsed!=null&&(m.Msg==0x007e||m.Msg==0x02e0||
      (m.Msg==0x001a&&m.WParam==new IntPtr(47))))
     displaySettle.Change(elapsed.ElapsedMilliseconds);
   base.WndProc(ref m);
 }
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
 internal sealed class PaneFrame {
   const int NcEnabled=1,NcPolicy=2,Corner=33,Border=34;
   const int DisableNc=1,UseWindowStyle=0,Square=1,NoBorder=-2;
   long nextCheck,nextNc;
   int oldCorner,oldBorder;
   bool changedCorner,changedBorder,changedNc,originalNc;
   IntPtr attached,attachedOwner;
   int attachedPid;
   public bool Matches(IntPtr h,IntPtr owner,int pid){
     return attached!=IntPtr.Zero&&h==attached&&owner==attachedOwner&&pid==attachedPid;
   }
   static bool Owns(IntPtr h,IntPtr owner,int pid){
     return h!=IntPtr.Zero&&owner!=IntPtr.Zero&&pid>0&&GetParent(h)==owner&&OwnerPid(h)==pid;
   }
   public static int Style(int value){return (value&0x3f30ffff)|unchecked((int)0x80000000);}
   public static int PositionFlags(bool geometry,bool frameChanged,bool show){
     if(!geometry&&!frameChanged&&!show)return 0;
     // NOOWNERZORDER | NOACTIVATE | NOZORDER. FRAMECHANGED only on a style write.
     return 0x214|(geometry?0:3)|(frameChanged?0x20:0)|(show?0x40:0);
   }
   static bool Read(IntPtr h,int attr,out int value){
     return DwmGetWindowAttribute(h,attr,out value,4)==0;
   }
   static bool Write(IntPtr h,int attr,int value){
     return DwmSetWindowAttribute(h,attr,ref value,4)==0;
   }
   static void Apply(IntPtr h,int attr,int desired,ref int saved,ref bool changed){
     int current;
     // Leave unsupported or write-only color preferences alone.
     if(!Read(h,attr,out current)||current==desired)return;
     if(Write(h,attr,desired)){
       if(!changed)saved=current;
       changed=true;
     }
   }
   public bool Repair(IntPtr h,IntPtr owner,int pid,long now,bool force){
     if((!force&&now<nextCheck)||(attached!=IntPtr.Zero&&!Matches(h,owner,pid))||!Owns(h,owner,pid))return false;
     int nc;
     if(attached==IntPtr.Zero){
       attached=h;attachedOwner=owner;attachedPid=pid;
       originalNc=Read(h,NcEnabled,out nc)&&nc!=0;
     }
     nextCheck=now+900;
     int current=GetWindowLong(h,-16),desired=Style(current);
     if(current==0)return false;
     bool changed=current!=desired&&SetWindowLong(h,-16,desired)!=0;
     if(!Owns(h,owner,pid))return changed;
     // The NC policy is write-only. Disable only when rendering is enabled.
     // Back off on builds that ignore the request, even if the call succeeds.
     if((force||changed||now>=nextNc)&&Read(h,NcEnabled,out nc)&&nc!=0){
       nextNc=now+10000;
       if(Write(h,NcPolicy,DisableNc))changedNc=true;
     }
     Apply(h,Corner,Square,ref oldCorner,ref changedCorner);
     Apply(h,Border,NoBorder,ref oldBorder,ref changedBorder);
     return changed;
   }
   public void Release(IntPtr h,IntPtr owner,int pid){
     if(!Matches(h,owner,pid)||!Owns(h,owner,pid))return;
     int current;
     // Restore the effective state with the original style in place. Windows
     // reports the enabled state, not the application's previous policy enum.
     if(changedNc&&Read(h,NcEnabled,out current)&&current==0){
       if(Write(h,NcPolicy,UseWindowStyle)&&originalNc&&Read(h,NcEnabled,out current)&&current==0)
         Write(h,NcPolicy,2);
     }
     if(changedCorner&&Read(h,Corner,out current)&&current==Square)Write(h,Corner,oldCorner);
     if(changedBorder&&Read(h,Border,out current)&&current==NoBorder)Write(h,Border,oldBorder);
     changedNc=changedCorner=changedBorder=false;attached=IntPtr.Zero;
   }
 }
 // Keep conversation identifiers and draft checks inside the renderer bridge.
 // The host sends only owned HWNDs, bounds and small state flags, and accepts
 // a focus request only for the very same slot, generation and HWND.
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
 // Only retain titles seen in the current UI. A saved workspace is a separate intent.
 string[] names=new string[0];
 ChatCatalog catalog=new ChatCatalog();
 int generation;
 long lastList,requestNumber,appliedList;
 readonly Action[] resetPane=new Action[3];
 bool signedOut;
 readonly SidebarLoad sidebarLoad=new SidebarLoad();
 long listBarrier,waitForAccount;
 bool CanReadAccount(){return elapsed.ElapsedMilliseconds>=waitForAccount;}
 void AccountListChanged(){
   // A file notification is a hint, not proof of a different account. Invalidate
   // every prior callback without reading credentials or the saved workspace.
   if(!signedOut)ResetDesktop(false);
   waitForAccount=elapsed.ElapsedMilliseconds+1900;
   InvalidateNoticeSession();
   sidebarLoad.Arm(waitForAccount,!signedOut);
 }
 void RefreshMenus(){
   var options=names.Concat(current.Where(ChatReader.IsTitle)).Distinct().ToArray();
   bool grouped=names.Any(n=>catalog.Category(n)!=null);
   var captions=grouped?options.Select(t=>catalog.Category(t)??(names.Contains(t)?
     L("Other","其他","其他"):L("Open panes","已打开","已開啟"))).ToArray():new string[0];
   var command=L("＋ New chat","＋ 新聊天","＋ 新對話");
   string refresh=L("↻  Refresh from sidebar","↻  从侧栏刷新","↻  從側邊欄重新整理");
   for(int i=0;i<menus.Length;i++){
     var box=menus[i];
     if(box==null||!box.Enabled||box.DroppedDown||box.Busy)continue;
     box.SetGroups(captions);
     int count=options.Length+1+(box.CanRefresh?1:0);
     if(box.Items.Count!=count||!Equals(box.Items[0],command)||!box.Items.Cast<string>().Skip(1).Take(options.Length).SequenceEqual(options)||
       (box.CanRefresh&&!Equals(box.Items[count-1],refresh))){
       box.BeginUpdate();
       try{box.Items.Clear();box.Items.Add(command);box.Items.AddRange(options);if(box.CanRefresh)box.Items.Add(refresh);}
       finally{box.EndUpdate();}
     }
     int selected=Array.IndexOf(options,current[i]);
     if(selected>=0)selected++;
     else if(onNewChat[i])selected=0;
     if(box.SelectedIndex!=selected)box.SelectedIndex=selected;
   }
 }
 void AcceptHistory(long ticket,string[] history){
   if(history==null)return;
   var listing=new ChatCatalog();
   foreach(string title in history)listing.Add(title);
   AcceptCatalog(ticket,listing);
 }
 void AcceptCatalog(long ticket,ChatCatalog history){
   if(ticket<=appliedList||history==null||signedOut||!CanReadAccount())return;
   if(history.Length==0&&sidebarLoad.Pending)return;
   appliedList=ticket;catalog=history;names=catalog.Titles;lastList=elapsed.ElapsedMilliseconds;
   if(names.Length!=0)sidebarLoad.Satisfied();
 }
 void ResetDesktop(bool login){
   ClearQuota();
   InvalidateNoticeSession();
   FinishOpening();
   Array.Clear(pendingWindow,0,pendingWindow.Length);
   generation++;names=new string[0];catalog=new ChatCatalog();listBarrier=appliedList=requestNumber;
   waitForAccount=0;sidebarLoad.Arm(elapsed.ElapsedMilliseconds,!login);
   probeVersion++;probing=false;
   signedOut=login;workspace=null;pending=null;
   if(login){
     Array.Clear(remembered,0,remembered.Length);
     Array.Clear(needsResume,0,needsResume.Length);
     loginSource=IntPtr.Zero;
   }
   for(int i=0;i<3;i++){
     current[i]=null;onNewChat[i]=false;newReads[i]=0;keeping[i]=false;failedAt[i]=null;
     if(resetPane[i]!=null)resetPane[i]();
     var box=menus[i];
     if(box!=null){if(box.DroppedDown)box.DroppedDown=false;box.Busy=false;box.UseWaitCursor=false;box.Items.Clear();box.SetGroups(new string[0]);}
     results[i].Set(Result.None,null);
     SetLive(i,login?Live.Login:Live.Offline);
   }
   RefreshMenus();
 }
 // A single request at a time prevents two empty panes claiming the same new window.
 volatile int opening=-1;
 volatile int sequence;
 volatile bool invoked;
 HashSet<IntPtr> priorWindows;
 readonly Stopwatch openClock=new Stopwatch();
 void FinishOpening(){
   sequence++;opening=-1;invoked=false;priorWindows=null;
 }
 bool AdvanceOpening(int index){
   if(opening!=index)return false;
   var fresh=FreshCandidate(openingPid);
   if(ReservePane(fresh,index)){
     FinishOpening();
     nextOpen=recoveryClock.ElapsedMilliseconds+1450;
     return false;
   }
   if(!FramePolicy.OpenExpired(openClock.ElapsedMilliseconds))return false;
   FinishOpening();
   openAttempts[index]=3;
   return true;
 }
 // Only reconstitute the whole workspace when ALL previous windows are gone.
 // A user closing one pane still has the ordinary per-pane reopen button.
 string desktopPath;
 IntPtr loginSource;
 bool recovering,probing;
 int replacementPid,epoch,probeVersion;
 long probeStarted;
 IntPtr primaryWindow;
 readonly bool[] needsResume=new bool[3];
 readonly int[] openAttempts=new int[3];
 readonly IntPtr[] pendingWindow=new IntPtr[3];
 readonly Stopwatch recoveryClock=Stopwatch.StartNew();
 long nextProbe,nextOpen;
 int probeCursor;
 bool Attached(IntPtr h){return h!=IntPtr.Zero&&GetParent(h)==Handle&&Valid(h);}
 static bool SameDesktop(string original,string currentPath){
   if(String.IsNullOrEmpty(original)||String.IsNullOrEmpty(currentPath))return false;
   if(String.Equals(original,currentPath,StringComparison.OrdinalIgnoreCase))return true;
   // Only the four-part Store version is permitted to change.
   const string package=@"(?i)^(?<root>[A-Z]:\\(?:Program Files\\)?WindowsApps\\OpenAI\.Codex_)\d+\.\d+\.\d+\.\d+_x64__2p2nqsd0c76g0\\app\\ChatGPT\.exe$";
   var old=System.Text.RegularExpressions.Regex.Match(original,package);
   var next=System.Text.RegularExpressions.Regex.Match(currentPath,package);
   return old.Success&&next.Success&&String.Equals(old.Groups["root"].Value,next.Groups["root"].Value,StringComparison.OrdinalIgnoreCase);
 }
 bool AnyVisibleAttached(){
   for(int i=0;i<3;i++)if(menus[i]!=null&&menus[i].Visible&&Attached(views[i]))return true;
   return false;
 }
 void BeginRecovery(){
   ResetDesktop(false);
   recovering=true;replacementPid=0;primaryWindow=IntPtr.Zero;epoch++;
   probing=false;probeCursor=0;nextProbe=nextOpen=0;
   Array.Clear(pendingWindow,0,3);Array.Clear(openAttempts,0,3);
   for(int n=0;n<3;n++)needsResume[n]=true;
   recoveryClock.Restart();
 }
 bool Eligible(IntPtr h,int slot=-1){
   if(h==IntPtr.Zero||!IsWindowVisible(h)||GetParent(h)!=IntPtr.Zero||views.Contains(h))return false;
   int id=OwnerPid(h);
   return id!=0&&(replacementPid==0||id==replacementPid)&&MayTake(h,slot)&&Valid(h)&&desktopPath!=null&&
     SameDesktop(desktopPath,ProcessPath(id));
 }
 // Do not take login windows. A normal chat toolbar or a new-chat editor
 // must be present. UIA can block while Electron starts, so probe off-thread.
 void ScanForDesktop(){
   long now=recoveryClock.ElapsedMilliseconds;
   if(probing&&now-probeStarted>10000){
     probeVersion++;probing=false;nextProbe=now+1500;
   }
   if(probing||HasVisibleReservation()||opening>=0||closing||!CanReadAccount()||WindowState==FormWindowState.Minimized)return;
   if(OtherOpening()||now<nextProbe)return;
   nextProbe=now+700;
   var available=AppWindows(replacementPid).Where(h=>Eligible(h)).ToArray();
   if(available.Length==0)return;
   var candidate=available[probeCursor++%available.Length];
   int id=OwnerPid(candidate),round=epoch,session=generation,probe=++probeVersion;
   long ticket=++requestNumber;
   probing=true;probeStarted=now;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object ignored){
     var info=new ChatReader();info.Read(candidate);
     try{BeginInvoke((Action)delegate{
       if(round!=epoch||probe!=probeVersion||session!=generation)return;
       probing=false;
       if(closing||!recovering||!Eligible(candidate)||OwnerPid(candidate)!=id)return;
       if(info.SignedOut){
         if(!signedOut&&!AnyVisibleAttached()){
           ResetDesktop(true);loginSource=candidate;
           for(int j=0;j<3;j++)needsResume[j]=true;
         }
         return;
       }
       if(!info.IsChat&&!info.IsNewChat)return;
       if(signedOut)ResetDesktop(false);
       int slot=-1;
       string title=info.IsChat?info.Title:"";
       for(int n=0;n<3;n++){
         if(!needsResume[n]||Attached(views[n])||menus[n]==null||!menus[n].Visible)continue;
         if(slot<0)slot=n;
         if(remembered[n]==title){slot=n;break;}
       }
       if(slot<0)return;
       if(opening>=0||OtherOpening())return;
       int tag=Mark(candidate);
       if(tag!=0)slot=(tag-1)%3;
       if(slot<0||!MayTake(candidate,slot)||!needsResume[slot]||Attached(views[slot])||!ReservePane(candidate,slot))return;
       if(replacementPid==0)primaryWindow=candidate;
       if(info.History!=null)AcceptCatalog(ticket,info.History);
       replacementPid=id;
       nextOpen=recoveryClock.ElapsedMilliseconds+1250;
     });}catch(InvalidOperationException){}
   });
 }
 bool HasVisibleReservation(){
   return Enumerable.Range(0,3).Any(i=>pendingWindow[i]!=IntPtr.Zero&&menus[i]!=null&&menus[i].Visible);
 }
 void RestoreWhenReady(){
   if(closing||WindowState==FormWindowState.Minimized)return;
   bool waiting=false;
   for(int i=0;i<3;i++){
     var menu=menus[i];
     if(menu==null||!menu.Visible)continue;
     if(!Attached(views[i])){waiting=true;continue;}
     if(!needsResume[i]||!menu.Enabled||menu.Busy)continue;
     needsResume[i]=false;
     if(remembered[i]!=null)menu.ResumeLast(remembered[i]);
     else results[i].Set(Result.None,null);
   }
   if(recovering&&!waiting){recovering=false;Text="Codex Columns";}
 }
 IEnumerable<IntPtr> AppWindows(int pid){
   IntPtr cand=IntPtr.Zero;
   while((cand=FindWindowEx(IntPtr.Zero,cand,"Chrome_WidgetWin_1","ChatGPT"))!=IntPtr.Zero){
     int current;GetWindowThreadProcessId(cand,out current);
     if(pid==0||current==pid)yield return cand;
   }
 }
 IntPtr FindReplacement(int pid,Rectangle last,int index){
   if(opening==index)return IntPtr.Zero;
   IntPtr best=IntPtr.Zero;long min=long.MaxValue;
   foreach(var cand in AppWindows(pid)){
     if(GetParent(cand)!=IntPtr.Zero||!IsWindowVisible(cand)||Array.IndexOf(views,cand)>=0)continue;
     if(!MayTake(cand,index))continue;
     if(Mark(cand)==FramePolicy.Tag(WindowIndex,index))return cand;
     Rectangle rect;if(!GetWindowRect(cand,out rect))continue;
     long diff=Math.Abs(rect.X-last.X)+Math.Abs(rect.Y-last.Y)+Math.Abs(rect.Width-last.Width)+Math.Abs(rect.Height-last.Height);
     if(diff<min && diff<320){min=diff;best=cand;}
   }
   return best;
 }
 void Attach(Control p,IntPtr h,int index){
 if(h!=IntPtr.Zero&&(!Valid(h)||GetParent(h)!=IntPtr.Zero||!FramePolicy.Match(Mark(h),WindowIndex,index,true)))throw new Exception("Window unavailable");
 var panel=new Panel{Dock=DockStyle.Fill,BackColor=Color.Black};
 var box=new PaneMenu{Dock=DockStyle.Top,Font=new Font("Segoe UI",11),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(11,27,17),ForeColor=Color.LightGreen,AccessibleName="Chat "+(index+1)};
 box.CanRefresh=true;
 menus[index]=box;RefreshMenus();
 var reader=new ChatReader();
 bool reading=false;
 int ticks=0,version=0,pid,pollVersion=0,visibility=0;
 bool automaticRequest=false;
 var result=results[index];
 bool resumeRetry=false;
 resetPane[index]=delegate{
   version++;pollVersion++;reading=false;reader=new ChatReader();resumeRetry=false;automaticRequest=false;
 };
 var strip=new Panel{Dock=DockStyle.Top,Height=32,BackColor=Color.FromArgb(12,30,23),Visible=false};
 var message=new Label{Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,UseMnemonic=false,Padding=new Padding(8,0,2,0),Font=new Font("Segoe UI",9)};
 var again=new Button{Dock=DockStyle.Right,Width=92,FlatStyle=FlatStyle.Flat,ForeColor=Color.LightGreen,Font=message.Font};
 var dismiss=new Button{Dock=DockStyle.Right,Width=35,Text="×",ForeColor=Color.Gainsboro,FlatStyle=FlatStyle.Flat,Font=message.Font};
 again.FlatAppearance.BorderSize=dismiss.FlatAppearance.BorderSize=0;
 strip.Controls.Add(message);strip.Controls.Add(again);strip.Controls.Add(dismiss);
 result.Render=delegate{
   strip.Visible=result.State!=Result.None;
   message.Text=Caption(result.State)+(resumeRetry&&!names.Contains(result.Target)?"":"   ·   "+result.Target);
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
 Action<long> refreshTitles=null;
 Action poll=delegate{
   if(reading||closing||!CanReadAccount()||needsResume[index]||!box.Enabled||box.Busy||!panel.Visible||WindowState==FormWindowState.Minimized)return;
   IntPtr target=h;int start=version,session=generation,serial=++pollVersion;
   long ticket=++requestNumber;
   var source=reader;reading=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     source.Read(target);
     try{BeginInvoke((Action)delegate{
       if(serial!=pollVersion)return;
       reading=false;
       if(closing||needsResume[index]||target!=h||start!=version||session!=generation||GetParent(h)!=Handle||!panel.Visible||!IsWindowVisible(target))return;
       if(source.SignedOut){if(!signedOut){ResetDesktop(true);loginSource=target;}return;}
       if(signedOut){
         if(Attached(loginSource)&&IsWindowVisible(loginSource)&&target!=loginSource)return;
         if(!source.IsChat&&!source.IsNewChat)return;
         ResetDesktop(false);return;
       }
       if(ticket<=listBarrier||!CanReadAccount())return;
       SetLive(index,source.IsChat||source.IsNewChat?ClassifyTask(source.Signals):Live.Unknown,source.Title);
       if(source.Title!=null){
         current[index]=source.IsChat?source.Title:null;
         onNewChat[index]=source.IsNewChat;
         if(source.IsChat||source.IsNewChat){
           Remember(index,source.IsNewChat?"":source.Title,false);
           if(resumeRetry&&!keeping[index]){resumeRetry=false;result.Set(Result.None,null);}
         }
         if(source.IsChat||!ChatReader.IsTitle(source.Title))result.Observe(current[index]);
       }
       AcceptCatalog(ticket,source.History);
       RefreshMenus();
       if(!sidebarLoad.Pending||(!source.IsChat&&!source.IsNewChat))return;
       bool ready=opening<0&&WindowState!=FormWindowState.Minimized&&
          !menus.Any(m=>m!=null&&(m.Busy||m.DroppedDown))&&
          !Enumerable.Range(0,3).Any(j=>needsResume[j]&&menus[j]!=null&&menus[j].Visible&&Attached(views[j]));
       long job=sidebarLoad.Start(elapsed.ElapsedMilliseconds,ready,GetForegroundWindow()==target);
       if(job!=0)refreshTitles(job);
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
   if(closing||opening>=0||pendingWindow[index]!=IntPtr.Zero||GetParent(h)==Handle||
      !panel.Visible||WindowState==FormWindowState.Minimized)return;
   var owner=Handle;
   var source=WindowSource();
   if(source==IntPtr.Zero){reopen.Text=L("Open Codex first","先打开 Codex","先開啟 Codex");return;}
   var sourceOwner=GetParent(source);
   int sourceTag=Mark(source);
   if(sourceOwner==IntPtr.Zero&&sourceTag<=0)return;
   int sourcePid=OwnerPid(source);openingPid=sourcePid;
   var existing=new HashSet<IntPtr>(AppWindows(sourcePid));
   priorWindows=existing;
   int token=++sequence;
   invoked=false;opening=index;openClock.Restart();
   reopen.Enabled=false;reopen.Text=L("Opening...","正在打开…","正在開啟…");
   var old=h;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     bool ok=ChatReader.OpenWindow(source,delegate{
       return opening==index&&sequence==token&&GetParent(source)==sourceOwner&&OwnerPid(source)==sourcePid&&
         (sourceOwner!=IntPtr.Zero||Mark(source)==sourceTag)&&GetParent(old)!=owner&&
         !AppWindows(sourcePid).Any(x=>!existing.Contains(x)&&IsWindowVisible(x));
     });
     try{BeginInvoke((Action)delegate{
       if(closing||opening!=index||sequence!=token||h!=old)return;
       if(ok)invoked=true;
       else{FinishOpening();retry=true;nextOpen=recoveryClock.ElapsedMilliseconds+2200;}
     });}catch(InvalidOperationException){}
   });
 };
 Action<string,bool,bool,bool> navigate=delegate(string wanted,bool restoring,bool startNew,bool automatic){
   if(closing||box.Busy||signedOut||!panel.Visible)return;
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
   SetLive(index,restoring?Live.Restoring:Live.Checking);
   IntPtr original=h,owner=Handle;
   int request=++version,requestSession=generation,layoutToken=visibility;
   automaticRequest=automatic;
   long navigationTicket=++requestNumber;
   // Disabling a focused WinForms selector hands focus to a different pane.
   // Keep focus here and block only repeated commits in this selector.
   box.Busy=true;box.UseWaitCursor=true;
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     Func<bool> valid=delegate{
       return !closing&&System.Threading.Volatile.Read(ref version)==request&&
          System.Threading.Volatile.Read(ref generation)==requestSession&&System.Threading.Volatile.Read(ref visibility)==layoutToken&&
          GetParent(original)==owner&&IsWindowVisible(original);
     };
     NavigationList.Take();
     string error=restoring?ChatReader.Resume(original,wanted,valid):
        startNew?ChatReader.StartNewChat(original,valid):ChatReader.Switch(original,wanted,valid);
     var snapshot=NavigationList.Take();
     try{BeginInvoke((Action)delegate{
       if(closing||original!=h||version!=request||requestSession!=generation||layoutToken!=visibility)return;
       automaticRequest=false;
       box.Busy=false;box.UseWaitCursor=false;
       if(!panel.Visible){
         if(automatic)needsResume[index]=true;
         else if(restoring)result.Set(Result.Unconfirmed,wanted);
         SetLive(index,Live.Unknown);return;
       }
       Result outcome=Outcome(error,Valid(original)&&GetParent(original)==owner);
       if(outcome==Result.Confirmed)AcceptCatalog(navigationTicket,snapshot);
       else if(outcome==Result.Missing&&navigationTicket>appliedList)
         AcceptCatalog(navigationTicket,catalog.Without(wanted));
       if(outcome==Result.Confirmed||outcome==Result.Existing){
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
         if(outcome!=Result.Confirmed&&outcome!=Result.Existing){
           keeping[index]=true;resumeRetry=true;
           result.Set(outcome,label);
         }
       }else if(!startNew&&(restoring||outcome!=Result.Confirmed))result.Set(outcome,wanted);
       SetLive(index,outcome==Result.Confirmed||outcome==Result.Existing?Live.Checking:Live.Attention);
       RefreshMenus();poll();
     });}catch(InvalidOperationException){}
   });
 };
 box.Choose=delegate(string wanted){navigate(wanted,true,false,false);};
 box.ResumeLast=delegate(string wanted){navigate(wanted,true,String.IsNullOrEmpty(wanted),true);};
 refreshTitles=delegate(long job){
   if(closing||signedOut||box.Busy||!box.Enabled||!Valid(h)||!panel.Visible||GetParent(h)!=Handle){
     sidebarLoad.Finished(job,elapsed.ElapsedMilliseconds);return;
   }
   IntPtr target=h,owner=Handle;int request=++version,session=generation,layoutToken=visibility;
   automaticRequest=false;
   long stamp=++requestNumber;
   box.Busy=true;box.UseWaitCursor=true;
   SetLive(index,Live.Refreshing);
   System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state){
     Func<bool> valid=delegate{return !closing&&System.Threading.Volatile.Read(ref version)==request&&
       System.Threading.Volatile.Read(ref generation)==session&&System.Threading.Volatile.Read(ref visibility)==layoutToken&&
       GetParent(target)==owner&&IsWindowVisible(target);};
     var list=ChatReader.CaptureCatalog(target,valid,job!=0);
     try{BeginInvoke((Action)delegate{
       sidebarLoad.Finished(job,elapsed.ElapsedMilliseconds);
       if(closing||target!=h||version!=request||session!=generation||layoutToken!=visibility)return;
       box.Busy=false;box.UseWaitCursor=false;
       if(!panel.Visible||GetParent(h)!=owner||!IsWindowVisible(target))return;
       if(job==0||(list!=null&&list.Length>0))AcceptCatalog(stamp,list);
       if(job==0&&list==null)Text=L("Sidebar unavailable","侧栏暂不可用","側邊欄暫時無法使用");
       RefreshMenus();SetLive(index,Live.Checking);poll();
     });}catch(InvalidOperationException){}
   });
 };
 box.SelectionChangeCommitted+=delegate{
   // Index zero is an action, never a title in names.txt or a saved workspace.
   if(box.SelectedIndex==0)navigate(null,false,true,false);
   else if(box.CanRefresh&&box.SelectedIndex==box.Items.Count-1)refreshTitles(0);
   else if(box.SelectedIndex>0)navigate((string)box.SelectedItem,false,false,false);
 };
 Rectangle r=new Rectangle();int style=0,ex=0;
 var frame=new PaneFrame();
 int frameRevision=displaySettle.Revision;
 bool frameDirty=false,firstLayout=true;
 restore+=delegate{
   if(!Valid(h)||GetParent(h)!=Handle||OwnerPid(h)!=pid)return;
   // A fresh show lets the shell register the original top-level window again.
   if(IsWindowVisible(h))ShowWindow(h,0);
   if(GetParent(h)!=Handle||OwnerPid(h)!=pid)return;
   SetWindowLong(h,-16,style&~0x10000000); // original frame while still hidden
   frame.Release(h,Handle,pid);
   if(GetParent(h)!=Handle||OwnerPid(h)!=pid)return;
   SetWindowLongPtr(h,-8,IntPtr.Zero);SetWindowLong(h,-20,ex);SetWindowLong(h,-16,style);
   SetWindowPos(h,IntPtr.Zero,r.X,r.Y,r.Width-r.X,r.Height-r.Y,0x74);
 };
 if(h!=IntPtr.Zero){
 ShowWindow(h,9);GetWindowRect(h,out r);style=GetWindowLong(h,-16);ex=GetWindowLong(h,-20);
 SetWindowLongPtr(h,-8,Handle);
 if(GetParent(h)!=Handle)throw new Exception("Cannot assign owner");
 Brand(h);MarkPane(h,index);
 views[index]=h;
 }else box.Enabled=false;
 Rectangle last=r;bool hidden=false;
 Action size=delegate{
   if(closing||h==IntPtr.Zero||GetParent(h)!=Handle||OwnerPid(h)!=pid||WindowState==FormWindowState.Minimized)return;
   if(!panel.Visible){if(!hidden)ShowWindow(h,0);hidden=true;return;}
   long now=elapsed.ElapsedMilliseconds;
   if(!displaySettle.CanArrange(now,WindowState==FormWindowState.Minimized)||panel.Width<=0||panel.Height<=0)return;
   if(IsIconic(h))ShowWindow(h,4);
   frameDirty|=frame.Repair(h,Handle,pid,now,firstLayout||frameRevision!=displaySettle.Revision);
   if(SyncTaskbar(h,Handle,pid,firstLayout))frameDirty=false;
   firstLayout=false;
   frameRevision=displaySettle.Revision;
   var pt=panel.PointToScreen(Point.Empty);
   Rectangle bounds;
   if(!GetWindowRect(h,out bounds)||GetParent(h)!=Handle||OwnerPid(h)!=pid)return;
   // GetWindowRect returns left, top, right, bottom in the four RECT fields.
   bool moved=bounds.X!=pt.X||bounds.Y!=pt.Y||bounds.Width-pt.X!=panel.Width||bounds.Height-pt.Y!=panel.Height;
   int flags=PaneFrame.PositionFlags(moved,frameDirty,hidden||!IsWindowVisible(h));
   if(flags!=0){
     if(!SetWindowPos(h,IntPtr.Zero,pt.X,pt.Y,panel.Width,panel.Height,flags))return;
     frameDirty=false;hidden=false;
     if(!GetWindowRect(h,out bounds))return;
   }
   last=bounds;
 };
 Action raise=delegate{if(!closing&&panel.Visible&&WindowState!=FormWindowState.Minimized&&GetParent(h)==Handle)SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x213);};
 Activated+=delegate{if(!closing)BeginInvoke(raise);};
 box.DropDownClosed+=delegate{if(!closing)BeginInvoke((Action)delegate{if(!closing){raise();RefreshMenus();}});};
 panel.Resize+=delegate{size();};panel.VisibleChanged+=delegate{
   pollVersion++;reading=false;reader=new ChatReader();size();
   if(!panel.Visible){
     visibility++;
     if(box.Busy){
       if(automaticRequest)needsResume[index]=true;
       automaticRequest=false;version++;box.Busy=false;box.UseWaitCursor=false;
       if(result.State==Result.Checking)result.Set(Result.Unconfirmed,result.Target);
       SetLive(index,Live.Unknown);
     }
   }else if(!closing&&box.Enabled&&!box.Busy&&Attached(h)){SetLive(index,Live.Checking);poll();}
 };
 Move+=delegate{size();};Resize+=delegate{size();};
 var timer=new Timer{Interval=300};
 timer.Tick+=delegate{
   if(closing){timer.Stop();return;}
   if(AdvanceOpening(index))retry=true;
   RenderLive(index);
   if(!displaySettle.CanArrange(elapsed.ElapsedMilliseconds,WindowState==FormWindowState.Minimized))return;
   if(!Valid(h)||GetParent(h)!=Handle||OwnerPid(h)!=pid){
     if(panel.Visible&&WindowState!=FormWindowState.Minimized&&!AnyVisibleAttached()&&(!recovering||(replacementPid!=0&&!AppWindows(replacementPid).Any())))
       BeginRecovery();
     if(box.Enabled){
       version++;pollVersion++;reading=false;box.Busy=false;box.UseWaitCursor=false;
       result.Set(Result.Detached,result.Target??current[index]);current[index]=null;onNewChat[index]=false;
     }
     box.Enabled=false;box.SelectedIndex=-1;
     views[index]=IntPtr.Zero;
     if(states[index]!=Live.Offline)SetLive(index,Live.Offline);
     if(recovering)needsResume[index]=true;
     if(!panel.Visible||WindowState==FormWindowState.Minimized)return;
     if(needsResume[index]&&!recovering&&panel.Visible){
       recovering=true;nextOpen=recoveryClock.ElapsedMilliseconds+1000;
     }
     var next=IntPtr.Zero;
     if(pendingWindow[index]!=IntPtr.Zero){
       if(Eligible(pendingWindow[index],index))next=pendingWindow[index];
       pendingWindow[index]=IntPtr.Zero;
     }
     if(next==IntPtr.Zero){
       if(recovering)ScanForDesktop();
       else next=FindReplacement(pid,last,index);
     }
     if(next==IntPtr.Zero){
       bool ready=WindowSource()!=IntPtr.Zero;
       reopen.Text=opening==index?L("Opening...","正在打开…","正在開啟…"):!ready?L("Open Codex first","先打开 Codex","先開啟 Codex"):retry?L("Retry opening window","重试打开窗口","重試開啟視窗"):L("Open new window","打开新窗口","開啟新視窗");
       reopen.Enabled=opening<0&&ready;reopen.Visible=true;center();
       if(recovering&&ready&&opening<0&&!probing&&openAttempts[index]<3&&
          !Enumerable.Range(0,index).Any(j=>menus[j]!=null&&menus[j].Visible&&needsResume[j]&&openAttempts[j]<3&&!Attached(views[j]))&&
          !HasVisibleReservation()&&recoveryClock.ElapsedMilliseconds>=nextOpen&&
          WindowState!=FormWindowState.Minimized&&!AppWindows(replacementPid).Any(candidate=>Eligible(candidate))){
         openAttempts[index]++;
         nextOpen=recoveryClock.ElapsedMilliseconds+2000;
         reopen.PerformClick();
       }
       Text="Codex Columns   |   "+L("Waiting for Codex windows","正在等待 Codex 窗口","正在等待 Codex 視窗");return;
     }
     if(!Valid(next)||GetParent(next)!=IntPtr.Zero||!MayTake(next,index))return;
     int nextPid=OwnerPid(next);
     bool returning=frame.Matches(next,Handle,nextPid);
     h=next;pid=nextPid;views[index]=h;reader=new ChatReader();version++;pollVersion++;reading=false;
     if(!recovering&&!signedOut&&!sidebarLoad.Pending)sidebarLoad.Arm(elapsed.ElapsedMilliseconds);
     SetLive(index,Live.Checking);
     ShowWindow(h,9);
     box.Busy=false;box.UseWaitCursor=false;
     current[index]=null;onNewChat[index]=false;RefreshMenus();
     if(!returning){GetWindowRect(h,out r);style=GetWindowLong(h,-16);ex=GetWindowLong(h,-20);}
     SetWindowLongPtr(h,-8,Handle);
     if(GetParent(h)!=Handle){views[index]=IntPtr.Zero;return;}
     MarkPane(h,index);
     if(recovering&&replacementPid==0){replacementPid=pid;primaryWindow=h;}
     if(opening==index)FinishOpening();
     retry=false;reopen.Visible=false;
     if(!returning)frame=new PaneFrame();
     firstLayout=true;frameDirty=false;
     Brand(h);hidden=false;size();raise();box.Enabled=true;RefreshMenus();poll();
     if(Array.IndexOf(views,IntPtr.Zero)<0){
       try{File.WriteAllLines(FramePolicy.PathFor("handles.txt",WindowIndex),Array.ConvertAll(views,x=>x.ToString()));}catch(IOException){}catch(UnauthorizedAccessException){}
       Text="Codex Columns";
     }
     if(recovering){result.Set(Result.None,null);RestoreWhenReady();}
     else if(result.Target!=null)result.Set(Result.Reconnected,result.Target);
     return;
   }
   if(recovering||needsResume[index])RestoreWhenReady();
   if(WindowState==FormWindowState.Minimized)return;
   if(++ticks>=3){ticks=0;poll();}
   size();
 };
 timer.Start();BeginInvoke(raise);FormClosed+=delegate{timer.Dispose();};size();BeginInvoke(poll);
 }
 [STAThread]static void Main(){
 if(Array.IndexOf(Environment.GetCommandLineArgs(),"--has-session")>=0){
   Environment.ExitCode=ReadSession(SessionFile)==null?1:0;return;
 }
 SetProcessDpiAwarenessContext(new IntPtr(-4));Application.EnableVisualStyles();
 bool test=Array.IndexOf(Environment.GetCommandLineArgs(),"--check")>=0;
 CreateWindow(0,null,test);
 if(!test && Groups.Count>0)Application.Run();
 }
 static void CreateWindow(int windowIndex,Columns source,bool test){
 var f=new Columns{WindowIndex=windowIndex,Icon=new Icon("MatrixColumns.ico"),Text="Codex Columns",ShowInTaskbar=true,
     BackColor=Color.FromArgb(3,6,3),Width=1400,Height=820};
 string sessionPath=FramePolicy.PathFor(SessionFile,windowIndex);
 if(!test)f.PreparePlacement(source);
 f.HandleCreated+=delegate{ThemeCaption(f);};
 var a=f.Split(f);var b=f.Split(a.Panel2);
 var header=new Panel{Dock=DockStyle.Top,BackColor=Color.FromArgb(3,6,3),Height=42};
 var bar=new FlowLayoutPanel{BackColor=header.BackColor,Height=42,WrapContents=false};
 var tasks=new Panel{BackColor=header.BackColor,AccessibleName="Task status"};
 header.Controls.Add(bar);header.Controls.Add(tasks);f.Controls.Add(header);
 var buttons=new Button[3];
 string config=test?"test-layout.txt":FramePolicy.PathFor("layout.txt",windowIndex);
 int paneCount=3;
 if(windowIndex>=3)f.Padding=new Padding(0,0,0,(windowIndex/3)*12);
 a.SplitterMoved+=delegate{f.CaptureSessionRatios(paneCount,a,b);};
 b.SplitterMoved+=delegate{f.CaptureSessionRatios(paneCount,a,b);};
 Action<int> layout=delegate(int count){
   if(count<1||count>3)count=3;
   f.CaptureSessionRatios(paneCount,a,b);
   paneCount=count;
   a.Panel2Collapsed=count==1;
   b.Panel2Collapsed=count<3;
   if(count>1)a.SplitterDistance=Math.Max(30,(a.Width-a.SplitterWidth*(count-1))/count);
   if(count==3)b.SplitterDistance=Math.Max(30,(b.Width-b.SplitterWidth)/2);
   f.CaptureSessionRatios(paneCount,a,b);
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
 var list=SavedWorkspaces;
 if(!test&&source==null&&File.Exists(spaces))list.AddRange(File.ReadAllLines(spaces).Select(Workspace.Parse).Where(x=>x!=null));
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
 var newWindow=action();newWindow.Name="NewWindow";newWindow.AccessibleName="New window";
 bar.Controls.SetChildIndex(newWindow,3);
 newWindow.Click+=delegate{if(!test)f.OpenGroup();};
 var help=action();help.ForeColor=Color.FromArgb(95,231,180);
 help.Click+=delegate{using(var guide=Guide(f.Icon))guide.ShowDialog(f);};
 f.HelpRequested+=delegate(object sender,HelpEventArgs e){e.Handled=true;help.PerformClick();};
 var actions=buttons.Concat(new[]{save,load,remove,help,newWindow}).ToArray();
 for(int i=0;i<3;i++){
   int ix=i;
   var cell=f.taskCells[ix]=new TaskCell{Number=(ix+1).ToString()};
   tasks.Controls.Add(cell);
   cell.Click+=delegate{
     if(f.closing)return;
     if(ix>=paneCount)layout(ix+1);
     var target=f.views[ix];
     if(f.Attached(target)&&f.menus[ix].Visible){
       if(IsIconic(target))ShowWindow(target,4);
       SetForegroundWindow(target);
     }else if(f.menus[ix]!=null&&f.menus[ix].CanFocus)f.menus[ix].Focus();
   };
   f.SetLive(ix,Live.Unknown);
 }
 int toolHeight=42,toolWidth=960;
 Action placeHeader=delegate{
   int w=header.ClientSize.Width;if(w<1)return;
   int gap=6;
   int cellWidth=TextRenderer.MeasureText(L("3  Last Needs input","3  上次待授权","3  上次待核准"),f.taskCells[0].Font,
       Size.Empty,TextFormatFlags.NoPadding|TextFormatFlags.SingleLine).Width+toolHeight+2;
   int groupWidth=Math.Min(w,3*cellWidth);
   bool stack=w<toolWidth+groupWidth+gap;
   int line=toolHeight+(w<toolWidth?SystemInformation.HorizontalScrollBarHeight:0);
   int sh=stack?Math.Max(30,toolHeight-5):toolHeight;
   tasks.SetBounds(0,0,groupWidth,sh);
   bar.SetBounds(stack?0:groupWidth+gap,stack?sh:0,stack?w:toolWidth,line);
   for(int i=0;i<3;i++){
     int left=i*tasks.Width/3+3, right=(i+1)*tasks.Width/3-3;
     f.taskCells[i].SetBounds(left,3,Math.Max(1,right-left),sh-6);
   }
   int wanted=line+(stack?sh:0);
   if(header.Height!=wanted)header.Height=wanted;
 };
 header.SizeChanged+=delegate{placeHeader();};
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
       int t=3+Math.Max(0,(row-ctl.Height)/2)+(windowIndex%3)*6;
       ctl.Margin=new Padding(3,t,3,3);
     }
     // Distinct geometry lets the notification router identify overlapping
     // maximized groups on the same monitor, including after a cold mapping.
     toolHeight=row+6+(windowIndex%3)*12;
     toolWidth=bar.Controls.Cast<Control>().Sum(x=>x.Width+x.Margin.Horizontal)+4;
   }finally{bar.ResumeLayout(true);}
   placeHeader();
 };
 f.Shown+=delegate{fitToolbar();};
 bar.FontChanged+=delegate{fitToolbar();};
 int language=0;
 if(!test&&File.Exists("language.txt"))int.TryParse(File.ReadAllText("language.txt"),out language);
 locale.SelectedIndexChanged+=delegate{
   lang=locale.SelectedIndex;
   buttons[0].Text=L("1  Single","1  单栏","1  單欄");buttons[1].Text=L("2  Split","2  双栏","2  雙欄");buttons[2].Text=L("3  Triple","3  三栏","3  三欄");
   save.Text=L("Save","保存","儲存");load.Text=L("Load","还原","還原");remove.Text=L("Delete","删除","刪除");
   newWindow.Text=L("+ Window","＋ 新窗口","＋ 新視窗");
   f.hints.SetToolTip(newWindow,L("Open another Columns window","打开另一组分栏","開啟另一組分欄"));
   help.Text=L("?  Help","?  帮助","?  說明");
   f.hints.SetToolTip(help,L("Quick guide  ·  F1","使用指南  ·  F1","使用指南  ·  F1"));
   f.hints.SetToolTip(select,L("Type a workspace name, then Save","输入工作区名称后保存","輸入工作區名稱後儲存"));
   fitToolbar();
   tasks.AccessibleName=L("Task status","任务状态","任務狀態");
   for(int j=0;j<3;j++){f.taskCells[j].Label=null;f.RenderLive(j);}
   select.AccessibleName=L("Workspace name","工作区名称","工作區名稱");
   f.RefreshMenus();
   f.Text="Codex Columns";
   foreach(var status in f.results)if(status.Render!=null)status.Render();
 };
 locale.SelectedIndex=language>=0&&language<=2?language:0;
 f.setLocale=delegate(int id){if(locale.SelectedIndex!=id)locale.SelectedIndex=id;};
 locale.SelectionChangeCommitted+=delegate{
   try{File.WriteAllText("language.txt",lang.ToString());}catch(IOException){}
   foreach(var group in Groups.ToArray())if(!group.closing)group.setLocale(lang);
 };
 f.reloadSpaces=delegate{
   string value=select.Text;
   select.Items.Clear();select.Items.AddRange(list.ToArray());select.Text=value;
 };
 Func<Workspace> selected=()=>list.FirstOrDefault(x=>String.Equals(x.Name,select.Text.Trim(),StringComparison.OrdinalIgnoreCase));
 Action<Workspace> applyRatios=delegate(Workspace item){
   if(paneCount>1)ApplyRatio(a,item.Left);
   if(paneCount>2)ApplyRatio(b,item.Middle);
   f.sessionLeft=item.Left;f.sessionMiddle=item.Middle;
   f.CaptureSessionRatios(paneCount,a,b);
 };
 Action<Workspace> applyLayout=delegate(Workspace item){
   layout(item.Count);f.PerformLayout();applyRatios(item);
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
   list.Clear();list.AddRange(next);RefreshSpaces();f.reloadSpaces();select.SelectedItem=item;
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
   list.Clear();list.AddRange(next);RefreshSpaces();f.reloadSpaces();select.Text="";
 };
 if(test){
   f.WindowState=FormWindowState.Normal;f.ShowInTaskbar=false;f.Opacity=0;
   f.Shown+=delegate{
      foreach(int n in new[]{3,1,2,3,2,1,3}){
        buttons[n-1].PerformClick();f.PerformLayout();
        if(!a.Panel1.Visible||b.Panel1.Visible!=(n>=2)||b.Panel2.Visible!=(n==3)||File.ReadAllText(config)!=n.ToString()||a.Top<header.Bottom)Environment.Exit(2);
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
 bool wasMinimized=false;
 f.Resize+=delegate{
   if(f.WindowState==FormWindowState.Minimized){wasMinimized=true;return;}
   if(wasMinimized&&ready&&!f.signedOut&&!f.sidebarLoad.Pending&&
      (f.names.Length==0||f.elapsed.ElapsedMilliseconds-f.lastList>=900000)){
      f.names=new string[0];f.catalog=new ChatCatalog();
      f.sidebarLoad.Arm(f.elapsed.ElapsedMilliseconds);
      f.RefreshMenus();
   }
   wasMinimized=false;
 };
 var persist=new Timer{Interval=450};
 persist.Tick+=delegate{if(ready&&!f.closing)f.Checkpoint(sessionPath,paneCount,a,b,false);};
 f.Shown+=delegate{try{
 f.sidebarLoad.Arm(f.elapsed.ElapsedMilliseconds);
 a.SplitterDistance=a.Width/3;b.SplitterDistance=b.Width/2;
 var ps=new[]{a.Panel1,b.Panel1,b.Panel2};
 var args=Environment.GetCommandLineArgs();
 bool reconnect=source!=null || (args.Length==3&&args[1]=="--reconnect");
 if(source!=null){
   f.desktopPath=source.desktopPath;
   f.BeginRecovery();
   for(int i=0;i<3;i++)f.Attach(ps[i],IntPtr.Zero,i);
 }else if(reconnect){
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
 var saved=ReadSession(sessionPath);
 int configured=0,restoreTitles;
 if(File.Exists(config))int.TryParse(File.ReadAllText(config),out configured);
 int startupCount=FramePolicy.StartupPaneCount(configured,saved==null?0:saved.Count,out restoreTitles);
 layout(startupCount);
 if(saved!=null){
   f.lastSaved=saved.Pack();
   f.PerformLayout();applyRatios(saved);
   // Apply again after WinForms completes its initial DPI and panel layout.
   f.BeginInvoke((Action)delegate{
     if(f.closing||paneCount!=startupCount)return;
     applyRatios(saved);
   });
   for(int i=0;i<restoreTitles;i++){
     f.remembered[i]=saved.Chats[i];
     if(!reconnect)f.menus[i].ResumeLast(saved.Chats[i]);
   }
 }
 ready=true;persist.Start();f.StartQuota();f.ObserveNotifications(()=>paneCount,layout);
 }catch(Exception e){try{File.WriteAllText(FramePolicy.PathFor("error.log",windowIndex),e.Message);}catch(IOException){}
 f.Close();}};
 f.FormClosing+=delegate{
   f.StopQuota();
   f.closing=true;f.FinishOpening();persist.Stop();
   try{if(ready)f.Checkpoint(sessionPath,paneCount,a,b,true);}
   finally{f.restore();}
 };
 f.FormClosed+=delegate{
   persist.Dispose();
   Groups.Remove(f);
   if(Groups.Count==0)Application.ExitThread();
 };
 Groups.Add(f);
 f.Show();

 }
}

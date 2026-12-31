using System;
using System.Linq;
class MultiWindowTests {
 static int count;
 static void Check(bool ok,string text){if(!ok)throw new Exception(text);count++;}
 static int Main(){
  try{
   Check(FramePolicy.Next(new int[0])==0,"first frame");
   Check(FramePolicy.Next(new[]{0})==1,"second frame");
   Check(FramePolicy.Next(new[]{1,2})==0,"reopen first");
   Check(FramePolicy.Next(new[]{0,2,3})==1,"reuse second slot");
   Check(FramePolicy.Next(Enumerable.Range(0,8))==-1,"bridge slot limit");
   Check(FramePolicy.PathFor("last-session.txt",0)=="last-session.txt","legacy session");
   Check(FramePolicy.PathFor("last-session.txt",1)=="last-session-2.txt","isolated session");
   Check(FramePolicy.PathFor("handles.txt",2)=="handles-3.txt","isolated handles");
   Check(FramePolicy.PathFor("layout.txt",1)=="layout-2.txt","isolated layout");
   var screens=new[]{"A","B","C"};
   Check(FramePolicy.Monitor(screens,new[]{"A"},"","A")=="B","unused monitor");
   Check(FramePolicy.Monitor(screens,new[]{"A"},"C","A")=="C","saved monitor");
   Check(FramePolicy.Monitor(screens,new[]{"A"},"gone","A")=="B","disconnected display");
   Check(FramePolicy.Monitor(new[]{"B"},new[]{"B"},"A","B")=="B","one screen");
   Check(FramePolicy.Monitor(screens,screens,"","C")=="C","fallback to current");
   Check(FramePolicy.Monitor(screens,new[]{"A"},"A","C")=="A","respect explicit monitor");
   Check(FramePolicy.Match(0,0,0,true),"first seed");
   Check(!FramePolicy.Match(0,1,0,false),"never take unrelated window");
   Check(!FramePolicy.Match(1,1,0,true),"other frame release");
   Check(!FramePolicy.Match(5,1,0,true),"do not switch slots");
   Check(FramePolicy.Match(5,1,1,false),"can rebind own slot");
   Check(Enumerable.Range(0,8).Select(x=>FramePolicy.Tag(x,2)).Distinct().Count()==8,"unique marks");
   Check(FramePolicy.Fresh(new long[]{7,8,9,11},new long[]{7,8,9})==11,"one new window");
   Check(FramePolicy.Fresh(new long[]{7,8,9},new long[]{7,8,9})==0,"no new windows");
   Check(FramePolicy.Fresh(new long[]{1,3,4},new long[]{1})==0,"ambiguous windows");
   Check(!FramePolicy.OpenExpired(29999)&&FramePolicy.OpenExpired(30000),"an open request ends at its deadline even when minimized");
   var reserved=FramePolicy.Tag(1,2);
   Check(FramePolicy.Match(reserved,1,2,false)&&!FramePolicy.Match(reserved,0,2,true),"unattached reservation belongs only to the requesting pane");
   Check(FramePolicy.AllowUnmarked(true,false,true),"a sole surviving group can adopt an unmarked Codex window");
   Check(FramePolicy.AllowUnmarked(false,true,false),"oldest available group can seed recovery when all applications are gone");
   Check(!FramePolicy.AllowUnmarked(false,false,false)&&!FramePolicy.AllowUnmarked(false,true,true),"only one group can seed startup during recovery");
   Check(FramePolicy.SourceAvailable(true,false,true,0),"minimized owner may lend its attached source");
   Check(!FramePolicy.SourceAvailable(true,false,false,0),"collapsed attached pane is not a normal source");
   Check(FramePolicy.SourceAvailable(false,true,false,reserved),"released tagged window may lend the command");
   Check(!FramePolicy.SourceAvailable(false,true,false,0),"unrelated detached window cannot lend the command");
   int restore;
   Check(FramePolicy.StartupPaneCount(3,1,out restore)==3&&restore==1,"three selected panes survive a last session with only one verified title");
   Check(FramePolicy.StartupPaneCount(1,3,out restore)==1&&restore==1,"only visible panes restore prior titles");
   Check(FramePolicy.StartupPaneCount(9,2,out restore)==2&&restore==2,"invalid layout falls back to the verified session");
   Check(FramePolicy.StartupPaneCount(0,0,out restore)==3&&restore==0,"default layout starts without invented titles");
   Console.WriteLine("PASS "+count+" multi-window routing, files, monitors, ownership and creation checks");return 0;
  }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
 }
}

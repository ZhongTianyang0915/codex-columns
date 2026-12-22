using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.IO;

static class AutoListTests {
 static void Expect(bool ok,string message){
   if(!ok){Console.WriteLine("FAIL "+message);Environment.Exit(10);}
   Console.WriteLine("PASS "+message);
 }
 [STAThread]static void Main(){
   try{Run();}catch(Exception e){
     var x=e.GetBaseException();Console.WriteLine("Error "+x.GetType().FullName+" "+x.Message);
     Console.WriteLine(x.StackTrace);Environment.Exit(2);
   }
 }
 static void Run(){
   var t=typeof(Columns);
   var loader=t.Assembly.GetType("SidebarLoad");
   Expect(loader!=null,"shared list loader exists");
   var schedule=new SidebarLoad();
   schedule.Arm(1000);
   Expect(schedule.Start(2000,true,false)==0&&schedule.Start(2400,false,false)==0,"wait for loading and busy panes");
   Expect(schedule.Start(2500,true,true)==0,"prefer a background pane");
   var first=schedule.Start(2500,true,false);
   Expect(first!=0&&schedule.Start(5000,true,false)==0,"never open multiple sidebars");
   schedule.Finished(first,5000);
   Expect(schedule.Start(6600,true,false)==0,"back off after no results");
   var second=schedule.Start(7500,true,false);schedule.Finished(second,7800);
   var third=schedule.Start(13200,true,false);schedule.Finished(third,13800);
   Expect(second!=0&&third!=0&&!schedule.Pending&&schedule.Start(60000,true,false)==0,"stop after three attempts");
   schedule.Arm(62000);
   var old=schedule.Start(68000,true,true);
   schedule.Arm(70000,false);schedule.Finished(old,74000);
   Expect(old!=0&&!schedule.Pending,"sign-out cancels a pending old read");
   schedule.Arm(75000);
   var fresh=schedule.Start(79000,true,false);
   schedule.Finished(old,80000);
   Expect(fresh!=old&&schedule.Start(85000,true,false)==0,"ignore late completion after account switch");
   schedule.Satisfied();schedule.Finished(fresh,87000);
   Expect(!schedule.Pending&&schedule.Start(200000,true,false)==0,"do not keep reopening a settled list");
   string fake=Path.Combine(Path.GetTempPath(),"ColumnsWatcherTest-"+Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(fake);
   try{
     using(var monitor=new QuotaChangeMonitor(fake)){
       int firstRevision=monitor.Revision;
       File.WriteAllText(Path.Combine(fake,"auth.json"),"{}");
       Expect(System.Threading.SpinWait.SpinUntil(()=>monitor.Revision!=firstRevision,2500),"detect a simulated same-process account change");
     }
   }finally{File.Delete(Path.Combine(fake,"auth.json"));Directory.Delete(fake);}
   const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
   using(var form=new Columns()){
     Func<string,object> field=n=>t.GetField(n,flags).GetValue(form);
     Action<string,object> assign=(n,v)=>t.GetField(n,flags).SetValue(form,v);
     Action<string,object[]> call=(n,vs)=>t.GetMethod(n,flags).Invoke(form,vs);
     var panes=(PaneMenu[])field("menus");
     for(int i=0;i<3;i++)panes[i]=new PaneMenu{CanRefresh=true};
     call("AcceptHistory",new object[]{1L,new[]{"A","B","C","D"}});
     call("RefreshMenus",new object[0]);
     Expect(panes.All(m=>m.Items.Count==6),"one history updates all menus");
     assign("lastList",-900010L);
     call("RefreshMenus",new object[0]);
     Expect(!((SidebarLoad)field("sidebarLoad")).Pending&&panes.All(m=>m.Items.Count==6),"status polls must not reopen the sidebar every 15 minutes");
     var oldGeneration=(int)field("generation");
     panes[0].Busy=true;
     assign("requestNumber",2L);
     call("AccountListChanged",new object[0]);
     Expect((int)field("generation")!=oldGeneration&&!panes[0].Busy,"old navigation cannot commit after account change");
     Expect(!(bool)t.GetMethod("CanReadAccount",flags).Invoke(form,new object[0]),"block reads throughout the account settling interval");
     Expect(((string[])field("names")).Length==0,"account signal clears old cache");
     call("AcceptHistory",new object[]{2L,new[]{"Old account"}});
     Expect(((string[])field("names")).Length==0,"late old-account result ignored");
     call("AcceptHistory",new object[]{3L,new[]{"Too early"}});
     Expect(((string[])field("names")).Length==0,"wait for account UI to settle");
     assign("waitForAccount",0L);
     Expect((bool)t.GetMethod("CanReadAccount",flags).Invoke(form,new object[0]),"allow reads after the settling interval");
     call("AcceptHistory",new object[]{4L,new[]{"New chat A","New chat B","New chat C"}});
     call("RefreshMenus",new object[0]);
     Expect(panes.All(m=>m.Items.Count==5&&!m.Items.Contains("A")&&m.Items.Contains("New chat C")),"replace old account titles in every pane");
     call("ResetDesktop",new object[]{true});
     var state=(SidebarLoad)field("sidebarLoad");
     Expect(!state.Pending&&panes.All(m=>m.Items.Count==2),"logout clears all pane menus");
     call("ResetDesktop",new object[]{false});
     Expect(state.Pending,"queue one refresh on sign-in");
     call("AcceptHistory",new object[]{6L,new string[0]});
     Expect(state.Pending,"empty initial history must not cancel retry");
     call("AcceptHistory",new object[]{7L,new[]{"V","W","Y","Z"}});
     Expect(!state.Pending,"live sidebar prevents redundant auto-open");
     foreach(var pane in panes)pane.Dispose();
   }
 }
}

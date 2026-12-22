using System;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class CategoryTests {
 static void Check(bool ok,string name){
   Console.WriteLine((ok?"PASS ":"FAIL ")+name);
   if(!ok)Environment.Exit(2);
 }
 [STAThread]static void Main(){
   var t=typeof(Columns);
   Check(t.Assembly.GetType("ChatCatalog")!=null,"sidebar returns category metadata");
   const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
   using(var f=new Columns()){
     Func<string,object> field=n=>t.GetField(n,flags).GetValue(f);
     Action<string,object[]> call=(n,vs)=>t.GetMethod(n,flags).Invoke(f,vs);
     var boxes=(PaneMenu[])field("menus");
     for(int i=0;i<3;i++)boxes[i]=new PaneMenu{CanRefresh=true};
     var current=(string[])field("current");
     current[0]="B";current[1]="A";current[2]="Outside";
     var sample=new ChatCatalog();
     sample.Section("Empty"); sample.Section("Notes"); sample.Add("A"); sample.Add("A");
     sample.Section("Ideas"); sample.Add("B");sample.Add("C");
     Check(sample.Titles.SequenceEqual(new[]{"A","B","C"}),"first occurrence and sidebar order preserved");
     call("AcceptCatalog",new object[]{1L,sample});
     call("RefreshMenus",new object[0]);
     foreach(var b in boxes){
       Check(b.Items.Count==6&&b.Items[0].ToString().Contains("New chat")&&b.Items[5].ToString().Contains("Refresh"),"action rows stay separate");
       Check(b.GroupAt(0)==null&&b.GroupAt(1)=="Notes"&&b.GroupAt(2)=="Ideas"&&b.GroupAt(3)=="Ideas"&&b.GroupAt(4)=="Open panes"&&b.GroupAt(5)==null,"matched categories and fallback");
     }
     Check(boxes[0].SelectedIndex==2&&boxes[0].SelectedItem.ToString()=="B"&&boxes[1].SelectedIndex==1&&boxes[2].SelectedIndex==4,"exact titles stay selected");
     var updated=new ChatCatalog();
     updated.Section("Renamed");updated.Add("A");updated.Section("Ideas");updated.Add("B");updated.Add("C");
     Check(!updated.SameAs(sample),"settling checks category changes");
     call("AcceptCatalog",new object[]{2L,updated});call("RefreshMenus",new object[0]);
     Check(boxes.All(b=>b.GroupAt(1)=="Renamed"&&b.SelectedIndex>0),"rename updates all menus without changing selection");
     call("AcceptCatalog",new object[]{1L,sample}); call("RefreshMenus",new object[0]);
     Check(boxes.All(b=>b.GroupAt(1)=="Renamed"),"ignore obsolete categories");
     call("AcceptHistory",new object[]{3L,new[]{"A","B","C"}});
     call("RefreshMenus",new object[0]);
     Check(boxes.All(b=>b.GroupAt(1)==null),"no heading means a plain list");
     call("AcceptCatalog",new object[]{4L,updated});call("RefreshMenus",new object[0]);
     call("ResetDesktop",new object[]{true});
     Check(boxes.All(b=>b.GroupAt(1)==null&&b.Items.Count==2),"clear category data on logout");
     foreach(var b in boxes)b.Dispose();
   }
 }
}

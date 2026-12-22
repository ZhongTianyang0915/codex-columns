using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class TaskbarTests {
 const int AppWindow=0x40000, ExStyle=-20;
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int n);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int n,int value);
 [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int n);
 [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h,int n,IntPtr value);
 static void Check(bool ok,string name){
   Console.WriteLine((ok?"PASS ":"FAIL ")+name);
   if(!ok)Environment.Exit(2);
 }
 [STAThread]static void Main(){
   var method=typeof(Columns).GetMethod("SyncTaskbar",BindingFlags.NonPublic|BindingFlags.Static);
   Check(method!=null,"pane taskbar synchronization exists");
   using(var host=new Form())
   using(var pane=new Form())
   using(var other=new Form()){
     var frame=host.Handle;
     var view=pane.Handle;
     var pid=Process.GetCurrentProcess().Id;
     int original=GetWindowLong(view,ExStyle)|AppWindow;
     Action<IntPtr,int,bool> sync=(owner,child,first)=>method.Invoke(null,new object[]{view,owner,child,first});
     SetWindowLong(view,ExStyle,original);
     sync(frame,pid,true);
     Check(GetWindowLong(view,ExStyle)==original,"an independent window keeps its button");
     SetWindowLongPtr(view,-8,frame);
     Check(GetWindow(view,4)==frame,"fixture owned");
     sync(other.Handle,pid,false);
     Check(GetWindowLong(view,ExStyle)==original,"other owner untouched");
     sync(frame,pid+1,true);
     Check(GetWindowLong(view,ExStyle)==original,"recycled process rejected");
     sync(frame,pid,true);
     Check(GetWindowLong(view,ExStyle)==(original&~AppWindow),"only taskbar override removed at attach");
     int restored=original|0x20;
     SetWindowLong(view,ExStyle,restored);
     sync(frame,pid,false);
     Check(GetWindowLong(view,ExStyle)==(restored&~AppWindow),"later style reset repaired without losing other flags");
     sync(frame,pid,false);
     Check(GetWindowLong(view,ExStyle)==(restored&~AppWindow)&&GetWindow(view,4)==frame,"repeat check preserves owner and style");
     SetWindowLongPtr(view,-8,IntPtr.Zero);
     SetWindowLong(view,ExStyle,original);
     sync(frame,pid,false);
     Check(GetWindowLong(view,ExStyle)==original,"detached window left alone");
     sync(IntPtr.Zero,pid,false);
     Check(GetWindowLong(view,ExStyle)==original,"no owner cannot match a detached pane");
   }
 }
}

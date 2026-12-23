using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class FrameTests {
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int style);
 [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h,int index,IntPtr value);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int a,out int v,int size);
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
 static void Check(bool pass,string name){
   Console.WriteLine((pass?"PASS ":"FAIL ")+name);
   if(!pass)Environment.Exit(1);
 }
 [STAThread] static void Main(){
   var c=new Columns.DisplaySettle();
   Check(c.Ready(0),"first layout is immediate");
   c.Change(1000);
   Check(!c.Ready(1250),"hold moves during a resolution change");
   c.Change(1280);
   Check(!c.Ready(1560)&&c.Revision==2,"consecutive DPI changes share the last deadline");
   Check(!c.Ready(1729)&&c.Ready(1730),"resume 450 ms after the final event");
   Check(!c.CanArrange(1729,false)&&!c.CanArrange(1750,true)&&c.CanArrange(1750,false),"hold reconnect and taskbar work while settling or minimized");
   Check(Columns.PaneFrame.Style(0x14c70000)==unchecked((int)0x94000000),"recover borderless style");
   Check(Columns.PaneFrame.Style(0x04c70000)==unchecked((int)0x84000000),"keep hidden pane hidden");
   int flags=Columns.PaneFrame.PositionFlags(false,false,false);
   Check(flags==0,"no positioning or frame recalculation for unchanged pane");
   flags=Columns.PaneFrame.PositionFlags(true,false,false);
   Check((flags&0x214)==0x214&&(flags&0x60)==0,"ordinary resize preserves focus and stacking without SHOW or FRAMECHANGED");
   flags=Columns.PaneFrame.PositionFlags(false,true,false);
   Check((flags&0x237)==0x237&&(flags&0x40)==0,"style-only refresh leaves size and visibility alone");
   Check((Columns.PaneFrame.PositionFlags(false,false,true)&0x40)!=0,"restore hidden pane on request");
   using(var owner=new Form())
   using(var other=new Form())
   using(var pane=new Form()){
     var frame=owner.Handle;
     var h=pane.Handle;
     int pid=Process.GetCurrentProcess().Id;
     int before=GetWindowLong(h,-16);
     var f=new Columns.PaneFrame();
     int corner=2;
     int initialNc;
     bool hadNc=DwmGetWindowAttribute(h,1,out initialNc,4)==0&&initialNc!=0;
     bool supported=DwmSetWindowAttribute(h,33,ref corner,4)==0;
     Check(!f.Repair(h,frame,pid,0,true)&&GetWindowLong(h,-16)==before,"standalone window untouched");
     SetWindowLongPtr(h,-8,frame);
     Check(!f.Repair(h,other.Handle,pid,0,true)&&GetWindowLong(h,-16)==before,"wrong host ignored");
     Check(!f.Repair(h,frame,pid+1,0,true)&&GetWindowLong(h,-16)==before,"wrong process ignored");
     Check(f.Repair(h,frame,pid,0,true)&&GetWindowLong(h,-16)==Columns.PaneFrame.Style(before),"owned pane repaired");
     int actual;
     if(supported&&DwmGetWindowAttribute(h,33,out actual,4)==0)
       Check(actual==1,"square corners while attached");
     Check(!f.Repair(h,frame,pid,250,false),"no immediate redundant repair");
     SetWindowLong(h,-16,before);
     Check(!f.Repair(h,frame,pid,400,false)&&GetWindowLong(h,-16)==before,"ignore transient frame changes during backoff");
     Check(f.Repair(h,frame,pid,450,true),"settled display change bypasses the polling delay");
     SetWindowLong(h,-16,before);
     Check(f.Repair(h,frame,pid,2500,false)&&GetWindowLong(h,-16)==Columns.PaneFrame.Style(before),"later style reset corrected");
     Check(!f.Repair(h,frame,pid,5000,false),"stable window avoids frame recalculation");
     SetWindowLongPtr(h,-8,IntPtr.Zero);
     f.Release(h,frame,pid);
     if(supported&&DwmGetWindowAttribute(h,33,out actual,4)==0)
       Check(actual==1,"lost ownership blocks stale release");
     SetWindowLongPtr(h,-8,frame);
     Check(f.Matches(h,frame,pid)&&!f.Matches(h,other.Handle,pid)&&!f.Matches(h,frame,pid+1),"reuse the frame snapshot only for the same returning window");
     if(supported){
       DwmSetWindowAttribute(h,33,ref corner,4);
       f.Repair(h,frame,pid,7500,false);
       if(DwmGetWindowAttribute(h,33,out actual,4)==0)Check(actual==1,"later corner reset corrected");
     }
     f.Release(h,other.Handle,pid);
     if(supported&&DwmGetWindowAttribute(h,33,out actual,4)==0)
       Check(actual==1,"wrong host cannot release a pane");
     f.Release(h,frame,pid);
     if(supported&&DwmGetWindowAttribute(h,33,out actual,4)==0)
       Check(actual==2,"original corner preference restored");
     SetWindowLongPtr(h,-8,IntPtr.Zero);
     SetWindowLong(h,-16,before);
     if(hadNc&&DwmGetWindowAttribute(h,1,out actual,4)==0)
       Check(actual!=0,"original non-client rendering restored with original style");
     Check(!f.Repair(h,frame,pid,9000,false)&&GetWindowLong(h,-16)==before,"detached window untouched");
     if(supported){
       SetWindowLongPtr(h,-8,frame);
       var again=new Columns.PaneFrame();
       again.Repair(h,frame,pid,10000,true);
       int changed=3;
       if(DwmSetWindowAttribute(h,33,ref changed,4)==0){
         again.Release(h,frame,pid);
         if(DwmGetWindowAttribute(h,33,out actual,4)==0)
           Check(actual==3,"detach respects a later app corner preference");
       }
       SetWindowLongPtr(h,-8,IntPtr.Zero);
       SetWindowLong(h,-16,before);
     }
   }
 }
}

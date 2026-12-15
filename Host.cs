using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
class Columns:Form {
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
 static bool Valid(IntPtr h){int pid;return GetWindowThreadProcessId(h,out pid)!=0 && Process.GetProcessById(pid).ProcessName=="ChatGPT";}
 [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h,int n,IntPtr v);
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 bool closing;
 Action restore=delegate{};
 SplitContainer Split(Control p){
 var s=new SplitContainer{Dock=DockStyle.Fill,SplitterWidth=7,BackColor=Color.FromArgb(36,88,52)};
 p.Controls.Add(s);return s;
 }
 void Attach(Control p,IntPtr h,int index){
 if(!Valid(h)||GetParent(h)!=IntPtr.Zero)throw new Exception("Window unavailable");
 var panel=new Panel{Dock=DockStyle.Fill,BackColor=Color.Black};
 var box=new ComboBox{Dock=DockStyle.Top,Font=new Font("Segoe UI",11),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(11,27,17),ForeColor=Color.LightGreen};
 box.Items.AddRange(File.ReadAllLines("names.txt"));box.SelectedIndex=-1;
 p.Controls.Add(panel);p.Controls.Add(box);
 box.SelectionChangeCommitted+=delegate{
 if(!Valid(h))return;
 int i=box.SelectedIndex;box.Enabled=false;
 var proc=new Process{StartInfo=new ProcessStartInfo("powershell.exe","-NoProfile -ExecutionPolicy Bypass -File Switch.ps1 "+h+" @"+i){UseShellExecute=false,CreateNoWindow=true},EnableRaisingEvents=true};
 proc.Exited+=delegate{if(!IsDisposed)BeginInvoke((Action)delegate{box.Enabled=true;if(proc.ExitCode!=0)box.SelectedIndex=-1;proc.Dispose();});};proc.Start();
 };
 ShowWindow(h,9);Rectangle r;GetWindowRect(h,out r);int style=GetWindowLong(h,-16);int ex=GetWindowLong(h,-20);
 restore+=delegate{if(!Valid(h)||GetParent(h)!=Handle)return;SetWindowLongPtr(h,-8,IntPtr.Zero);SetWindowLong(h,-20,ex);SetWindowLong(h,-16,style);SetWindowPos(h,IntPtr.Zero,r.X,r.Y,r.Width-r.X,r.Height-r.Y,0x74);};
 SetWindowLongPtr(h,-8,Handle);
 if(GetParent(h)!=Handle)throw new Exception("Cannot assign owner");
 SetWindowLong(h,-16,(style&0x3f30ffff)|unchecked((int)0x80000000));
 SetWindowLong(h,-20,ex&~0x40000);

 bool hidden=false;
 Action size=delegate{
   if(closing||GetParent(h)!=Handle||WindowState==FormWindowState.Minimized)return;
   if(!panel.Visible){if(!hidden)ShowWindow(h,0);hidden=true;return;}
   var pt=panel.PointToScreen(Point.Empty);
   if(panel.Width>0&&panel.Height>0)SetWindowPos(h,IntPtr.Zero,pt.X,pt.Y,panel.Width,panel.Height,0x74);
   hidden=false;
 };
 panel.Resize+=delegate{size();};panel.VisibleChanged+=delegate{size();};
 Move+=delegate{size();};Resize+=delegate{size();};
 var timer=new Timer{Interval=300};
 timer.Tick+=delegate{
   if(closing||!Valid(h)){timer.Stop();return;}
   if(WindowState==FormWindowState.Minimized)return;
   Rectangle bounds;GetWindowRect(h,out bounds);var pt=panel.PointToScreen(Point.Empty);
   if(hidden==panel.Visible||bounds.X!=pt.X||bounds.Y!=pt.Y||bounds.Width-pt.X!=panel.Width||bounds.Height-pt.Y!=panel.Height)size();
 };
 timer.Start();FormClosed+=delegate{timer.Dispose();};size();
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
 Action<int> layout=delegate(int count){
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
 if(test){
   f.WindowState=FormWindowState.Normal;f.ShowInTaskbar=false;f.Opacity=0;
   f.Shown+=delegate{
      foreach(int n in new[]{3,1,2,3,2,1,3}){
        buttons[n-1].PerformClick();f.PerformLayout();
        if(!a.Panel1.Visible||b.Panel1.Visible!=(n>=2)||b.Panel2.Visible!=(n==3)||File.ReadAllText(config)!=n.ToString()||a.Top<bar.Bottom)Environment.Exit(2);
      }
      f.Close();
   };Application.Run(f);return;
 }
 f.Shown+=delegate{try{
 a.SplitterDistance=a.Width/3;b.SplitterDistance=b.Width/2;
 var ps=new[]{a.Panel1,b.Panel1,b.Panel2};var ids=File.ReadAllLines("handles.txt");
 for(int i=0;i<3;i++)f.Attach(ps[i],new IntPtr(int.Parse(ids[i])),i);
 int count=3;if(File.Exists(config))int.TryParse(File.ReadAllText(config),out count);layout(count);
 }catch(Exception e){File.WriteAllText("error.log",e.Message);f.Close();}};
 f.FormClosing+=delegate{f.closing=true;f.restore();};Application.Run(f);
 }
}

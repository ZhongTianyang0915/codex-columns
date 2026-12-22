using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

// Called on the UI thread. A reply for an old desktop generation must never
// replace the active reading, even if the new process reuses its window handle.
internal sealed class QuotaSchedule
{
    private long dueAt;
    private int ticket;
    private bool busy;
    public bool Due(long ms) { return !busy && ms >= dueAt; }
    public int Ticket() { return ticket; }
    public void Start(long ms) { ++ticket; busy = true; dueAt = ms + 60000; }
    public void Invalidate() { ++ticket; busy = false; dueAt = 0; }
    public bool Finish(int id)
    {
        if (id != ticket || !busy) return false;
        busy = false;
        return true;
    }
}

// The only RPC after initialization is account/rateLimits/read. A short-lived
// stdio client picks up the current login without opening a port or reading an
// authentication file. No payloads or account identifiers are logged.
internal sealed class QuotaReader : IDisposable
{
    private readonly object sync = new object();
    private Process child;
    private bool cancelled;

    internal static string Bundled(string path)
    {
        if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,
            @"\A[A-Za-z]:\\(?:Program Files\\)?WindowsApps\\OpenAI\.Codex_\d+\.\d+\.\d+\.\d+_x64__2p2nqsd0c76g0\\app\\ChatGPT\.exe\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return null;
        string exe = Path.Combine(Path.GetDirectoryName(path), "resources", "codex.exe");
        return File.Exists(exe) ? exe : null;
    }

    internal static long Now() { return (DateTime.UtcNow.Ticks - 621355968000000000L) / TimeSpan.TicksPerSecond; }

    public void Dispose()
    {
        lock (sync)
        {
            cancelled = true;
            if (child != null)
                try { if (!child.HasExited) child.Kill(); } catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
        }
    }

    internal static QuotaModel Exchange(TextReader input, TextWriter output, long now)
    {
        var json = new JavaScriptSerializer { MaxJsonLength = 524288, RecursionLimit = 48 };
        output.WriteLine(@"{""jsonrpc"":""2.0"",""id"":1,""method"":""initialize"",""params"":{""clientInfo"":{""name"":""codex_columns"",""title"":""Codex Columns"",""version"":""4.5.0""},""capabilities"":{}}}");
        output.Flush();
        int expected = 1;
        for (int step = 0; step < 96; ++step)
        {
            string line = input.ReadLine();
            if (line == null || line.Length > 524288) return null;
            if (String.IsNullOrWhiteSpace(line)) continue;
            var response = json.DeserializeObject(line) as IDictionary<string, object>;
            if (response == null) continue;
            object id, result, method;
            if (response.TryGetValue("method", out method))
            {
                if (String.Equals(method as string, "account/updated", StringComparison.Ordinal) && expected == 2)
                    return null;
                continue;
            }
            if (!response.TryGetValue("id", out id) || !Object.Equals(id, expected)) continue;
            if (response.ContainsKey("error") || !response.TryGetValue("result", out result) || !(result is IDictionary<string, object>)) return null;
            if (expected == 2) return QuotaModel.Parse(json.Serialize(result), now);
            output.WriteLine(@"{""jsonrpc"":""2.0"",""method"":""initialized"",""params"":{}}");
            output.WriteLine(@"{""jsonrpc"":""2.0"",""id"":2,""method"":""account/rateLimits/read""}");
            output.Flush();
            expected = 2;
        }
        return null;
    }

    public QuotaModel Read(string desktop)
    {
        try
        {
            string exe = Bundled(desktop);
            if (exe == null) return null;
            var options = new ProcessStartInfo {
                FileName = exe, Arguments = "app-server --listen stdio://",
                WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var p = new Process { StartInfo = options })
            using (var watchdog = new System.Threading.Timer(delegate { Dispose(); }, null, 15000, Timeout.Infinite))
            {
                try
                {
                    lock (sync)
                    {
                        if (cancelled || !p.Start()) return null;
                        child = p;
                    }
                    p.ErrorDataReceived += delegate { };
                    p.BeginErrorReadLine();
                    var response = Exchange(p.StandardOutput, p.StandardInput, Now());
                    p.StandardInput.Close();
                    if (!p.WaitForExit(1500)) Dispose();
                    return response;
                }
                finally
                {
                    Dispose();
                    lock (sync) child = null;
                }
            }
        }
        catch (Exception) { return null; }
    }
}

// Detect same-process sign-in changes in file-backed Codex homes. Subscribe
// only to directory notifications. Never open the login file or log paths.
internal sealed class QuotaChangeMonitor : IDisposable
{
    private FileSystemWatcher watcher;
    private int revision;
    public int Revision { get { return Volatile.Read(ref revision); } }
    public QuotaChangeMonitor(string home)
    {
        try
        {
            if (String.IsNullOrEmpty(home) || !Path.IsPathRooted(home) || home.StartsWith(@"\\") || !Directory.Exists(home)) return;
            watcher = new FileSystemWatcher(home, "auth.json");
            watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite;
            watcher.Changed += Changed;
            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Renamed += Changed;
            watcher.Error += delegate { Interlocked.Increment(ref revision); };
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception) { Dispose(); }
    }
    private void Changed(object sender, FileSystemEventArgs args) { Interlocked.Increment(ref revision); }
    public void Dispose()
    {
        if (watcher != null) watcher.Dispose();
        watcher = null;
    }
}

// An owned, non-activating caption accessory. Windows still handles dragging,
// double-click, snap controls and system buttons on the original title bar.
internal sealed class QuotaCaption : Form
{
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int what, uint dpi);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point p);
    private readonly Form host;
    private readonly ToolTip tip = new ToolTip { ShowAlways = true, AutoPopDelay = 20000 };
    private readonly Color[] tones = {
        Color.FromArgb(113, 237, 162), Color.FromArgb(253, 216, 99),
        Color.FromArgb(255, 159, 72), Color.FromArgb(255, 104, 107)
    };
    private readonly Color muted = Color.FromArgb(153, 182, 163);
    private string[] labels = new string[0];
    private int[] levels = new int[0], widths = new int[0];
    private string details = "", painted = "";
    private bool hovering;
    private long hoverAt, shownAt;
    private uint screenDpi;
    private Font face;
    private int inset, gap, dot, format;
    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
        TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

    internal QuotaCaption(Form owner)
    {
        host = owner;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(5,14,9);
        AccessibleRole = AccessibleRole.StaticText;
        ControlBox = false;
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
            return p;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; } // HTTRANSPARENT
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { tip.Dispose(); if (face != null) { face.Dispose(); face = null; } }
        base.Dispose(disposing);
    }

    internal static int Fit(int available, int full, int compact, int minimal)
    {
        return full <= available ? 0 : compact <= available ? 1 : minimal <= available ? 2 : 3;
    }
    private static string Local(int lang, string en, string cn, string tw)
    {
        return lang==1 ? cn : lang==2 ? tw : en;
    }
    private int SizeFor(string[] text, out int[] each)
    {
        each = text.Select(t => TextRenderer.MeasureText(t, face, new Size(32767,1024),
            TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + dot + inset + 3).ToArray();
        return each.Sum() + gap * Math.Max(0, text.Length - 1) + 2 * inset;
    }
    public void Conceal()
    {
        EndHover();
        if (Visible) Hide();
        painted = ""; details = ""; AccessibleName = "";
        labels = new string[0];
    }
    private void EndHover()
    {
        if (hovering) tip.Hide(host);
        hovering = false; hoverAt = 0; shownAt = 0;
    }
    public void Hover(long tick)
    {
        if (!Visible || String.IsNullOrEmpty(details) || host.IsDisposed) return;
        var pos = Cursor.Position;
        if (!Bounds.Contains(pos)) { EndHover(); return; }
        var w = WindowFromPoint(pos);
        if (w != host.Handle && w != Handle) { EndHover(); return; }
        if (hoverAt == 0) hoverAt = tick;
        if (tick - hoverAt < 350 || (hovering && tick - shownAt < 10000)) return;
        hovering = true; shownAt = tick;
        var anchor = host.PointToClient(new Point(Left, Bottom));
        anchor.X = Math.Max(0, Math.Min(anchor.X, host.ClientSize.Width - (int)(380 * screenDpi / 96.0)));
        anchor.Y = Math.Max(0, anchor.Y + 4);
        tip.Show(details, host, anchor, 16000);
    }
    public void Display(QuotaModel data, int lang, bool loading, long now, long age)
    {
        if (IsDisposed || host.IsDisposed || !host.Visible || host.WindowState==FormWindowState.Minimized)
        { if (!IsDisposed) Conceal(); return; }
        uint dpi = GetDpiForWindow(host.Handle);
        if (dpi==0) dpi=96;
        if (dpi!=screenDpi)
        {
            screenDpi=dpi;
            if (face!=null) face.Dispose();
            face=new Font("Segoe UI", (float)Math.Round(13*dpi/96.0), FontStyle.Regular, GraphicsUnit.Pixel);
            inset=(int)Math.Max(5,Math.Round(7*dpi/96.0)); gap=inset*3;
            dot=(int)Math.Max(5,Math.Round(7*dpi/96.0));
        }
        string fallback=loading?Local(lang,"Quota …","额度 …","額度 …"):Local(lang,"Quota —","额度 —","額度 —");
        string[] full,compact,tiny;
        int[] colors;
        string hint;
        if (data==null)
        {
            full=compact=tiny=new[]{fallback};colors=new[]{-1};
            hint=loading?Local(lang,"Checking account quota…","正在查询账号额度…","正在查詢帳號額度…"):
                Local(lang,"Quota unavailable. Check your sign-in or connection.","暂无额度数据，请检查登录及网络。","暫無額度資料，請檢查登入及網路。");
        }
        else
        {
            full=data.Windows.Select(q=>q.Caption(lang,false)).ToArray();
            compact=data.Windows.Select(q=>q.Caption(lang,true)).ToArray();
            tiny=data.Windows.Select(q=>q.ShortCaption(lang)).ToArray();
            colors=data.Windows.Select(q=>q.Level).ToArray();
            hint=Local(lang,"Account quota","账号额度","帳號額度")+"\n"+
                String.Join("\n",data.Windows.Select(q=>q.Detail(lang,now)))+"\n"+
                Local(lang,"Updated ","更新于 ","更新於 ")+DateTime.Now.AddSeconds(-Math.Max(0,age)).ToString("HH:mm:ss");
        }
        int[] w0,w1,w2;
        int wFull=SizeFor(full,out w0),wCompact=SizeFor(compact,out w1),wTiny=SizeFor(tiny,out w2);
        var origin=host.PointToScreen(Point.Empty);
        int caption=GetSystemMetricsForDpi(4,dpi);
        int buttons=(int)Math.Ceiling(156*dpi/96.0);
        int right=origin.X+host.ClientSize.Width-buttons;
        int title=TextRenderer.MeasureText(host.Text,face).Width+(int)(56*dpi/96.0);
        int available=right-origin.X-title;
        format=Fit(available,wFull,wCompact,wTiny);
        if(format==3||caption<12){Conceal();return;}
        labels=format==0?full:format==1?compact:tiny;
        widths=format==0?w0:format==1?w1:w2;
        levels=colors;
        int total=format==0?wFull:format==1?wCompact:wTiny;
        var bounds=new Rectangle(right-total,origin.Y-caption+1,total,caption-2);
        if(Bounds!=bounds){EndHover();Bounds=bounds;}
        details=hint;
        string key=String.Join("  ",labels)+"#"+String.Join(",",colors)+"#"+dpi;
        if(key!=painted)
        {
            EndHover();
            painted=key; AccessibleName=String.Join("   ",full);
            Invalidate();
        }
        if(!Visible) Show(host);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.Clear(SystemInformation.HighContrast?SystemColors.ActiveCaption:BackColor);
        if(face==null||labels.Length==0)return;
        int x=inset;
        for(int i=0;i<labels.Length;i++)
        {
            var tone=SystemInformation.HighContrast?SystemColors.ActiveCaptionText:levels[i]<0?muted:tones[levels[i]];
            if(i>0)using(var pen=new Pen(Color.FromArgb(58,91,70)))
                g.DrawLine(pen,x-gap/2,Height/4,x-gap/2,Height*3/4);
            g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using(var brush=new SolidBrush(tone))g.FillEllipse(brush,x,(Height-dot)/2,dot,dot);
            TextRenderer.DrawText(g,labels[i],face,new Rectangle(x+dot+inset,0,widths[i]-dot-inset+2,Height),tone,Flags);
            x+=widths[i]+gap;
        }
    }
}

partial class Columns
{
    private readonly QuotaSchedule quotaClock = new QuotaSchedule();
    private readonly System.Windows.Forms.Timer quotaTimer = new System.Windows.Forms.Timer { Interval = 250 };
    private QuotaCaption quotaCaption;
    private QuotaReader quotaReader;
    private QuotaModel quotaData;
    private int quotaPid, quotaChange;
    private QuotaChangeMonitor quotaMonitor;
    private long quotaStabilize;
    private long lastQuotaTime, quotaPaintAt, quotaQueryAfter;
    private bool displayQuota, quotaTried, quotaRetry;
    private const string QuotaOff = "quota.off";

    partial void StartQuota()
    {
        displayQuota=!File.Exists(QuotaOff);
        quotaCaption=new QuotaCaption(this);
        LocationChanged+=RepositionQuota;
        SizeChanged+=RepositionQuota;
        TextChanged+=RepositionQuota;
        VisibleChanged+=RepositionQuota;
        quotaTimer.Tick+=delegate { RefreshQuota(); };
        quotaTimer.Start();
        RefreshQuota();
    }
    private void WatchQuota(bool enable)
    {
        if (!enable)
        {
            if (quotaMonitor!=null) quotaMonitor.Dispose();
            quotaMonitor=null; quotaStabilize=0; return;
        }
        if (quotaMonitor!=null) return;
        string home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if (String.IsNullOrEmpty(home))
            home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        quotaMonitor=new QuotaChangeMonitor(home);
        quotaChange=quotaMonitor.Revision;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys)
    {
        if(keys==(Keys.Control|Keys.Shift|Keys.Q) && quotaCaption!=null)
        {
            try
            {
                if(displayQuota)File.WriteAllText(QuotaOff,"off");
                else if(File.Exists(QuotaOff))File.Delete(QuotaOff);
            }
            catch(UnauthorizedAccessException) { return true; }
            catch(IOException) { return true; }
            displayQuota=!displayQuota;
            // Keep file notifications for the chat list, even with quota queries off.
            ClearQuota();RefreshQuota();
            return true;
        }
        return base.ProcessCmdKey(ref msg,keys);
    }
    private void RepositionQuota(object sender,EventArgs e)
    {
        PaintQuota();
    }
    private void PaintQuota()
    {
        if(closing||quotaCaption==null||quotaCaption.IsDisposed)return;
        if(!displayQuota||signedOut||quotaPid==0){quotaCaption.Conceal();return;}
        try
        {
            var now=QuotaReader.Now();
            quotaCaption.Display(quotaData,lang,!quotaTried,now,Math.Max(0,now-lastQuotaTime));
        }
        catch(InvalidOperationException){quotaCaption.Conceal();}
        catch(System.ComponentModel.Win32Exception){quotaCaption.Conceal();}
    }
    partial void ClearQuota()
    {
        quotaClock.Invalidate();
        quotaData=null;quotaPid=0;quotaTried=false;quotaRetry=false;
        quotaPaintAt=0;quotaQueryAfter=0;lastQuotaTime=0;
        if(quotaCaption!=null&&!quotaCaption.IsDisposed)quotaCaption.Conceal();
        if(quotaReader!=null){var old=quotaReader;quotaReader=null;old.Dispose();}
    }
    partial void StopQuota()
    {
        WatchQuota(false);
        quotaTimer.Stop();quotaTimer.Dispose();
        LocationChanged-=RepositionQuota;
        SizeChanged-=RepositionQuota;
        TextChanged-=RepositionQuota;
        VisibleChanged-=RepositionQuota;
        ClearQuota();
        if(quotaCaption!=null){quotaCaption.Dispose();quotaCaption=null;}
    }
    private int QuotaDesktop()
    {
        if(signedOut)return 0;
        for(int i=0;i<views.Length;i++)
        {
            var h=views[i];
            if(h!=IntPtr.Zero&&GetParent(h)==Handle&&menus[i]!=null&&menus[i].Enabled)
                return OwnerPid(h);
        }
        return 0;
    }
    private void RefreshQuota()
    {
        if(closing||quotaCaption==null)return;
        WatchQuota(true);
        long tick=elapsed.ElapsedMilliseconds;
        if(quotaChange!=quotaMonitor.Revision)
        {
            quotaChange=quotaMonitor.Revision;
            AccountListChanged();
            quotaStabilize=tick+1800;
        }
        if(!displayQuota)return;
        int pid=QuotaDesktop();
        if(pid!=quotaPid){ClearQuota();quotaPid=pid;PaintQuota();}
        if(pid==0)return;
        long now=QuotaReader.Now();
        if(quotaData!=null && (now<lastQuotaTime || now-lastQuotaTime>=85 ||
            quotaData.Windows.Any(x=>x.Reset.HasValue&&x.Reset.Value<=now)))
        {
            quotaData=now<lastQuotaTime||now-lastQuotaTime>=85?null:quotaData.ValidAt(now);
            quotaTried=false;quotaPaintAt=0;
            if(quotaReader==null)quotaClock.Invalidate();
        }
        if(tick>=quotaPaintAt)
        {
            quotaPaintAt=tick+1000;
            PaintQuota();
        }
        quotaCaption.Hover(tick);
        if(quotaReader!=null||!quotaClock.Due(tick)||tick<quotaQueryAfter||tick<quotaStabilize)return;
        quotaClock.Start(tick);
        int ticket=quotaClock.Ticket();
        var reader=quotaReader=new QuotaReader();
        int session=generation,revision=quotaChange;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var response=reader.Read(ProcessPath(pid));
            try
            {
                BeginInvoke((Action)delegate
                {
                    if(closing||quotaReader!=reader||!quotaClock.Finish(ticket))return;
                    quotaReader=null;
                    if(!displayQuota||session!=generation||pid!=QuotaDesktop()||quotaMonitor==null||revision!=quotaMonitor.Revision){ClearQuota();return;}
                    quotaData=response;quotaTried=true;lastQuotaTime=QuotaReader.Now();
                    // One early retry for a transient error, then the normal minute cadence.
                    if(response==null&&!quotaRetry)
                    {
                        quotaRetry=true;quotaClock.Invalidate();quotaQueryAfter=elapsed.ElapsedMilliseconds+12000;
                    }
                    else if(response!=null) quotaRetry=false;
                    PaintQuota();
                });
            }
            catch(InvalidOperationException){}
        });
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

partial class Columns
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private static NotificationWindows notifications;

    void ObserveNotifications(Func<int> count, Action<int> layout)
    {
        if (notifications == null)
            notifications = new NotificationWindows(SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext());
        notifications.Add(this, count, layout);
    }

    void InvalidateNoticeSession()
    {
        if (notifications != null) notifications.Invalidate(this);
    }

    // The bridge belongs to the UI thread and outlives whichever form opened first.
    private sealed class NotificationWindows
    {
        private sealed class Window
        {
            public Columns Host;
            public Func<int> Count;
            public Action<int> Layout;
            public int Generation;
            public int Stamp;
        }

        private readonly SortedDictionary<int, Window> windows = new SortedDictionary<int, Window>();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 650 };
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly NotificationBridge bridge;
        private readonly SynchronizationContext ui;
        private string signature;
        private int epoch, stamp, livePid;
        private bool stopped;

        public NotificationWindows(SynchronizationContext ui)
        {
            this.ui = ui;
            bridge = new NotificationBridge((slot, hwnd, ticket) =>
            {
                try { this.ui.Post(_ => Focus(slot, hwnd, ticket), null); }
                catch (InvalidOperationException) { }
            });
            timer.Tick += delegate { Publish(); };
            timer.Start();
        }

        public void Add(Columns host, Func<int> count, Action<int> layout)
        {
            int index = host.WindowIndex;
            if (index < 0 || index >= NotificationBridge.SlotCount / 3 || windows.ContainsKey(index)) return;
            windows.Add(index, new Window { Host = host, Count = count, Layout = layout,
                Generation = host.generation, Stamp = ++stamp });
            host.FormClosed += delegate { Remove(index); };
            Publish();
        }

        public void Invalidate(Columns host)
        {
            Window window;
            if (windows.TryGetValue(host.WindowIndex, out window) && window.Host == host)
                Suspend();
        }

        private void Suspend()
        {
            if (signature == null) return;
            epoch++;
            signature = null;
            // An empty frame disarms routing within the same Node worker.
            if (livePid != 0) bridge.Update(livePid, "{}");
        }

        private void Remove(int index)
        {
            windows.Remove(index);
            if (windows.Count != 0)
            {
                Publish();
                return;
            }
            stopped = true;
            timer.Dispose();
            bridge.Dispose();
            notifications = null;
        }

        private static bool Eligible(Columns host)
        {
            return !host.closing && !host.IsDisposed && !host.signedOut && !host.recovering &&
                host.CanReadAccount() && host.Enabled;
        }

        private void Publish()
        {
            if (stopped) return;
            var panes = new List<object>();
            var identities = new List<string>();
            int pid = 0;
            foreach (var pair in windows)
            {
                var window = pair.Value;
                var host = window.Host;
                if (host.generation != window.Generation)
                {
                    window.Generation = host.generation;
                    window.Stamp = ++stamp;
                }
                identities.Add("w" + pair.Key + ":" + window.Stamp);
                if (!host.closing && !host.IsDisposed && (host.signedOut || !host.CanReadAccount()))
                {
                    Suspend();
                    return;
                }
                if (!Eligible(host)) continue;
                bool frozen = host.WindowState == FormWindowState.Minimized;
                int visible = window.Count();
                for (int i = 0; i < host.views.Length; i++)
                {
                    var h = host.views[i];
                    var menu = host.menus[i];
                    Rectangle bounds;
                    if (menu == null || !host.Attached(h) || !GetWindowRect(h, out bounds)) continue;
                    int owner = OwnerPid(h);
                    if (owner <= 0) continue;
                    if (pid != 0 && owner != pid)
                    {
                        Send(0, String.Empty, panes);
                        return;
                    }
                    pid = owner;
                    int slot = pair.Key * 3 + i;
                    identities.Add(slot + ":" + h.ToInt64());
                    panes.Add(new {
                        slot = slot, stamp = window.Stamp, hwnd = h.ToInt64(), shown = i < visible, rightmost = i == visible - 1,
                        blank = host.onNewChat[i], busy = host.needsResume[i] || menu.Busy ||
                            !menu.Enabled || menu.DroppedDown || host.opening == i,
                        x = bounds.X, y = bounds.Y, w = bounds.Width - bounds.X, h = bounds.Height - bounds.Y,
                        dpi = GetDpiForWindow(h), frozen = frozen
                    });
                }
            }
            Send(pid, String.Join(",", identities), panes);
        }

        private void Send(int pid, string current, List<object> panes)
        {
            if (livePid != pid || signature != current) epoch++;
            signature = current;
            livePid = pid;
            bridge.Update(pid, pid == 0 ? null : json.Serialize(new { generation = epoch, panes = panes }));
        }

        private void Focus(int slot, long hwnd, int ticket)
        {
            if (stopped || signature == null || ticket != epoch) return;
            Publish();
            Window window;
            if (ticket != epoch || livePid == 0 || !windows.TryGetValue(slot / 3, out window)) return;
            var host = window.Host;
            int index = slot % 3;
            if (!Eligible(host) || host.generation != window.Generation) return;
            var h = host.views[index];
            if (h.ToInt64() != hwnd || !host.Attached(h) || OwnerPid(h) != livePid) return;
            if (host.WindowState == FormWindowState.Minimized) ShowWindow(host.Handle, 9);
            if (index >= window.Count()) window.Layout(index + 1);
            if (!host.Attached(h) || !host.menus[index].Visible) return;
            if (IsIconic(h)) ShowWindow(h, 4);
            host.Activate();
            SetForegroundWindow(h);
        }
    }
}

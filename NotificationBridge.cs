using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

internal sealed class NotificationBridge : IDisposable
{
    internal const int SlotCount = 24;
    private static readonly Regex CodexPath = new Regex(
        @"\A[A-Z]:\\(?:Program Files\\)?WindowsApps\\(?<package>OpenAI\.Codex_[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+_x64__2p2nqsd0c76g0)\\app\\ChatGPT\.exe\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private readonly Action<int, long, int> focus;
    private readonly AutoResetEvent changed = new AutoResetEvent(false);
    private readonly object stateLock = new object();
    private int requestedPid;
    private int requestGeneration;
    private long snapshotVersion;
    private string snapshot;
    private bool stopped;

    public NotificationBridge(Action<int, long, int> focus)
    {
        if (focus == null) throw new ArgumentNullException("focus");
        this.focus = focus;
        new Thread(Run) { IsBackground = true, Name = "Codex notification bridge" }.Start();
    }

    public void Update(int pid, string snapshot)
    {
        if (pid < 0 || (pid > 0 && !IsSnapshotLine(snapshot))) return;
        lock (stateLock)
        {
            if (stopped) return;
            if (requestedPid != pid) requestGeneration++;
            requestedPid = pid;
            this.snapshot = snapshot;
            snapshotVersion++;
            changed.Set();
        }
    }

    public void Dispose()
    {
        lock (stateLock)
        {
            if (stopped) return;
            stopped = true;
            changed.Set();
        }
    }

    internal static bool IsSnapshotLine(string value)
    {
        if (String.IsNullOrEmpty(value) || value[0] != '{' || value[value.Length - 1] != '}') return false;
        foreach (char c in value)
            if (c < ' ' || c > '~') return false;
        return true;
    }

    private bool IsCurrent(int generation)
    {
        lock (stateLock) return !stopped && generation == requestGeneration;
    }

    private void Run()
    {
        int lastGeneration = -1;
        int delay = 250;
        try
        {
            while (true)
            {
                int pid, generation;
                lock (stateLock)
                {
                    if (stopped) return;
                    pid = requestedPid;
                    generation = requestGeneration;
                }
                if (pid == 0)
                {
                    changed.WaitOne();
                    continue;
                }
                if (lastGeneration != generation)
                {
                    delay = 250;
                    lastGeneration = generation;
                }

                var attempt = Stopwatch.StartNew();
                try
                {
                    using (var identity = Identify(pid))
                    {
                        if (identity != null && IsCurrent(generation))
                            RunWorker(identity, pid, generation);
                    }
                }
                catch (ManagementException) { }
                catch (System.Runtime.InteropServices.COMException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (System.Security.Cryptography.CryptographicException) { }
                catch (InvalidOperationException) { }
                catch (IOException) { }
                catch (System.Security.SecurityException) { }
                catch (NotSupportedException) { }
                catch (TimeoutException) { }
                catch (ArgumentException) { }
                catch (EntryPointNotFoundException) { }

                if (attempt.ElapsedMilliseconds > 30000) delay = 250;
                var backoff = Stopwatch.StartNew();
                while (IsCurrent(generation) && backoff.ElapsedMilliseconds < delay)
                    changed.WaitOne(Math.Max(1, delay - (int)backoff.ElapsedMilliseconds));
                delay = Math.Min(10000, delay * 2);
            }
        }
        finally
        {
            lock (stateLock)
            {
                stopped = true;
                changed.Dispose();
            }
        }
    }

    private void RunWorker(Identity identity, int pid, int generation)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        string script = Path.Combine(folder, "notification-router.mjs");
        var start = new ProcessStartInfo(identity.NodePath, QuoteArgument(script) + " " +
            identity.Port.ToString(CultureInfo.InvariantCulture) + " " + pid.ToString(CultureInfo.InvariantCulture))
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.EnvironmentVariables.Remove("NODE_OPTIONS");
        start.EnvironmentVariables.Remove("NODE_PATH");
        start.EnvironmentVariables.Remove("NODE_V8_COVERAGE");

        if (!File.Exists(script) || !identity.IsAlive || !IsCurrent(generation)) return;
        using (var process = new Process { StartInfo = start })
        {
            try { if (!process.Start()) return; }
            finally { identity.ReleaseVerifiedImage(); }
            Task output = null, error = null, pending = null;
            Stream input = null, stdout = null, stderr = null;
            var acceptance = new CancellationTokenSource();
            try
            {
                input = process.StandardInput.BaseStream;
                stdout = process.StandardOutput.BaseStream;
                stderr = process.StandardError.BaseStream;
                var token = acceptance.Token;
                output = ReadFocus(stdout, (slot, hwnd, entryGeneration) =>
                {
                    if (!token.IsCancellationRequested && identity.IsAlive && IsCurrent(generation))
                        focus(slot, hwnd, entryGeneration);
                });
                error = stderr.CopyToAsync(Stream.Null);
                Stopwatch writing = null;
                long sent = -1;
                while (IsCurrent(generation) && identity.IsAlive && !process.HasExited &&
                    !output.IsCompleted && !error.IsCompleted)
                {
                    if (pending != null && pending.IsCompleted)
                    {
                        pending.GetAwaiter().GetResult();
                        pending = null;
                    }
                    if (pending != null && writing.ElapsedMilliseconds >= 3000) break;
                    if (pending == null)
                    {
                        string line;
                        long version;
                        lock (stateLock)
                        {
                            line = snapshot;
                            version = snapshotVersion;
                        }
                        if (version != sent && IsCurrent(generation))
                        {
                            byte[] bytes = Encoding.ASCII.GetBytes(line + "\n");
                            pending = Task.Run(() => WriteSnapshot(input, bytes));
                            writing = Stopwatch.StartNew();
                            sent = version;
                        }
                    }
                    changed.WaitOne(150);
                }
            }
            finally
            {
                acceptance.Cancel();
                ClosePipe(input);
                try { if (!process.WaitForExit(3000)) process.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                ObserveFault(output);
                ObserveFault(error);
                ObserveFault(pending);
                ClosePipe(stdout);
                ClosePipe(stderr);
                acceptance.Dispose();
            }
        }
    }

    private static async Task WriteSnapshot(Stream input, byte[] bytes)
    {
        await input.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
        await input.FlushAsync().ConfigureAwait(false);
    }

    private static void ClosePipe(Stream stream)
    {
        if (stream == null) return;
        try { stream.Dispose(); }
        catch (IOException) { }
    }

    private static void ObserveFault(Task task)
    {
        if (task != null)
            task.ContinueWith(failed => { GC.KeepAlive(failed.Exception); }, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    internal static async Task ReadFocus(Stream stream, Action<int, long, int> callback)
    {
        var bytes = new byte[512];
        var line = new StringBuilder(50);
        bool discard = false;
        int count;
        while ((count = await stream.ReadAsync(bytes, 0, bytes.Length).ConfigureAwait(false)) != 0)
        {
            for (int i = 0; i < count; i++)
            {
                byte current = bytes[i];
                if (current == '\n')
                {
                    if (line.Length > 0 && line[line.Length - 1] == '\r') line.Length--;
                    int slot, generation;
                    long hwnd;
                    if (!discard && TryReadFocus(line.ToString(), out slot, out hwnd, out generation))
                        callback(slot, hwnd, generation);
                    line.Length = 0;
                    discard = false;
                }
                else if (current > 127 || line.Length >= 64) discard = true;
                else if (!discard) line.Append((char)current);
            }
        }
    }

    internal static bool TryReadFocus(string line, out int slot, out long hwnd, out int generation)
    {
        slot = 0;
        hwnd = 0;
        generation = 0;
        if (line == null || !line.StartsWith("focus ", StringComparison.Ordinal)) return false;
        string[] args = line.Split(' ');
        if (args.Length != 4 || args[1].Length > 2 || !Digits(args[1]) ||
            (args[1].Length > 1 && args[1][0] == '0') ||
            !Int32.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out slot) ||
            slot >= SlotCount) return false;
        return
            Digits(args[2]) && Int64.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out hwnd) && hwnd > 0 &&
            Digits(args[3]) && Int32.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out generation);
    }

    internal static bool IsCodex(string image, string package)
    {
        var match = CodexPath.Match(image ?? String.Empty);
        return match.Success && String.Equals(match.Groups["package"].Value, package, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryGetPort(string[] argv, out int port)
    {
        port = 0;
        bool localhost = false;
        if (argv == null || argv.Length == 0) return false;
        for (int i = 1; i < argv.Length; i++)
        {
            string arg = argv[i];
            if (arg == "--") return false;
            string flag = arg.Split('=')[0];
            if (String.Equals(flag, "--type", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(flag, "--remote-debugging-pipe", StringComparison.OrdinalIgnoreCase)) return false;
            if (String.Equals(flag, "--remote-debugging-address", StringComparison.OrdinalIgnoreCase))
            {
                if (localhost || arg != "--remote-debugging-address=127.0.0.1") return false;
                localhost = true;
            }
            if (String.Equals(flag, "--remote-debugging-port", StringComparison.OrdinalIgnoreCase))
            {
                if (port != 0 || !arg.StartsWith("--remote-debugging-port=", StringComparison.Ordinal)) return false;
                string value = arg.Substring("--remote-debugging-port=".Length);
                if (!Digits(value) || !Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
                    port < 1024 || port > 65535) return false;
            }
        }
        return localhost && port != 0;
    }

    internal static bool IsMatrixLauncher(string[] argv)
    {
        if (argv == null || argv.Length < 2 || String.IsNullOrEmpty(argv[1]) || argv[1][0] == '-') return false;
        string script = argv[1].Replace('/', '\\');
        if (script.IndexOf(':') > 1 || script.IndexOf('\"') >= 0) return false;
        return String.Equals(Path.GetFileName(script), "guard-session.mjs", StringComparison.OrdinalIgnoreCase) ||
            script.EndsWith(@"\CodexMatrix\launch.mjs", StringComparison.OrdinalIgnoreCase) ||
            script.EndsWith(@"\CodexColumns\Matrix\launch.mjs", StringComparison.OrdinalIgnoreCase) ||
            script.EndsWith(@"\codex-matrix\launch.mjs", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Digits(string value)
    {
        if (value.Length == 0) return false;
        foreach (char c in value)
            if (c < '0' || c > '9') return false;
        return true;
    }

    internal static string QuoteArgument(string value)
    {
        var quoted = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            quoted.Append('\\', c == '\"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return quoted.Append('\\', slashes * 2).Append('\"').ToString();
    }

    internal static string[] SplitCommandLine(string command)
    {
        if (String.IsNullOrWhiteSpace(command)) return null;
        int count;
        IntPtr argv = CommandLineToArgvW(command, out count);
        if (argv == IntPtr.Zero) return null;
        try
        {
            var result = new string[count];
            for (int i = 0; i < count; i++)
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
            return result;
        }
        finally { LocalFree(argv); }
    }

    private sealed class ProcessInfo
    {
        public uint Parent;
        public uint Session;
        public string Command;
        public long Started;
    }

    private static ProcessInfo ReadProcess(uint pid)
    {
        var query = new ObjectQuery("SELECT ParentProcessId, SessionId, CreationDate, CommandLine FROM Win32_Process WHERE ProcessId=" +
            pid.ToString(CultureInfo.InvariantCulture));
        var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), ReturnImmediately = true, Rewindable = false };
        using (var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"), query, options))
        using (var processes = searcher.Get())
        {
            foreach (ManagementObject process in processes)
            {
                using (process)
                {
                    var created = process["CreationDate"] as string;
                    if (String.IsNullOrEmpty(created) || process["ParentProcessId"] == null || process["SessionId"] == null)
                        return null;
                    return new ProcessInfo
                    {
                        Parent = (uint)process["ParentProcessId"],
                        Session = (uint)process["SessionId"],
                        Command = process["CommandLine"] as string,
                        Started = ManagementDateTimeConverter.ToDateTime(created).ToUniversalTime().ToFileTimeUtc()
                    };
                }
            }
        }
        return null;
    }

    internal static bool IsSameStart(long reported, long observed)
    {
        return reported > 0 && observed > 0 && reported / 10 == observed / 10;
    }

    private static Identity Identify(int pid)
    {
        var identity = new Identity();
        bool accepted = false;
        try
        {
            identity.Codex = OpenProcess(0x101000, false, (uint)pid); // Synchronize and query limited information.
            if (!Alive(identity.Codex)) return null;
            if (!IsInstalledDesktop(identity.Codex)) return null;
            var app = ReadProcess((uint)pid);
            uint session;
            int port;
            var appStart = ProcessStart(identity.Codex);
            if (app == null || !IsSameStart(app.Started, appStart) ||
                !ProcessIdToSessionId(GetCurrentProcessId(), out session) || app.Session != session ||
                !TryGetPort(SplitCommandLine(app.Command), out port)) return null;

            identity.Node = OpenProcess(0x101000, false, app.Parent);
            if (!Alive(identity.Node)) return null;
            var node = ReadProcess(app.Parent);
            var nodeStart = ProcessStart(identity.Node);
            if (node == null || node.Session != session || !IsSameStart(node.Started, nodeStart) ||
                nodeStart > appStart || !IsMatrixLauncher(SplitCommandLine(node.Command))) return null;

            identity.NodePath = ImagePath(identity.Node);
            identity.Port = port;
            if (identity.NodePath == null || !String.Equals(Path.GetFileName(identity.NodePath), "node.exe", StringComparison.OrdinalIgnoreCase))
                return null;
            identity.VerifiedImage = new FileStream(identity.NodePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            accepted = IsSignedNode(identity.NodePath, identity.VerifiedImage.SafeFileHandle) && identity.IsAlive;
            return accepted ? identity : null;
        }
        catch (ArgumentException) { return null; }
        finally { if (!accepted) identity.Dispose(); }
    }

    private sealed class Identity : IDisposable
    {
        public SafeWaitHandle Codex;
        public SafeWaitHandle Node;
        public string NodePath;
        public int Port;
        public FileStream VerifiedImage;

        public bool IsAlive { get { return Alive(Codex) && Alive(Node); } }

        public void ReleaseVerifiedImage()
        {
            if (VerifiedImage == null) return;
            VerifiedImage.Dispose();
            VerifiedImage = null;
        }

        public void Dispose()
        {
            ReleaseVerifiedImage();
            if (Node != null) Node.Dispose();
            if (Codex != null) Codex.Dispose();
        }
    }

    private static bool Alive(SafeWaitHandle handle)
    {
        return handle != null && !handle.IsInvalid && !handle.IsClosed && WaitForSingleObject(handle, 0) == 258;
    }

    private static long ProcessStart(SafeWaitHandle handle)
    {
        long start, exit, kernel, user;
        return GetProcessTimes(handle, out start, out exit, out kernel, out user) ? start : 0;
    }

    private static string ImagePath(SafeWaitHandle handle)
    {
        var path = new StringBuilder(32768);
        int size = path.Capacity;
        return QueryFullProcessImageName(handle, 0, path, ref size) ? path.ToString() : null;
    }

    private static bool IsInstalledDesktop(SafeWaitHandle handle)
    {
        string image=ImagePath(handle);
        var match=CodexPath.Match(image??String.Empty);
        if (!match.Success) return false;
        int size = 256;
        var package = new StringBuilder(size);
        int result=GetPackageFullName(handle, ref size, package);
        if (result==0) return IsCodex(image,package.ToString());
        // A Store executable spawned by Node can lack process package
        // identity. In that case verify the package's registered disk path.
        if (result!=15700) return false;
        size=1024;
        var path=new StringBuilder(size);
        return GetStagedPackagePathByFullName(match.Groups["package"].Value,ref size,path)==0 &&
            String.Equals(image,Path.Combine(path.ToString(),"app","ChatGPT.exe"),StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSignedNode(string path, SafeFileHandle handle)
    {
        // Authenticate the on-disk Node image without opening a network dependency.
        var fileInfo = new TrustFile { Size = Marshal.SizeOf(typeof(TrustFile)), Path = path, File = handle.DangerousGetHandle() };
        var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        IntPtr file = Marshal.AllocHGlobal(fileInfo.Size);
        Marshal.StructureToPtr(fileInfo, file, false);
        try
        {
            var trust = new TrustData { Size = Marshal.SizeOf(typeof(TrustData)), UI = 2, Choice = 1, File = file, Flags = 0x1000 };
            if (WinVerifyTrust(new IntPtr(-1), ref action, ref trust) != 0) return false;
            using (var certificate = X509Certificate.CreateFromSignedFile(path))
            using (var signer = new X509Certificate2(certificate))
            {
                string name = signer.GetNameInfo(X509NameType.SimpleName, false);
                return name == "OpenJS Foundation" || name == "Node.js Foundation";
            }
        }
        finally
        {
            Marshal.DestroyStructure(file, typeof(TrustFile));
            Marshal.FreeHGlobal(file);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TrustFile
    {
        public int Size;
        public string Path;
        public IntPtr File, KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public int Size;
        public IntPtr Policy, Sip;
        public int UI, Revocation, Choice;
        public IntPtr File;
        public int StateAction;
        public IntPtr State, Url;
        public int Flags, Context;
        public IntPtr SignatureSettings;
    }

    [DllImport("kernel32.dll")]
    private static extern SafeWaitHandle OpenProcess(uint access, bool inheritHandle, uint pid);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")]
    private static extern bool ProcessIdToSessionId(uint pid, out uint session);
    [DllImport("kernel32.dll")]
    private static extern bool GetProcessTimes(SafeWaitHandle handle, out long start, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(SafeWaitHandle handle, int flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackageFullName(SafeWaitHandle handle, ref int size, StringBuilder package);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetStagedPackagePathByFullName(string package, ref int size, StringBuilder path);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CommandLineToArgvW(string command, out int count);
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
}

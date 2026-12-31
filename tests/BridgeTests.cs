using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal static class BridgeTests
{
    private const string Package = "OpenAI.Codex_26.1228.1.0_x64__2p2nqsd0c76g0";
    private const string Image = @"C:\Program Files\WindowsApps\" + Package + @"\app\ChatGPT.exe";
    private const string App = "\"" + Image + "\"";
    private const string Local = "--remote-debugging-address=127.0.0.1";
    private const string Port = "--remote-debugging-port=55555";
    private static int checks;

    public static int Main()
    {
        try
        {
            Check(NotificationBridge.IsCodex(Image, Package), "Official WindowsApps package");
            Check(NotificationBridge.IsCodex(Image.Replace(@"Program Files\", ""), Package), "Secondary WindowsApps layout");
            Check(!NotificationBridge.IsCodex(Image, null), "Missing process package identity");
            Check(!NotificationBridge.IsCodex(Image, Package.Replace("1228", "1227")), "Path and process packages differ");
            Check(!NotificationBridge.IsCodex(Image.Replace("WindowsApps", "Downloads"), Package), "Unpackaged executable copy");
            string wrongPublisher = Package.Replace("2p2nqsd0c76g0", "3f5bn9h0q9v71");
            Check(!NotificationBridge.IsCodex(Image.Replace(Package, wrongPublisher), wrongPublisher), "Different publisher ID");

            Check(NotificationBridge.IsSameStart(123456780, 123456789), "Native timestamp rounds to WMI microsecond");
            Check(!NotificationBridge.IsSameStart(123456780, 123456799), "PID reuse when timestamp changes");
            Check(!NotificationBridge.IsSameStart(0, 0), "Missing timestamps");

            Check(ParsePort(App + " " + Local + " " + Port) == 55555, "Valid explicit loopback switches");
            Check(ParsePort(App + " \"" + Local + "\" \"" + Port + "\"") == 55555, "Quoted switches");
            Check(ParsePort(App + " " + Local + " --remote-debugging-port=65535") == 65535, "Highest port");
            Check(ParsePort(App + " " + Port) == 0, "Missing address");
            Check(ParsePort(App + " " + Local + " --remote-debugging-port=443") == 0, "Privileged port");
            Check(ParsePort(App + " " + Local + " --remote-debugging-port=65536") == 0, "Out-of-range port");
            Check(ParsePort(App + " " + Local + " --remote-debugging-port=+55555") == 0, "Invalid numeric token");
            Check(ParsePort(App + " " + Local + " --remote-debugging-port 55555") == 0, "Ambiguous switch form");
            Check(ParsePort(App + " " + Local.Replace("127.0.0.1", "0.0.0.0") + " " + Port) == 0, "Public listener");
            Check(ParsePort(App + " --data=\"" + Local + " " + Port + "\"") == 0, "Switches embedded in unrelated argument");
            Check(ParsePort(App + " " + Local + " " + Port + " " + Port) == 0, "Duplicate port");
            Check(ParsePort(App + " " + Local + " " + Port + " --remote-debugging-address=0.0.0.0") == 0, "Address override");
            Check(ParsePort(App + " -- " + Local + " " + Port) == 0, "End-of-options");
            Check(ParsePort(App + " " + Local + " " + Port + " --remote-debugging-pipe") == 0, "Debugger pipe option");
            Check(ParsePort(App + " " + Local + " " + Port + " --type=renderer") == 0, "Electron subprocess");

            Check(IsLauncher(@"C:\tools\guard-session.mjs"), "Guard launcher");
            Check(IsLauncher(@"C:\utility staging\CodexMatrix\launch.mjs"), "CodexMatrix launcher");
            Check(IsLauncher(@"C:\utility staging\CodexColumns\Matrix\launch.mjs"), "CodexColumns launcher");
            Check(IsLauncher("D:/utility staging/codex-matrix/launch.mjs"), "Standalone launcher");
            Check(!IsLauncher(@"C:\utility staging\fakeCodexMatrix\launch.mjs"), "False directory suffix");
            Check(!IsLauncher(@"C:\tools\guard-session.mjs.bak"), "False script extension");
            Check(!NotificationBridge.IsMatrixLauncher(NotificationBridge.SplitCommandLine(
                @"node.exe anything.mjs C:\tools\guard-session.mjs")), "Unrelated script with spoofed argument");
            Check(!NotificationBridge.IsMatrixLauncher(NotificationBridge.SplitCommandLine(
                "node.exe --eval \"guard-session.mjs\"")), "Node inline script");
            Check(!IsLauncher("x"), "One-character script name");

            string router = @"C:\utility staging\notification-router.mjs";
            string quoted = NotificationBridge.QuoteArgument(router) + " 55555 90";
            string[] tokens = NotificationBridge.SplitCommandLine("node.exe " + quoted);
            Check(tokens.Length == 4 && tokens[1] == router && tokens[2] == "55555" && tokens[3] == "90",
                "Router quoting and numeric arguments");
            string escaped = @"C:\spaces name\" + "\"quoted\\";
            tokens = NotificationBridge.SplitCommandLine("node.exe " + NotificationBridge.QuoteArgument(escaped));
            Check(tokens.Length == 2 && tokens[1] == escaped, "Argument quotation round-trip");
            Check(NotificationBridge.IsSnapshotLine("{\"slots\":[]}"), "One ASCII snapshot line");
            Check(!NotificationBridge.IsSnapshotLine("{\"slots\":[]\n}"), "Snapshot CR/LF rejection");
            Check(!NotificationBridge.IsSnapshotLine("{\"name\":\"\u03B1\"}"), "Snapshot ASCII enforcement");

            int slot, generation;
            long hwnd;
            Check(NotificationBridge.TryReadFocus("focus 2 4294967296 9", out slot, out hwnd, out generation) &&
                slot == 2 && hwnd == 4294967296 && generation == 9, "64-bit window handle");
            Check(NotificationBridge.TryReadFocus("focus 23 4294967296 9", out slot, out hwnd, out generation) &&
                slot == 23 && hwnd == 4294967296 && generation == 9, "Eight-window global slot limit");
            foreach (string line in new[] {
                "Focus 2 100 1", "focus 24 100 1", "focus 03 100 1", "focus 00 100 1",
                "focus -1 100 1", "focus 1 -100 1",
                "focus 1 +100 1", "focus 1 0 1", "focus 1 9223372036854775808 1",
                "focus 2 100 2147483648", "focus 2 100 -1", "focus 1 100 1 extra", "focus 1 100 1\0",
                "focus  1 100 1", "focus\t1 100 1", "focus 1 100 1 ", "focus 1 100 \u0661"
            })
                Check(!NotificationBridge.TryReadFocus(line, out slot, out hwnd, out generation), "Reject " + line);

            string output = "diagnostic\n" + "focus 0 5 1\r\n" + new String('z', 2000) +
                "focus 1 71 2\n" + "focus 1 71 2\n" + "focus 1 71 3\0\n" + "focus 2 6 3";
            var events = new List<string>();
            using (var stream = new MemoryStream(Encoding.ASCII.GetBytes(output)))
                NotificationBridge.ReadFocus(stream, (s, h, g) => events.Add(s + "/" + h + "/" + g)).GetAwaiter().GetResult();
            Check(events.Count == 2 && events[0] == "0/5/1" && events[1] == "1/71/2",
                "Bounded stdout reader, CRLF, and incomplete final line");

            using (var idle = new NotificationBridge((s, h, g) => { throw new Exception("Unexpected focus"); }))
            {
                idle.Update(0, null);
                idle.Dispose();
                idle.Update(0, null);
            }
            Console.WriteLine(checks + " NotificationBridge checks passed.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    private static void Check(bool result, string label)
    {
        if (!result) throw new InvalidOperationException(label);
        checks++;
    }

    private static bool IsLauncher(string script)
    {
        return NotificationBridge.IsMatrixLauncher(NotificationBridge.SplitCommandLine("node.exe " + NotificationBridge.QuoteArgument(script)));
    }

    private static int ParsePort(string command)
    {
        int port;
        return NotificationBridge.TryGetPort(NotificationBridge.SplitCommandLine(command), out port) ? port : 0;
    }
}

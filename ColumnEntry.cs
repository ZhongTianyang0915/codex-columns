using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

internal static class ColumnEntry
{
    [STAThread]
    static int Main(string[] args)
    {
        bool check = args.Length == 1 && args[0] == "--check";
        bool matrix = args.Length == 1 && args[0] == "--matrix";
        bool protect = args.Length == 1 && args[0] == "--protect";
        if (args.Length != 0 && !check && !matrix && !protect) return 2;
        string root = AppDomain.CurrentDomain.BaseDirectory;
        try
        {
            string script = Path.Combine(root, "Start.ps1");
            if (!File.Exists(script)) throw new FileNotFoundException("Extract the complete ZIP before starting Codex Columns.");
            var info = new ProcessStartInfo {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -NonInteractive -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File \""+
                            script+"\""+(check ? " -Check" : matrix ? " -Matrix" : protect ? " -Protect" : ""),
                WorkingDirectory = root,
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            var errors = new StringBuilder();
            using (var process = new Process { StartInfo = info })
            {
                process.OutputDataReceived += delegate { };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs line) {
                    if (String.IsNullOrEmpty(line.Data) || errors.Length > 1000) return;
                    if (!line.Data.Contains("libpng warning: iCCP: known incorrect sRGB profile"))
                        errors.AppendLine(line.Data);
                };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
                if (process.ExitCode != 0 && !check)
                    MessageBox.Show(errors.Length > 0 ? errors.ToString() : "Launch failed. Run Start.cmd for details.",
                        "Codex Columns", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return process.ExitCode;
            }
        }
        catch (Exception error)
        {
            if (!check) MessageBox.Show(error.Message, "Codex Columns", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
}

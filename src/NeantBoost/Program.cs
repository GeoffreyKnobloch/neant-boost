using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace NeantBoost
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                string cmd = args[0].ToLowerInvariant();

                if (cmd == "--audit" || cmd == "-audit")
                {
                    Win32Native.AttachConsole(-1);
                    var report = SystemAuditor.RunAudit();
                    bool wantJson = args.Any(a => string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase));
                    string payload = wantJson
                        ? SystemAuditor.FormatJsonReport(report)
                        : SystemAuditor.FormatMarkdownReport(report);
                    string outFile = GetArgValue(args, "--out");
                    if (!string.IsNullOrEmpty(outFile)) File.WriteAllText(outFile, payload, Encoding.UTF8);
                    else Console.WriteLine(payload);
                    return 0;
                }

                if (cmd == "--export-card")
                {
                    string outPng = GetArgValue(args, "--export-card");
                    if (string.IsNullOrWhiteSpace(outPng))
                        outPng = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "neant-boost-proof.png");
                    var report = SystemAuditor.RunAudit();
                    int? initScore = null;
                    string beforeArg = GetArgValue(args, "--before-score");
                    if (int.TryParse(beforeArg, out int parsedBefore)) initScore = parsedBefore;
                    ProofCardExporter.ExportProofCardPng(report, outPng, initScore, null);
                    return 0;
                }

                if (cmd == "--capture-ui")
                {
                    string outDir = GetArgValue(args, "--capture-ui");
                    if (string.IsNullOrWhiteSpace(outDir))
                        outDir = Path.Combine(Environment.CurrentDirectory, "ui-captures");
                    var capApp = new Application();
                    var win = new MainWindow(captureMode: true);
                    win.CaptureAllViewsToDirectory(outDir);
                    return 0;
                }

                if (cmd == "--flush-ram")
                {
                    string logFile = GetArgValue(args, "--log");
                    string progressFile = GetArgValue(args, "--progress");
                    WriteProgress(progressFile, 45, "Flushing Windows Standby RAM cache...");
                    string result = Win32Native.FlushStandbyMemoryList();
                    WriteStamped(logFile, result);
                    WriteProgress(progressFile, 100, "Standby RAM refreshed.");
                    return 0;
                }

                if (cmd == "--startup-toggle")
                {
                    string scope = GetArgValue(args, "--scope") ?? "HKLM";
                    string name = GetArgValue(args, "--name");
                    bool enable = string.Equals(GetArgValue(args, "--enable"), "true", StringComparison.OrdinalIgnoreCase);
                    string logFile = GetArgValue(args, "--log");
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        var item = new StartupItem { Scope = scope, Name = name, IsProtected = false };
                        OptimizationEngine.SetStartupItemEnabled(item, enable, msg => WriteStamped(logFile, msg));
                    }
                    return 0;
                }

                if (cmd == "--apply-plan")
                {
                    string planFile = GetArgValue(args, "--apply-plan");
                    string logFile = GetArgValue(args, "--log");
                    string progressFile = GetArgValue(args, "--progress");
                    bool restorePoint = !args.Any(a => string.Equals(a, "--no-restore-point", StringComparison.OrdinalIgnoreCase));
                    bool flushAfter = args.Any(a => string.Equals(a, "--flush-after", StringComparison.OrdinalIgnoreCase));
                    var ids = new List<string>();
                    if (!string.IsNullOrEmpty(planFile) && File.Exists(planFile))
                    {
                        foreach (var line in File.ReadAllLines(planFile, Encoding.UTF8))
                        {
                            string t = line.Trim();
                            if (t.Length > 0) ids.Add(t);
                        }
                    }
                    OptimizationEngine.ApplyPlan(
                        ids,
                        restorePoint,
                        msg => WriteStamped(logFile, msg),
                        flushStandbyRam: flushAfter,
                        progress: (pct, stage) => WriteProgress(progressFile, pct, stage));
                    return 0;
                }

                if (cmd == "--rollback")
                {
                    string logFile = GetArgValue(args, "--log");
                    string progressFile = GetArgValue(args, "--progress");
                    WriteProgress(progressFile, 35, "Restoring previous backup snapshot...");
                    OptimizationEngine.RestoreLatestBackup(msg => WriteStamped(logFile, msg));
                    WriteProgress(progressFile, 100, "Backup restored.");
                    return 0;
                }
            }

            var app = new Application();
            app.Run(new MainWindow());
            return 0;
        }

        private static void WriteStamped(string logFile, string msg)
        {
            string stamped = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            if (!string.IsNullOrEmpty(logFile))
            {
                try { File.AppendAllText(logFile, stamped + Environment.NewLine, Encoding.UTF8); } catch { }
            }
            else
            {
                Console.WriteLine(stamped);
            }
        }

        private static void WriteProgress(string progressFile, int pct, string stage)
        {
            if (string.IsNullOrEmpty(progressFile)) return;
            try { File.WriteAllText(progressFile, $"{pct}|{stage}", Encoding.UTF8); } catch { }
        }

        private static string GetArgValue(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}

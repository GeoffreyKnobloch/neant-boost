using System;
using System.Collections.Generic;
using System.IO;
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
                    string md = SystemAuditor.FormatMarkdownReport(report);
                    string outFile = GetArgValue(args, "--out");
                    if (!string.IsNullOrEmpty(outFile)) File.WriteAllText(outFile, md, Encoding.UTF8);
                    else Console.WriteLine(md);
                    return 0;
                }

                if (cmd == "--apply-plan")
                {
                    string planFile = GetArgValue(args, "--apply-plan");
                    string logFile = GetArgValue(args, "--log");
                    var ids = new List<string>();
                    if (!string.IsNullOrEmpty(planFile) && File.Exists(planFile))
                    {
                        foreach (var line in File.ReadAllLines(planFile, Encoding.UTF8))
                        {
                            string t = line.Trim();
                            if (t.Length > 0) ids.Add(t);
                        }
                    }
                    var logLines = new List<string>();
                    Action<string> logger = msg =>
                    {
                        string stamped = $"[{DateTime.Now:HH:mm:ss}] {msg}";
                        logLines.Add(stamped);
                        if (!string.IsNullOrEmpty(logFile))
                        {
                            try { File.AppendAllText(logFile, stamped + Environment.NewLine, Encoding.UTF8); } catch { }
                        }
                    };
                    OptimizationEngine.ApplyPlan(ids, logger);
                    return 0;
                }

                if (cmd == "--rollback")
                {
                    string logFile = GetArgValue(args, "--log");
                    Action<string> logger = msg =>
                    {
                        string stamped = $"[{DateTime.Now:HH:mm:ss}] {msg}";
                        if (!string.IsNullOrEmpty(logFile))
                        {
                            try { File.AppendAllText(logFile, stamped + Environment.NewLine, Encoding.UTF8); } catch { }
                        }
                    };
                    OptimizationEngine.RestoreLatestBackup(logger);
                    return 0;
                }
            }

            var app = new Application();
            app.Run(new MainWindow());
            return 0;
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

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace NeantBoost.Express
{
    public static class ExpressProgram
    {
        [STAThread]
        public static int Main(string[] args)
        {
            args = args ?? Array.Empty<string>();
            bool isAudit = args.Any(a => string.Equals(a, "--audit", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-audit", StringComparison.OrdinalIgnoreCase));
            bool isCapture = args.Any(a => string.Equals(a, "--capture-ui", StringComparison.OrdinalIgnoreCase));
            bool isPreview = args.Any(a => string.Equals(a, "--preview", StringComparison.OrdinalIgnoreCase));
            bool isRollback = args.Any(a => string.Equals(a, "--rollback", StringComparison.OrdinalIgnoreCase));
            bool isSilent = args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "--nowait", StringComparison.OrdinalIgnoreCase));
            bool noRestorePoint = args.Any(a => string.Equals(a, "--no-restore-point", StringComparison.OrdinalIgnoreCase));

            if (isAudit)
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

            if (isCapture)
            {
                string outPng = GetArgValue(args, "--capture-ui");
                if (string.IsNullOrWhiteSpace(outPng))
                    outPng = Path.Combine(Environment.CurrentDirectory, "05-neant-boost-express.png");
                var capApp = new Application();
                var win = new ExpressWindow(previewMode: true, rollbackMode: false, silentClose: false, createRestorePoint: true, captureMode: true);
                win.CapturePreviewToPng(outPng);
                return 0;
            }

            // Self-elevate cleanly once for real Express boost or rollback
            if (!isPreview && !Win32Native.IsAdministrator())
            {
                try
                {
                    string exePath = Process.GetCurrentProcess().MainModule.FileName;
                    string fwdArgs = string.Join(" ", args.Select(QuoteArg));
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = fwdArgs,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    Process.Start(psi);
                    return 0;
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // User cancelled UAC — exit quietly
                    return 0;
                }
            }

            var app = new Application();
            app.Run(new ExpressWindow(
                previewMode: isPreview,
                rollbackMode: isRollback,
                silentClose: isSilent,
                createRestorePoint: !noRestorePoint,
                captureMode: false));
            return 0;
        }

        private static string QuoteArg(string a)
        {
            if (string.IsNullOrEmpty(a)) return "\"\"";
            return a.Contains(" ") ? "\"" + a.Replace("\"", "\\\"") + "\"" : a;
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

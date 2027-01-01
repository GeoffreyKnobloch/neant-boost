using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace NeantBoost
{
    public partial class MainWindow : Window
    {
        private SystemAuditReport _report;
        private readonly Dictionary<string, CheckBox> _checkBoxes = new Dictionary<string, CheckBox>();
        private readonly Dictionary<string, bool> _selectionState = new Dictionary<string, bool>();
        private bool _isBusy;

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => Win32Native.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
            Loaded += async (s, e) => await RunAuditAsync();
        }

        private void AppendLog(string text)
        {
            Dispatcher.Invoke(() =>
            {
                TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
                TxtLog.ScrollToEnd();
            });
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            Dispatcher.Invoke(() =>
            {
                BtnApply.IsEnabled = !busy;
                BtnRescan.IsEnabled = !busy;
                BtnRollback.IsEnabled = !busy;
                BtnQuickHz.IsEnabled = !busy;
            });
        }

        private async Task RunAuditAsync()
        {
            SetBusy(true);
            AppendLog("Running read-only hardware, display, storage & developer environment audit...");
            try
            {
                _report = await Task.Run(() => SystemAuditor.RunAudit());
                _selectionState.Clear();
                foreach (var f in _report.Findings)
                    _selectionState[f.Id] = f.DefaultSelected;

                UpdateSummaryHeader();
                RenderCurrentTab();
                UpdateBackupStatus();

                int actionable = _report.Findings.Count(f => f.Status == "ACTIONABLE");
                AppendLog($"Audit finished: {actionable} actionable optimization(s) detected. Dev Pack: {(_report.DevPackDetected ? "Detected" : "Not needed")}.");
            }
            catch (Exception ex)
            {
                AppendLog("Audit error: " + ex.Message);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void UpdateSummaryHeader()
        {
            TxtCpu.Text = $"{_report.CpuName} ({_report.CpuCores}C/{_report.CpuThreads}T)";
            string dispSummary = string.Join(", ", _report.Displays.Select(d => $"{d.CurrentHz}Hz"));
            TxtGpu.Text = $"{_report.GpuName} · {dispSummary}";
            TxtRam.Text = $"{_report.RamTotalGb:F1} GB ({_report.RamFreeGb:F1} GB free · {_report.RamDimms} DIMM{(_report.RamDimms == 1 ? "" : "s")})";
            TxtDisk.Text = $"C: {_report.SystemDriveFreeGb:F1} / {_report.SystemDriveTotalGb:F0} GB free ({_report.SystemDriveFreePct:F1}%)";

            var locked = _report.Displays.Where(d => d.CanUpgradeHz).ToList();
            if (locked.Count > 0)
            {
                DisplayAlertBanner.Visibility = Visibility.Visible;
                TxtDisplayAlertBody.Text = string.Join("   |   ", locked.Select(d =>
                    $"{d.DeviceName.Replace(@"\\.\", "")}: running {d.CurrentHz} Hz, supports {d.MaxProgressiveHz} Hz ({d.Width}x{d.Height})"));
            }
            else
            {
                DisplayAlertBanner.Visibility = Visibility.Collapsed;
            }

            TabDev.Content = _report.DevPackDetected ? "Developer Pack (Detected)" : "Developer Pack";
        }

        private void UpdateBackupStatus()
        {
            string latest = OptimizationEngine.GetLatestBackupDir();
            if (!string.IsNullOrEmpty(latest))
            {
                BtnRollback.IsEnabled = !_isBusy;
                TxtBackupState.Text = "Latest backup: " + Path.GetFileName(latest);
            }
            else
            {
                BtnRollback.IsEnabled = false;
                TxtBackupState.Text = "Auto-backup created before any change";
            }
        }

        private void RenderCurrentTab()
        {
            if (_report == null || FindingsHost == null) return;
            string activeCat = (TabDev.IsChecked == true) ? "dev" : "core";
            FindingsHost.Children.Clear();
            _checkBoxes.Clear();

            var items = _report.Findings.Where(f => f.Category == activeCat).ToList();
            int actionable = items.Count(f => f.Status == "ACTIONABLE");
            TxtActionableCount.Text = actionable > 0
                ? $"{actionable} actionable improvement{(actionable == 1 ? "" : "s")}"
                : "All checks optimal in this pack";

            if (items.Count == 0)
            {
                FindingsHost.Children.Add(new TextBlock
                {
                    Text = "No Visual Studio, Git, or developer repositories detected on this PC — Gamers & Creators Core covers everything you need.",
                    Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                    FontSize = 13,
                    Margin = new Thickness(4, 16, 4, 4),
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }

            foreach (var f in items)
            {
                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(16, 16, 20)),
                    BorderBrush = new SolidColorBrush(f.Status == "ACTIONABLE" ? Color.FromRgb(82, 68, 22) : Color.FromRgb(38, 38, 48)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 11, 14, 11),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                bool isAdvisory = f.Status == "ADVISORY";
                var cb = new CheckBox
                {
                    IsChecked = !isAdvisory && (_selectionState.ContainsKey(f.Id) ? _selectionState[f.Id] : f.DefaultSelected),
                    IsEnabled = !isAdvisory,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 12, 0)
                };
                cb.Checked += (s, e) => _selectionState[f.Id] = true;
                cb.Unchecked += (s, e) => _selectionState[f.Id] = false;
                _checkBoxes[f.Id] = cb;
                Grid.SetColumn(cb, 0);
                grid.Children.Add(cb);

                var stack = new StackPanel();
                var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
                titleRow.Children.Add(new TextBlock
                {
                    Text = f.Title,
                    FontSize = 13.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                });
                stack.Children.Add(titleRow);

                stack.Children.Add(new TextBlock
                {
                    Text = f.Summary,
                    FontSize = 12.2,
                    Foreground = f.Status == "ACTIONABLE"
                        ? new SolidColorBrush(Color.FromRgb(254, 240, 138))
                        : new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    Margin = new Thickness(0, 3, 0, 2),
                    TextWrapping = TextWrapping.Wrap
                });

                stack.Children.Add(new TextBlock
                {
                    Text = f.Detail,
                    FontSize = 11.2,
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 150)),
                    TextWrapping = TextWrapping.Wrap
                });

                Grid.SetColumn(stack, 1);
                grid.Children.Add(stack);

                // Clean circular status indicator dot (no boxed AI pill slop!)
                var dotColor = f.Status == "OPTIMAL" ? Color.FromRgb(52, 211, 153)
                             : f.Status == "ADVISORY" ? Color.FromRgb(96, 165, 250)
                             : Color.FromRgb(255, 215, 0);
                var statusDot = new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(dotColor),
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(12, 6, 2, 0),
                    ToolTip = f.Status
                };
                Grid.SetColumn(statusDot, 2);
                grid.Children.Add(statusDot);

                card.Child = grid;
                FindingsHost.Children.Add(card);
            }
        }

        private void Tab_Checked(object sender, RoutedEventArgs e)
        {
            RenderCurrentTab();
        }

        private async void BtnRescan_Click(object sender, RoutedEventArgs e)
        {
            await RunAuditAsync();
        }

        private void BtnCopyReport_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            Clipboard.SetText(SystemAuditor.FormatMarkdownReport(_report));
            AppendLog("Copied Markdown PC audit report to clipboard.");
        }

        private void BtnOpenSite_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://neant.tv/boost") { UseShellExecute = true }); } catch { }
        }

        private async void BtnQuickHz_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            try
            {
                var logs = await Task.Run(() => Win32Native.UnlockMaxRefreshRates());
                foreach (var l in logs) AppendLog(l);
                await RunAuditAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var selected = _selectionState.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            if (selected.Count == 0)
            {
                AppendLog("Select at least one optimization to apply.");
                return;
            }

            bool needsAdmin = _report.Findings.Any(f => selected.Contains(f.Id) && f.RequiresAdmin);
            SetBusy(true);
            try
            {
                if (!needsAdmin || Win32Native.IsAdministrator())
                {
                    await Task.Run(() => OptimizationEngine.ApplyPlan(selected, AppendLog));
                }
                else
                {
                    await RunElevatedCommandAsync(selected, false);
                }
                await RunAuditAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void BtnRollback_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            try
            {
                if (Win32Native.IsAdministrator())
                {
                    await Task.Run(() => OptimizationEngine.RestoreLatestBackup(AppendLog));
                }
                else
                {
                    await RunElevatedCommandAsync(null, true);
                }
                await RunAuditAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RunElevatedCommandAsync(List<string> selectedIds, bool rollback)
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            string logFile = Path.Combine(Path.GetTempPath(), $"neant-boost-{Guid.NewGuid():N}.log");
            string planFile = null;
            string args;

            if (rollback)
            {
                args = $"--rollback --log \"{logFile}\"";
                AppendLog("Requesting Administrator UAC approval to restore backup...");
            }
            else
            {
                planFile = Path.Combine(Path.GetTempPath(), $"neant-boost-plan-{Guid.NewGuid():N}.txt");
                File.WriteAllLines(planFile, selectedIds, Encoding.UTF8);
                args = $"--apply-plan \"{planFile}\" --log \"{logFile}\"";
                AppendLog($"Requesting Administrator UAC approval to apply {selectedIds.Count} optimization(s)...");
            }

            await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = args,
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var p = Process.Start(psi))
                    {
                        int readLines = 0;
                        while (p != null && !p.HasExited)
                        {
                            readLines = TailLogFile(logFile, readLines);
                            System.Threading.Thread.Sleep(350);
                        }
                        TailLogFile(logFile, readLines);
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    AppendLog("UAC elevation was cancelled by user — no system changes were made.");
                }
                catch (Exception ex)
                {
                    AppendLog("Elevation error: " + ex.Message);
                }
                finally
                {
                    try { if (planFile != null && File.Exists(planFile)) File.Delete(planFile); } catch { }
                    try { if (File.Exists(logFile)) File.Delete(logFile); } catch { }
                }
            });
        }

        private int TailLogFile(string logFile, int alreadyRead)
        {
            if (!File.Exists(logFile)) return alreadyRead;
            try
            {
                using (var fs = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    int idx = 0;
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (idx >= alreadyRead)
                        {
                            string captured = line;
                            Dispatcher.Invoke(() =>
                            {
                                TxtLog.AppendText(captured + Environment.NewLine);
                                TxtLog.ScrollToEnd();
                            });
                        }
                        idx++;
                    }
                    return idx;
                }
            }
            catch { return alreadyRead; }
        }
    }
}

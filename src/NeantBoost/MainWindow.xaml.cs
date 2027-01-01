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
using System.Windows.Shapes;
using Microsoft.Win32;

namespace NeantBoost
{
    public partial class MainWindow : Window
    {
        private SystemAuditReport _report;
        private int? _initialScore;
        private double? _initialFreeRamGb;
        private double? _initialFreeDiskGb;
        private readonly Dictionary<string, bool> _selectionState = new Dictionary<string, bool>();
        private bool _isBusy;

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => Win32Native.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
            Loaded += async (s, e) => await RunAuditAsync(true);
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
                BtnDryRun.IsEnabled = !busy;
                BtnRescan.IsEnabled = !busy;
                BtnRollback.IsEnabled = !busy && !string.IsNullOrEmpty(OptimizationEngine.GetLatestBackupDir());
                BtnQuickHz.IsEnabled = !busy;
                BtnFlushRam.IsEnabled = !busy;
                BtnDnsBench.IsEnabled = !busy;
            });
        }

        private async Task RunAuditAsync(bool resetSelection)
        {
            SetBusy(true);
            AppendLog("Running read-only hardware, display EDID, RAM channel/XMP, storage & dev stack audit...");
            try
            {
                _report = await Task.Run(() => SystemAuditor.RunAudit());
                if (!_initialScore.HasValue)
                {
                    _initialScore = _report.PerformanceScore;
                    _initialFreeRamGb = _report.Memory.AvailableGb;
                    _initialFreeDiskGb = _report.SystemDriveFreeGb;
                }

                if (resetSelection || _selectionState.Count == 0)
                {
                    _selectionState.Clear();
                    foreach (var f in _report.Findings)
                        _selectionState[f.Id] = f.DefaultSelected;
                }

                UpdateSummaryHeader();
                UpdateSelectedCounter();
                RenderActiveView();
                UpdateBackupStatus();

                int actionable = _report.Findings.Count(f => f.Status == "ACTIONABLE");
                AppendLog($"Audit complete — NEANT BOOST Score: {_report.PerformanceScore}/100 ({actionable} actionable item(s), {_report.ReclaimableMb:F0} MB reclaimable).");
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

        private void UpdateScoreGauge(int score)
        {
            TxtScoreNum.Text = score.ToString();
            Color ringColor = score >= 88 ? Color.FromRgb(52, 211, 153)
                            : score >= 65 ? Color.FromRgb(255, 215, 0)
                            : Color.FromRgb(245, 158, 11);
            ScoreArcPath.Stroke = new SolidColorBrush(ringColor);

            TxtScoreLabel.Text = score >= 90 ? "Peak Tuned"
                               : score >= 70 ? "Boost Ready"
                               : "Bottlenecks Found";

            if (_initialScore.HasValue && score > _initialScore.Value)
                TxtScoreDelta.Text = $"{_initialScore.Value} -> {score} (+{score - _initialScore.Value} pts)";
            else
                TxtScoreDelta.Text = $"Reclaimable: ~{_report.ReclaimableMb:F0} MB";

            double clamped = Math.Max(2, Math.Min(99.9, score));
            double angle = clamped / 100.0 * 360.0;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            double cx = 32, cy = 32, r = 29;
            double startX = cx, startY = cy - r;
            double endX = cx + r * Math.Cos(rad);
            double endY = cy + r * Math.Sin(rad);
            bool isLarge = angle > 180.0;

            var fig = new PathFigure { StartPoint = new Point(startX, startY), IsClosed = false };
            fig.Segments.Add(new ArcSegment
            {
                Point = new Point(endX, endY),
                Size = new Size(r, r),
                IsLargeArc = isLarge,
                SweepDirection = SweepDirection.Clockwise
            });
            var geo = new PathGeometry();
            geo.Figures.Add(fig);
            ScoreArcPath.Data = geo;
        }

        private void UpdateSummaryHeader()
        {
            UpdateScoreGauge(_report.PerformanceScore);

            TxtCpu.Text = _report.CpuName;
            TxtCpuSub.Text = $"{_report.CpuCores}C / {_report.CpuThreads}T · {(_report.IsLaptop ? "Laptop (Battery-Safe)" : "Desktop")}";

            TxtGpu.Text = _report.GpuName;
            string dispSummary = _report.Displays.Count > 0
                ? string.Join(" · ", _report.Displays.Select(d => $"{d.ShortLabel} {d.CurrentHz}Hz"))
                : "No physical display";
            TxtGpuSub.Text = $"{dispSummary} · MSI {(_report.GpuMsiSupported ? "ON" : "OFF")}";

            TxtRam.Text = $"{_report.RamTotalGb:F0} GB {_report.RamType}-{_report.RamConfiguredMhz}";
            TxtRamSub.Text = $"{_report.Memory.AvailableGb:F1} GB avail · {_report.RamDimms} DIMM{(_report.RamDimms == 1 ? " (Single-Ch)" : "s")}";

            TxtDisk.Text = $"C: {_report.SystemDriveFreeGb:F1} / {_report.SystemDriveTotalGb:F0} GB free";
            TxtDiskSub.Text = $"{_report.SystemDriveFreePct:F1}% free · Pagefile {_report.PagefileAllocatedGb:F1} GB";

            var locked = _report.Displays.Where(d => d.CanUpgradeHz).ToList();
            if (locked.Count > 0)
            {
                DisplayAlertBanner.Visibility = Visibility.Visible;
                TxtDisplayAlertBody.Text = string.Join("   |   ", locked.Select(d =>
                    $"{d.ShortLabel}: running {d.CurrentHz} Hz, native {d.MaxProgressiveHz} Hz available ({d.Width}x{d.Height})"));
            }
            else
            {
                DisplayAlertBanner.Visibility = Visibility.Collapsed;
            }

            int devCount = _report.Findings.Count(f => f.Category == "dev");
            TabDev.Content = devCount > 0 ? $"Developer Pack ({devCount})" : "Developer Pack";
            TabStartupRam.Content = $"Startup & RAM ({_report.StartupItems.Count(s => s.IsEnabled)})";
        }

        private void UpdateSelectedCounter()
        {
            if (_report == null) return;
            int selected = _selectionState.Count(kv => kv.Value);
            TxtSelectedSummary.Text = $"{selected} boost{(selected == 1 ? "" : "s")} selected";
        }

        private void UpdateBackupStatus()
        {
            string latest = OptimizationEngine.GetLatestBackupDir();
            if (!string.IsNullOrEmpty(latest))
            {
                BtnRollback.IsEnabled = !_isBusy;
                TxtBackupState.Text = "Backup: " + System.IO.Path.GetFileName(latest);
            }
            else
            {
                BtnRollback.IsEnabled = false;
                TxtBackupState.Text = "Auto-backup before any change";
            }
        }

        private void RenderActiveView()
        {
            if (_report == null || PanelFindings == null) return;

            PanelFindings.Visibility = Visibility.Collapsed;
            PanelStartupRam.Visibility = Visibility.Collapsed;
            PanelDiagnostics.Visibility = Visibility.Collapsed;

            if (TabCore.IsChecked == true)
            {
                PanelFindings.Visibility = Visibility.Visible;
                RenderFindingsList("core");
            }
            else if (TabDev.IsChecked == true)
            {
                PanelFindings.Visibility = Visibility.Visible;
                RenderFindingsList("dev");
            }
            else if (TabStartupRam.IsChecked == true)
            {
                PanelStartupRam.Visibility = Visibility.Visible;
                RenderStartupAndRam();
            }
            else if (TabDiagnostics.IsChecked == true)
            {
                PanelDiagnostics.Visibility = Visibility.Visible;
                RenderDiagnostics();
            }
        }

        private void RenderFindingsList(string category)
        {
            FindingsHost.Children.Clear();
            var items = _report.Findings.Where(f => f.Category == category).ToList();
            int actionable = items.Count(f => f.Status == "ACTIONABLE");
            TxtActionableCount.Text = actionable > 0
                ? $"{actionable} actionable improvement{(actionable == 1 ? "" : "s")}"
                : "All checks optimal in this pack";

            if (items.Count == 0)
            {
                FindingsHost.Children.Add(new TextBlock
                {
                    Text = "No Visual Studio, VS Code, Git, WSL2, or dev repositories detected on this PC — Core Boost covers everything you need.",
                    Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                    FontSize = 13,
                    Margin = new Thickness(4, 16, 4, 4),
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }

            foreach (var f in items)
            {
                bool isAdvisory = f.Status == "ADVISORY";
                var card = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(16, 16, 21)),
                    BorderBrush = new SolidColorBrush(f.Status == "ACTIONABLE" ? Color.FromRgb(82, 68, 22)
                                                    : isAdvisory ? Color.FromRgb(37, 65, 108)
                                                    : Color.FromRgb(36, 36, 46)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var outer = new StackPanel();
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var cb = new CheckBox
                {
                    IsChecked = !isAdvisory && (_selectionState.ContainsKey(f.Id) ? _selectionState[f.Id] : f.DefaultSelected),
                    IsEnabled = !isAdvisory,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 3, 12, 0)
                };
                string fid = f.Id;
                cb.Checked += (s, e) => { _selectionState[fid] = true; UpdateSelectedCounter(); };
                cb.Unchecked += (s, e) => { _selectionState[fid] = false; UpdateSelectedCounter(); };
                Grid.SetColumn(cb, 0);
                grid.Children.Add(cb);

                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = f.Title,
                    FontSize = 13.4,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                });
                stack.Children.Add(new TextBlock
                {
                    Text = f.Summary,
                    FontSize = 12,
                    Foreground = f.Status == "ACTIONABLE"
                        ? new SolidColorBrush(Color.FromRgb(254, 240, 138))
                        : isAdvisory
                            ? new SolidColorBrush(Color.FromRgb(147, 197, 253))
                            : new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    Margin = new Thickness(0, 2, 0, 2),
                    TextWrapping = TextWrapping.Wrap
                });
                stack.Children.Add(new TextBlock
                {
                    Text = f.Detail,
                    FontSize = 11.1,
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 150)),
                    TextWrapping = TextWrapping.Wrap
                });
                Grid.SetColumn(stack, 1);
                grid.Children.Add(stack);

                var rightStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
                if (f.ExactActions != null && f.ExactActions.Count > 0)
                {
                    var detailsPanel = new Border
                    {
                        Visibility = Visibility.Collapsed,
                        Background = new SolidColorBrush(Color.FromRgb(10, 10, 14)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(36, 36, 46)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(10, 6, 10, 6),
                        Margin = new Thickness(26, 8, 0, 2)
                    };
                    var actionsText = new TextBlock
                    {
                        Text = string.Join(Environment.NewLine, f.ExactActions.Select(a => "-> " + a)),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 10.8,
                        Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                        TextWrapping = TextWrapping.Wrap
                    };
                    detailsPanel.Child = actionsText;

                    var inspectBtn = new Button
                    {
                        Content = "Inspect",
                        Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        FontSize = 11,
                        Cursor = System.Windows.Input.Cursors.Hand,
                        Margin = new Thickness(8, 2, 10, 0)
                    };
                    inspectBtn.Click += (s, e) =>
                    {
                        bool show = detailsPanel.Visibility != Visibility.Visible;
                        detailsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                        inspectBtn.Content = show ? "Hide" : "Inspect";
                    };
                    rightStack.Children.Add(inspectBtn);
                    outer.Children.Add(grid);
                    outer.Children.Add(detailsPanel);
                }
                else
                {
                    outer.Children.Add(grid);
                }

                var dotColor = f.Status == "OPTIMAL" ? Color.FromRgb(52, 211, 153)
                             : isAdvisory ? Color.FromRgb(96, 165, 250)
                             : Color.FromRgb(255, 215, 0);
                rightStack.Children.Add(new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(dotColor),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 4, 2, 0),
                    ToolTip = f.Status
                });
                Grid.SetColumn(rightStack, 2);
                grid.Children.Add(rightStack);

                card.Child = outer;
                FindingsHost.Children.Add(card);
            }
        }

        private void RenderStartupAndRam()
        {
            var m = Win32Native.GetMemoryBreakdown();
            _report.Memory = m;
            double freePure = Math.Max(0.05, m.AvailableGb - m.StandbyCacheGb);
            TxtRamLiveHeader.Text = $"Live RAM: {m.InUseGb:F2} GB In Use  ·  {m.StandbyCacheGb:F2} GB Standby Cache  ·  {m.AvailableGb:F2} GB Available ({m.MemoryLoadPct}% load)";
            TxtRamLiveDetail.Text = $"{m.ProcessCount} processes · {m.ThreadCount:N0} threads · {m.HandleCount:N0} handles — Flushing the Standby list fixes DX12/Windows memory-cache micro-stutter safely without closing apps.";

            ColRamInUse.Width = new GridLength(Math.Max(1, m.InUseGb * 10), GridUnitType.Star);
            ColRamStandby.Width = new GridLength(Math.Max(0.5, m.StandbyCacheGb * 10), GridUnitType.Star);
            ColRamFree.Width = new GridLength(Math.Max(0.5, freePure * 10), GridUnitType.Star);
            TxtLegInUse.Text = $"In Use ({m.InUseGb:F1} GB)";
            TxtLegStandby.Text = $"Standby Cache ({m.StandbyCacheGb:F1} GB)";
            TxtLegFree.Text = $"Free ({freePure:F1} GB)";

            TxtActionableCount.Text = $"{_report.StartupItems.Count(s => s.IsEnabled)} enabled / {_report.StartupItems.Count} total startup items";
            StartupHost.Children.Clear();

            if (_report.StartupItems.Count == 0)
            {
                StartupHost.Children.Add(new TextBlock
                {
                    Text = "No HKCU/HKLM Run startup entries found.",
                    Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                    Margin = new Thickness(4, 12, 4, 4)
                });
                return;
            }

            foreach (var item in _report.StartupItems)
            {
                var row = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(16, 16, 21)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(34, 34, 44)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(12, 8, 12, 8),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = $"{item.Name}   ({item.Scope}{(item.IsProtected ? " · Protected" : "")})",
                    FontSize = 12.8,
                    FontWeight = FontWeights.Bold,
                    Foreground = item.IsEnabled ? Brushes.White : new SolidColorBrush(Color.FromRgb(148, 163, 184))
                });
                info.Children.Add(new TextBlock
                {
                    Text = item.Command,
                    FontSize = 10.8,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = new SolidColorBrush(Color.FromRgb(125, 133, 150)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(info, 0);
                g.Children.Add(info);

                var btn = new Button
                {
                    Content = item.IsProtected ? "Protected" : (item.IsEnabled ? "Disable" : "Enable"),
                    IsEnabled = !item.IsProtected,
                    Style = (Style)FindResource("GhostBtn"),
                    MinWidth = 86
                };
                if (!item.IsProtected && !item.IsEnabled)
                    btn.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                var captured = item;
                btn.Click += async (s, e) => await ToggleStartupAsync(captured);
                Grid.SetColumn(btn, 1);
                g.Children.Add(btn);

                row.Child = g;
                StartupHost.Children.Add(row);
            }
        }

        private void RenderDiagnostics()
        {
            TxtActionableCount.Text = $"NEANT BOOST Score: {_report.PerformanceScore}/100";

            int initScore = _initialScore ?? _report.PerformanceScore;
            int delta = _report.PerformanceScore - initScore;
            TxtProofSummary.Text = delta > 0
                ? $"Performance Score jumped {initScore}/100 -> {_report.PerformanceScore}/100 (+{delta} pts)!"
                : $"Current Score: {_report.PerformanceScore}/100 (Baseline captured at launch: {initScore}/100)";

            double diskDelta = _initialFreeDiskGb.HasValue ? _report.SystemDriveFreeGb - _initialFreeDiskGb.Value : 0;
            TxtProofMetrics.Text =
                $"RAM Available: {_report.Memory.AvailableGb:F2} GB (Standby: {_report.Memory.StandbyCacheGb:F2} GB)  ·  " +
                $"System SSD Free: {_report.SystemDriveFreeGb:F2} GB ({(diskDelta >= 0 ? "+" : "")}{diskDelta:F2} GB this session)  ·  " +
                $"Displays: {string.Join(", ", _report.Displays.Select(d => $"{d.ShortLabel} @ {d.CurrentHz}Hz"))}";

            RadarHost.Children.Clear();
            AddRadarLine("RAM Topology",
                $"{_report.RamTotalGb:F1} GB {_report.RamType} · {_report.RamDimms} DIMM(s) · Configured {_report.RamConfiguredMhz} MHz / Rated {_report.RamRatedMhz} MHz",
                _report.RamDimms > 1 && !_report.RamXmpSuspectedOff);
            AddRadarLine("GPU Interrupt Mode",
                $"{_report.GpuName} · PCIe MSI Mode: {(_report.GpuMsiSupported ? "Enabled (Low DPC Latency)" : "Legacy IRQ (Actionable)")}",
                _report.GpuMsiSupported);
            AddRadarLine("SSD Over-Provisioning",
                $"C: {_report.SystemDriveFreeGb:F1} GB free ({_report.SystemDriveFreePct:F1}%) · Pagefile {_report.PagefileAllocatedGb:F1} GB (Peak {_report.PagefilePeakGb:F1} GB)",
                _report.SystemDriveFreePct >= 15.0);
            foreach (var d in _report.Displays)
            {
                AddRadarLine($"Display ({d.ShortLabel})",
                    $"{d.Width}x{d.Height} @ {d.CurrentHz} Hz · Max progressive: {d.MaxProgressiveHz} Hz · Modes: {string.Join("/", d.SupportedHz.Take(6))} Hz",
                    !d.CanUpgradeHz);
            }
            AddRadarLine("Active Physical NICs",
                _report.ActiveNicNames.Count > 0 ? string.Join(" · ", _report.ActiveNicNames) : "None detected",
                _report.ActiveNicNames.Count > 0);
        }

        private void AddRadarLine(string label, string value, bool healthy)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new TextBlock { Text = label, FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)) });
            var valBlock = new TextBlock { Text = value, FontSize = 11.8, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(valBlock, 1);
            g.Children.Add(valBlock);

            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(healthy ? Color.FromRgb(52, 211, 153) : Color.FromRgb(255, 215, 0)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 2, 0)
            };
            Grid.SetColumn(dot, 2);
            g.Children.Add(dot);
            RadarHost.Children.Add(g);
        }

        private void Preset_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            string tag = sender == PresetGamer ? "gamer"
                       : sender == PresetCreator ? "creator"
                       : sender == PresetDev ? "developer"
                       : "minimal";

            foreach (var f in _report.Findings)
            {
                if (f.Status == "ADVISORY") { _selectionState[f.Id] = false; continue; }
                bool inPreset = f.Presets != null && f.Presets.Contains(tag);
                // Keep opt-in Defender dev exclusions unchecked unless user checks manually, or included in developer profile
                if (f.Id == "dev_defender") _selectionState[f.Id] = false;
                else _selectionState[f.Id] = inPreset && f.Status == "ACTIONABLE";
            }
            UpdateSelectedCounter();
            RenderActiveView();
            AppendLog($"Applied '{tag}' selection profile (customize any checkbox before clicking Apply).");
        }

        private void Tab_Checked(object sender, RoutedEventArgs e) => RenderActiveView();

        private async void BtnRescan_Click(object sender, RoutedEventArgs e) => await RunAuditAsync(false);

        private void BtnCopyReport_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            Clipboard.SetText(SystemAuditor.FormatMarkdownReport(_report, _initialScore, _initialFreeRamGb, _initialFreeDiskGb));
            AppendLog("Copied shareable Markdown before/after proof report to clipboard.");
        }

        private void BtnSaveCard_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "PNG Image (*.png)|*.png",
                FileName = $"neant-boost-proof-{_report.PerformanceScore}.png"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    ProofCardExporter.ExportProofCardPng(_report, dlg.FileName, _initialScore, _initialFreeDiskGb);
                    AppendLog("Saved 1200x630 shareable Proof Card PNG to: " + dlg.FileName);
                }
                catch (Exception ex)
                {
                    AppendLog("Proof Card export error: " + ex.Message);
                }
            }
        }

        private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            BtnCheckUpdate.IsEnabled = false;
            AppendLog("Checking GitHub Releases for latest NEANT BOOST version (manual opt-in only)...");
            string msg = await OptimizationEngine.CheckLatestReleaseAsync();
            AppendLog(msg);
            BtnCheckUpdate.IsEnabled = true;
        }

        private void BtnOpenSite_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo("https://neant.tv/boost") { UseShellExecute = true }); } catch { }
        }

        private void BtnOpenBackups_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(OptimizationEngine.BackupRoot);
                Process.Start(new ProcessStartInfo(OptimizationEngine.BackupRoot) { UseShellExecute = true });
            }
            catch { }
        }

        private void BtnExportJson_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "JSON Files (*.json)|*.json",
                FileName = $"neant-boost-audit-{DateTime.Now:yyyyMMdd-HHmm}.json"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, SystemAuditor.FormatJsonReport(_report), new UTF8Encoding(false));
                AppendLog("Exported full audit JSON to: " + dlg.FileName);
            }
        }

        private async void BtnDnsBench_Click(object sender, RoutedEventArgs e)
        {
            BtnDnsBench.IsEnabled = false;
            DnsResultsHost.Children.Clear();
            DnsResultsHost.Children.Add(new TextBlock { Text = "Pinging 1.1.1.1, 8.8.8.8, 9.9.9.9 & 208.67.222.222...", Foreground = new SolidColorBrush(Color.FromRgb(255, 215, 0)), FontSize = 11.8 });
            var results = await SystemAuditor.BenchmarkDnsAsync();
            DnsResultsHost.Children.Clear();
            for (int i = 0; i < results.Count; i++)
            {
                var r = results[i];
                string text = r.Reachable
                    ? $"{(i == 0 ? "[FASTEST] " : "")}{r.Provider} ({r.Ip}) — {r.AvgMs:F1} ms average"
                    : $"{r.Provider} ({r.Ip}) — unreachable";
                DnsResultsHost.Children.Add(new TextBlock
                {
                    Text = text,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.8,
                    Foreground = i == 0 && r.Reachable ? new SolidColorBrush(Color.FromRgb(52, 211, 153)) : Brushes.White,
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }
            AppendLog("DNS latency benchmark complete.");
            BtnDnsBench.IsEnabled = true;
        }

        private void BtnDryRun_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var selected = _selectionState.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            string preview = OptimizationEngine.FormatDryRunPlan(_report, selected);
            foreach (var line in preview.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
                AppendLog(line);
        }

        private async void BtnQuickHz_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            try
            {
                var logs = await Task.Run(() => Win32Native.UnlockMaxRefreshRates());
                foreach (var l in logs) AppendLog(l);
                await RunAuditAsync(false);
            }
            finally { SetBusy(false); }
        }

        private async void BtnFlushRam_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            try
            {
                if (Win32Native.IsAdministrator())
                {
                    string res = await Task.Run(() => Win32Native.FlushStandbyMemoryList());
                    AppendLog(res);
                }
                else
                {
                    await RunElevatedArgsAsync("--flush-ram");
                }
                RenderStartupAndRam();
                UpdateSummaryHeader();
            }
            finally { SetBusy(false); }
        }

        private async Task ToggleStartupAsync(StartupItem item)
        {
            bool targetState = !item.IsEnabled;
            if (item.Scope == "HKCU" || Win32Native.IsAdministrator())
            {
                OptimizationEngine.SetStartupItemEnabled(item, targetState, AppendLog);
                _report.StartupItems = SystemAuditor.EnumerateStartupItems();
                RenderStartupAndRam();
                UpdateSummaryHeader();
                return;
            }

            SetBusy(true);
            try
            {
                string safeName = item.Name.Replace("\"", "");
                await RunElevatedArgsAsync($"--startup-toggle --scope HKLM --name \"{safeName}\" --enable {(targetState ? "true" : "false")}");
                _report.StartupItems = SystemAuditor.EnumerateStartupItems();
                RenderStartupAndRam();
                UpdateSummaryHeader();
            }
            finally { SetBusy(false); }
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

            bool createRp = ChkRestorePoint.IsChecked == true;
            bool needsAdmin = _report.Findings.Any(f => selected.Contains(f.Id) && f.RequiresAdmin);
            SetBusy(true);
            try
            {
                if (!needsAdmin || Win32Native.IsAdministrator())
                {
                    await Task.Run(() => OptimizationEngine.ApplyPlan(selected, createRp, AppendLog));
                }
                else
                {
                    string planFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neant-boost-plan-{Guid.NewGuid():N}.txt");
                    File.WriteAllLines(planFile, selected, Encoding.UTF8);
                    try
                    {
                        string rpFlag = createRp ? "" : " --no-restore-point";
                        await RunElevatedArgsAsync($"--apply-plan \"{planFile}\"{rpFlag}");
                    }
                    finally
                    {
                        try { if (File.Exists(planFile)) File.Delete(planFile); } catch { }
                    }
                }
                await RunAuditAsync(true);
            }
            finally { SetBusy(false); }
        }

        private async void BtnRollback_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true);
            try
            {
                if (Win32Native.IsAdministrator())
                    await Task.Run(() => OptimizationEngine.RestoreLatestBackup(AppendLog));
                else
                    await RunElevatedArgsAsync("--rollback");

                await RunAuditAsync(true);
            }
            finally { SetBusy(false); }
        }

        private async Task RunElevatedArgsAsync(string baseArgs)
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            string logFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neant-boost-{Guid.NewGuid():N}.log");
            AppendLog("Requesting Administrator UAC approval...");

            await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = $"{baseArgs} --log \"{logFile}\"",
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var p = Process.Start(psi))
                    {
                        int readLines = 0;
                        while (p != null && !p.HasExited)
                        {
                            readLines = TailLogFile(logFile, readLines);
                            System.Threading.Thread.Sleep(300);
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

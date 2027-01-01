using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
        private string _activeGoal = "gaming";
        private bool _isBusy;
        private bool _boostCompletedThisSession;

        public MainWindow() : this(false) { }

        public MainWindow(bool captureMode)
        {
            InitializeComponent();
            if (!captureMode)
            {
                SourceInitialized += (s, e) => Win32Native.EnableDarkTitleBar(new WindowInteropHelper(this).Handle);
                Loaded += async (s, e) => await RunAuditAsync(true);
            }
        }

        public void CaptureAllViewsToDirectory(string outDir)
        {
            Directory.CreateDirectory(outDir);
            _report = SystemAuditor.RunAudit();
            _initialScore = _report.PerformanceScore;
            _initialFreeRamGb = _report.Memory.AvailableGb;
            _initialFreeDiskGb = _report.SystemDriveFreeGb;

            ConfigureDefaultGoalFromHardware();
            ApplyGoalToSelection(_activeGoal, logIt: false);
            UpdateAllMetrics();

            // 1. Default Noob-Friendly Quick Boost Home
            NavHome.IsChecked = true;
            RenderActiveView();
            SaveVisualPng(System.IO.Path.Combine(outDir, "01-neant-boost-home.png"));

            // 2. Advanced: Custom Tweaks (with first card Inspect expanded)
            NavTweaks.IsChecked = true;
            SubTabCore.IsChecked = true;
            RenderActiveView();
            ExpandFirstInspectorForCapture();
            SaveVisualPng(System.IO.Path.Combine(outDir, "02-neant-boost-advanced-tweaks.png"));

            // 3. Advanced: Startup & RAM
            NavStartup.IsChecked = true;
            RenderActiveView();
            SaveVisualPng(System.IO.Path.Combine(outDir, "03-neant-boost-startup-ram.png"));

            // 4. Advanced: Hardware & Proof
            NavHardware.IsChecked = true;
            RenderActiveView();
            SaveVisualPng(System.IO.Path.Combine(outDir, "04-neant-boost-hardware-proof.png"));
        }

        private void ExpandFirstInspectorForCapture()
        {
            foreach (var child in FindingsHost.Children)
            {
                if (child is Border card && card.Child is StackPanel sp && sp.Children.Count >= 2)
                {
                    if (sp.Children[1] is Border details)
                    {
                        details.Visibility = Visibility.Visible;
                        if (sp.Children[0] is Grid g && g.Children.Count >= 3 && g.Children[2] is StackPanel rightSp && rightSp.Children.Count > 0 && rightSp.Children[0] is Button btn)
                            btn.Content = "Hide";
                        break;
                    }
                }
            }
        }

        private void SaveVisualPng(string path)
        {
            const double w = 1020;
            const double h = 710;
            const double dpi = 144;
            MainRootGrid.Width = w;
            MainRootGrid.Height = h;
            MainRootGrid.Measure(new Size(w, h));
            MainRootGrid.Arrange(new Rect(0, 0, w, h));
            MainRootGrid.UpdateLayout();

            int pxW = (int)Math.Round(w * dpi / 96.0);
            int pxH = (int)Math.Round(h * dpi / 96.0);
            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(MainRootGrid);

            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                enc.Save(fs);
        }

        private void AppendLog(string text)
        {
            Dispatcher.Invoke(() =>
            {
                TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
                TxtLog.ScrollToEnd();
            });
        }

        private void SetBusy(bool busy, string progressStage = null, int progressPct = 0)
        {
            _isBusy = busy;
            Dispatcher.Invoke(() =>
            {
                BtnHomeBoost.IsEnabled = !busy;
                BtnApply.IsEnabled = !busy;
                BtnDryRun.IsEnabled = !busy;
                BtnRescan.IsEnabled = !busy;
                BtnRollback.IsEnabled = !busy && !string.IsNullOrEmpty(OptimizationEngine.GetLatestBackupDir());
                BtnQuickHz.IsEnabled = !busy;
                BtnFlushRam.IsEnabled = !busy;
                BtnDnsBench.IsEnabled = !busy;

                if (busy && !string.IsNullOrEmpty(progressStage))
                {
                    HomeActionReady.Visibility = Visibility.Collapsed;
                    HomeActionProgress.Visibility = Visibility.Visible;
                    TxtHomeProgressStage.Text = progressStage;
                    HomeProgressBar.Value = Math.Max(5, Math.Min(100, progressPct));
                    TxtHomeProgressPct.Text = $"{Math.Max(5, Math.Min(100, progressPct))}%";
                }
                else if (!busy)
                {
                    HomeActionProgress.Visibility = Visibility.Collapsed;
                    HomeActionReady.Visibility = Visibility.Visible;
                }
            });
        }

        private void UpdateProgressUi(int pct, string stage)
        {
            Dispatcher.Invoke(() =>
            {
                HomeActionReady.Visibility = Visibility.Collapsed;
                HomeActionProgress.Visibility = Visibility.Visible;
                int clamped = Math.Max(5, Math.Min(100, pct));
                HomeProgressBar.Value = clamped;
                TxtHomeProgressPct.Text = clamped + "%";
                if (!string.IsNullOrWhiteSpace(stage))
                    TxtHomeProgressStage.Text = stage;
            });
        }

        private async Task RunAuditAsync(bool resetGoal)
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

                if (resetGoal || _selectionState.Count == 0)
                {
                    ConfigureDefaultGoalFromHardware();
                    ApplyGoalToSelection(_activeGoal, logIt: false);
                }

                UpdateAllMetrics();
                RenderActiveView();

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

        private void ConfigureDefaultGoalFromHardware()
        {
            if (_report == null) return;
            if (_report.DevPackDetected)
            {
                TxtGoalThirdTitle.Text = "Work & Dev";
                TxtGoalThirdDesc.Text = "Core stability plus faster Visual Studio, VS Code, Git & WSL2.";
            }
            else
            {
                TxtGoalThirdTitle.Text = "Creator & Streamer";
                TxtGoalThirdDesc.Text = "GPU & SSD speedups with zero P2P spikes and unchanged mouse feel.";
            }

            if (_report.HasDiscreteGpu && !_report.IsLaptop)
            {
                _activeGoal = "gaming";
                GoalGaming.IsChecked = true;
            }
            else if (_report.DevPackDetected)
            {
                _activeGoal = "workdev";
                GoalThird.IsChecked = true;
            }
            else
            {
                _activeGoal = "balanced";
                GoalBalanced.IsChecked = true;
            }
        }

        private void ApplyGoalToSelection(string goal, bool logIt)
        {
            if (_report == null) return;
            _activeGoal = goal;
            var ids = new HashSet<string>(OptimizationEngine.SelectGoalPlan(_report, goal), StringComparer.OrdinalIgnoreCase);
            _selectionState.Clear();
            foreach (var f in _report.Findings)
                _selectionState[f.Id] = ids.Contains(f.Id);

            UpdateSelectedCounter();
            UpdateHomeActionSummary();
            if (logIt)
                AppendLog($"Selected '{goal}' mode ({ids.Count} safe optimization(s) queued + Standby RAM refresh).");
        }

        private void UpdateAllMetrics()
        {
            if (_report == null) return;
            UpdateScoreGauge(_report.PerformanceScore);
            UpdateHomeHeadlineAndHighlights();
            UpdateHomeActionSummary();
            UpdateRigStrip();
            UpdateBackupStatus();
            UpdateSelectedCounter();

            var locked = _report.Displays.Where(d => d.CanUpgradeHz).ToList();
            if (locked.Count > 0)
            {
                DisplayAlertBanner.Visibility = Visibility.Visible;
                TxtDisplayAlertBody.Text = string.Join("   ·   ", locked.Select(d =>
                    $"{d.ShortLabel}: currently {d.CurrentHz} Hz, native {d.MaxProgressiveHz} Hz ready ({d.Width}x{d.Height})"));
            }
            else
            {
                DisplayAlertBanner.Visibility = Visibility.Collapsed;
            }

            int actionableTotal = _report.Findings.Count(f => f.Status == "ACTIONABLE" && f.Id != "dev_defender");
            TxtNavTweaks.Text = actionableTotal > 0 ? $"Custom Tweaks ({actionableTotal})" : "Custom Tweaks";

            int enabledStartup = _report.StartupItems.Count(s => s.IsEnabled);
            TxtNavStartup.Text = $"Startup & RAM ({enabledStartup})";

            int devCount = _report.Findings.Count(f => f.Category == "dev");
            SubTabDev.Content = devCount > 0 ? $"Developer Pack ({devCount})" : "Developer Pack";
        }

        private void UpdateScoreGauge(int score)
        {
            TxtScoreNum.Text = score.ToString();
            Color ringColor = score >= 88 ? Color.FromRgb(52, 211, 153)
                            : score >= 65 ? Color.FromRgb(255, 215, 0)
                            : Color.FromRgb(245, 158, 11);
            var brush = new SolidColorBrush(ringColor);
            ScoreArcPath.Stroke = brush;
            TxtScoreStatus.Foreground = brush;
            TxtScoreStatus.Text = score >= 90 ? "PEAK TUNED"
                                : score >= 70 ? "BOOST READY"
                                : "NEEDS BOOST";

            double clamped = Math.Max(2, Math.Min(99.9, score));
            double angle = clamped / 100.0 * 360.0;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            double cx = 68, cy = 68, r = 59.75;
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

        private void UpdateHomeHeadlineAndHighlights()
        {
            int score = _report.PerformanceScore;
            if (_boostCompletedThisSession && _initialScore.HasValue && score > _initialScore.Value)
            {
                TxtHomeHeadline.Text = $"Boost complete! Your score jumped {_initialScore.Value} -> {score} (+{score - _initialScore.Value} pts)";
            }
            else if (score >= 92)
            {
                TxtHomeHeadline.Text = "Your PC is running at peak speed";
            }
            else if (score >= 70)
            {
                TxtHomeHeadline.Text = "A few quick tweaks will make your PC snappier";
            }
            else
            {
                TxtHomeHeadline.Text = "Your PC has easy speed left on the table";
            }

            HomeHighlightsHost.Children.Clear();
            foreach (var h in SystemAuditor.BuildHomeHighlights(_report))
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                Color dotCol = h.Status == "good" ? Color.FromRgb(52, 211, 153)
                             : h.Status == "tip" ? Color.FromRgb(96, 165, 250)
                             : Color.FromRgb(255, 215, 0);
                var dot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(dotCol),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 1, 10, 0)
                };
                Grid.SetColumn(dot, 0);
                row.Children.Add(dot);

                var txt = new TextBlock
                {
                    Text = h.Text,
                    FontSize = 12.6,
                    Foreground = h.Status == "action" ? Brushes.White : new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                    FontWeight = h.Status == "action" ? FontWeights.SemiBold : FontWeights.Normal,
                    TextWrapping = TextWrapping.Wrap
                };
                Grid.SetColumn(txt, 1);
                row.Children.Add(txt);

                HomeHighlightsHost.Children.Add(row);
            }
        }

        private void UpdateHomeActionSummary()
        {
            if (_report == null) return;
            int count = _selectionState.Count(kv => kv.Value);
            string modeLabel = _activeGoal == "gaming" ? "Gaming"
                             : _activeGoal == "balanced" ? "Balanced & Safe"
                             : _activeGoal == "workdev" ? "Work & Dev"
                             : "Creator & Streamer";

            if (count > 0)
            {
                TxtHomeActionTitle.Text = $"{modeLabel}: {count} safe improvement{(count == 1 ? "" : "s")} + Standby RAM refresh";
                TxtHomeActionSub.Text = "Automatic backup & Restore Point · Windows Defender, Updates & Printers stay untouched.";
                BtnHomeBoost.Content = "BOOST MY PC";
            }
            else
            {
                TxtHomeActionTitle.Text = $"Your PC is already tuned for {modeLabel}";
                TxtHomeActionSub.Text = $"Click to flush {_report.Memory.StandbyCacheGb:F1} GB Standby RAM cache & clear stale temp files before gaming.";
                BtnHomeBoost.Content = "QUICK RAM REFRESH";
            }
        }

        private void UpdateRigStrip()
        {
            string cpuShort = (_report.CpuName ?? "CPU")
                .Replace("(R)", "").Replace("(TM)", "")
                .Replace("12th Gen ", "").Replace("13th Gen ", "").Replace("14th Gen ", "")
                .Replace("11th Gen ", "").Replace("10th Gen ", "")
                .Replace("  ", " ").Trim();
            string gpuShort = (_report.GpuName ?? "GPU").Replace("NVIDIA GeForce ", "").Trim();
            string disp = _report.Displays.Count > 0
                ? string.Join(" / ", _report.Displays.Take(2).Select(d => $"{d.CurrentHz} Hz"))
                : "Display";
            TxtRigStrip.Text = $"{cpuShort}  ·  {gpuShort} ({disp})  ·  {_report.RamTotalGb:F0} GB {_report.RamType}-{_report.RamConfiguredMhz}  ·  C: {_report.SystemDriveFreeGb:F0} GB free";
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
                TxtBackupState.Text = "Saved: " + System.IO.Path.GetFileName(latest);
            }
            else
            {
                BtnRollback.IsEnabled = false;
                TxtBackupState.Text = "Auto-backup before change";
            }
        }

        private void RenderActiveView()
        {
            if (ViewHome == null || _report == null) return;

            ViewHome.Visibility = Visibility.Collapsed;
            ViewTweaks.Visibility = Visibility.Collapsed;
            ViewStartup.Visibility = Visibility.Collapsed;
            ViewHardware.Visibility = Visibility.Collapsed;
            ViewLog.Visibility = Visibility.Collapsed;

            if (NavHome.IsChecked == true)
            {
                ViewHome.Visibility = Visibility.Visible;
                TxtPageTitle.Text = "Quick Boost";
                TxtPageSubtitle.Text = "Simple 1-click speedups for your PC · 100% free, open source & reversible";
            }
            else if (NavTweaks.IsChecked == true)
            {
                ViewTweaks.Visibility = Visibility.Visible;
                TxtPageTitle.Text = "Custom Tweaks";
                TxtPageSubtitle.Text = "Inspect every Registry & Win32 action, run Dry-Run, or toggle modules individually";
                RenderFindingsList(SubTabDev.IsChecked == true ? "dev" : "core");
            }
            else if (NavStartup.IsChecked == true)
            {
                ViewStartup.Visibility = Visibility.Visible;
                TxtPageTitle.Text = "Startup & RAM";
                TxtPageSubtitle.Text = "Purge Windows Standby RAM cache and manage Task-Manager-synced startup apps";
                RenderStartupAndRam();
            }
            else if (NavHardware.IsChecked == true)
            {
                ViewHardware.Visibility = Visibility.Visible;
                TxtPageTitle.Text = "Hardware & Proof";
                TxtPageSubtitle.Text = "Hardware bottleneck radar, on-demand DNS latency test & shareable Proof Cards";
                RenderDiagnostics();
            }
            else if (NavLog.IsChecked == true)
            {
                ViewLog.Visibility = Visibility.Visible;
                TxtPageTitle.Text = "Activity Log";
                TxtPageSubtitle.Text = "Full transparent execution log, Dry-Run previews & manual GitHub update check";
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
                    Text = "No Visual Studio, VS Code, Git, WSL2, or dev repositories detected on this PC — Core System covers everything you need.",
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
                    Background = new SolidColorBrush(Color.FromRgb(16, 16, 22)),
                    BorderBrush = new SolidColorBrush(f.Status == "ACTIONABLE" ? Color.FromRgb(82, 68, 22)
                                                    : isAdvisory ? Color.FromRgb(37, 65, 108)
                                                    : Color.FromRgb(34, 34, 46)),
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
                cb.Checked += (s, e) => { _selectionState[fid] = true; UpdateSelectedCounter(); UpdateHomeActionSummary(); };
                cb.Unchecked += (s, e) => { _selectionState[fid] = false; UpdateSelectedCounter(); UpdateHomeActionSummary(); };
                Grid.SetColumn(cb, 0);
                grid.Children.Add(cb);

                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = f.Title,
                    FontSize = 13.2,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                });
                stack.Children.Add(new TextBlock
                {
                    Text = f.Summary,
                    FontSize = 11.9,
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
                    FontSize = 11,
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
                        Background = new SolidColorBrush(Color.FromRgb(10, 10, 15)),
                        BorderBrush = new SolidColorBrush(Color.FromRgb(34, 34, 46)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(10, 7, 10, 7),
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
                        FontSize = 11.2,
                        Cursor = Cursors.Hand,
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
            TxtRamLiveHeader.Text = $"Live RAM: {m.InUseGb:F1} GB In Use  ·  {m.StandbyCacheGb:F1} GB Standby  ·  {m.AvailableGb:F1} GB Avail ({m.MemoryLoadPct}% load)";
            TxtRamLiveDetail.Text = $"{m.ProcessCount} processes · {m.ThreadCount:N0} threads · {m.HandleCount:N0} handles — Flushing Standby cache eliminates DX12/Windows memory-list stutters safely without closing open apps.";

            ColRamInUse.Width = new GridLength(Math.Max(1, m.InUseGb * 10), GridUnitType.Star);
            ColRamStandby.Width = new GridLength(Math.Max(0.5, m.StandbyCacheGb * 10), GridUnitType.Star);
            ColRamFree.Width = new GridLength(Math.Max(0.5, freePure * 10), GridUnitType.Star);
            TxtLegInUse.Text = $"In Use ({m.InUseGb:F1} GB)";
            TxtLegStandby.Text = $"Standby Cache ({m.StandbyCacheGb:F1} GB)";
            TxtLegFree.Text = $"Free ({freePure:F1} GB)";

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
                    Background = new SolidColorBrush(Color.FromRgb(16, 16, 22)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(34, 34, 46)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(13, 9, 13, 9),
                    Margin = new Thickness(0, 0, 0, 7)
                };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                info.Children.Add(new TextBlock
                {
                    Text = $"{item.Name}   ({item.Scope}{(item.IsProtected ? " · Protected" : "")})",
                    FontSize = 12.6,
                    FontWeight = FontWeights.Bold,
                    Foreground = item.IsEnabled ? Brushes.White : new SolidColorBrush(Color.FromRgb(148, 163, 184))
                });
                info.Children.Add(new TextBlock
                {
                    Text = item.Command,
                    FontSize = 10.6,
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
                    MinWidth = 84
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
            int initScore = _initialScore ?? _report.PerformanceScore;
            int delta = _report.PerformanceScore - initScore;
            TxtProofSummary.Text = delta > 0
                ? $"Score jumped {initScore}/100 -> {_report.PerformanceScore}/100 (+{delta} pts)!"
                : $"Current Score: {_report.PerformanceScore}/100 (Baseline at launch: {initScore}/100)";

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
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(165) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            g.Children.Add(new TextBlock { Text = label, FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(186, 196, 212)) });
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

        // ---- Navigation & Profile Events ----

        private void Nav_Checked(object sender, RoutedEventArgs e) => RenderActiveView();
        private void SubTab_Checked(object sender, RoutedEventArgs e)
        {
            if (NavTweaks?.IsChecked == true) RenderActiveView();
        }
        private void BtnGotoTweaks_Click(object sender, RoutedEventArgs e) { NavTweaks.IsChecked = true; }
        private void RigStrip_Click(object sender, MouseButtonEventArgs e) { NavHardware.IsChecked = true; }

        private void Goal_Click(object sender, RoutedEventArgs e)
        {
            string goal = sender == GoalGaming ? "gaming"
                        : sender == GoalBalanced ? "balanced"
                        : (_report != null && _report.DevPackDetected ? "workdev" : "creator");
            ApplyGoalToSelection(goal, logIt: true);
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
                if (f.Id == "dev_defender") _selectionState[f.Id] = false;
                else _selectionState[f.Id] = inPreset && f.Status == "ACTIONABLE";
            }
            UpdateSelectedCounter();
            UpdateHomeActionSummary();
            RenderActiveView();
            AppendLog($"Applied '{tag}' profile in Custom Tweaks.");
        }

        // ---- Main Actions ----

        private async void BtnHomeBoost_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var selected = _selectionState.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            await ExecuteApplyWorkflowAsync(selected, flushStandbyAfter: true, showHomeSuccess: true);
        }

        private async void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var selected = _selectionState.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            if (selected.Count == 0)
            {
                AppendLog("Select at least one optimization in Custom Tweaks first.");
                NavLog.IsChecked = true;
                return;
            }
            await ExecuteApplyWorkflowAsync(selected, flushStandbyAfter: false, showHomeSuccess: false);
        }

        private async Task ExecuteApplyWorkflowAsync(List<string> selected, bool flushStandbyAfter, bool showHomeSuccess)
        {
            bool createRp = ChkRestorePoint.IsChecked == true;
            bool needsAdmin = flushStandbyAfter || _report.Findings.Any(f => selected.Contains(f.Id) && f.RequiresAdmin);
            int beforeScore = _report.PerformanceScore;
            double beforeStandby = _report.Memory.StandbyCacheGb;

            SetBusy(true, selected.Count > 0 ? "Preparing safe boost plan..." : "Refreshing Standby RAM & temp cache...", 10);
            try
            {
                if (!needsAdmin || Win32Native.IsAdministrator())
                {
                    await Task.Run(() => OptimizationEngine.ApplyPlan(
                        selected,
                        createRp,
                        AppendLog,
                        flushStandbyRam: flushStandbyAfter,
                        progress: (pct, stage) => UpdateProgressUi(pct, stage)));
                }
                else
                {
                    string planFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neant-boost-plan-{Guid.NewGuid():N}.txt");
                    File.WriteAllLines(planFile, selected, Encoding.UTF8);
                    try
                    {
                        string rpFlag = createRp ? "" : " --no-restore-point";
                        string flushFlag = flushStandbyAfter ? " --flush-after" : "";
                        await RunElevatedArgsAsync($"--apply-plan \"{planFile}\"{rpFlag}{flushFlag}");
                    }
                    finally
                    {
                        try { if (File.Exists(planFile)) File.Delete(planFile); } catch { }
                    }
                }

                _boostCompletedThisSession = true;
                await RunAuditAsync(resetGoal: false);
                ApplyGoalToSelection(_activeGoal, logIt: false);

                if (showHomeSuccess)
                {
                    HomeExpressTip.Visibility = Visibility.Collapsed;
                    HomeSuccessBanner.Visibility = Visibility.Visible;
                    int delta = _report.PerformanceScore - beforeScore;
                    double freedRam = Math.Max(0, beforeStandby - _report.Memory.StandbyCacheGb);
                    if (delta > 0)
                        TxtHomeSuccessTitle.Text = $"Done! Score {beforeScore} -> {_report.PerformanceScore} (+{delta} pts) · Backup saved";
                    else if (freedRam >= 0.15)
                        TxtHomeSuccessTitle.Text = $"Refreshed! Score {_report.PerformanceScore}/100 · Freed ~{freedRam:F1} GB Standby RAM";
                    else
                        TxtHomeSuccessTitle.Text = $"All set! Your PC is running at {_report.PerformanceScore}/100";
                }
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void BtnDryRun_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            var selected = _selectionState.Where(kv => kv.Value).Select(kv => kv.Key).ToList();
            string preview = OptimizationEngine.FormatDryRunPlan(_report, selected);
            foreach (var line in preview.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
                AppendLog(line);
            NavLog.IsChecked = true;
        }

        private async void BtnQuickHz_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Unlocking native monitor refresh rates...", 50);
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
            SetBusy(true, "Flushing Windows Standby RAM cache...", 55);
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
                UpdateAllMetrics();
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
                UpdateAllMetrics();
                return;
            }

            SetBusy(true);
            try
            {
                string safeName = item.Name.Replace("\"", "");
                await RunElevatedArgsAsync($"--startup-toggle --scope HKLM --name \"{safeName}\" --enable {(targetState ? "true" : "false")}");
                _report.StartupItems = SystemAuditor.EnumerateStartupItems();
                RenderStartupAndRam();
                UpdateAllMetrics();
            }
            finally { SetBusy(false); }
        }

        private async void BtnRollback_Click(object sender, RoutedEventArgs e)
        {
            SetBusy(true, "Restoring your previous snapshot backup...", 40);
            try
            {
                if (Win32Native.IsAdministrator())
                    await Task.Run(() => OptimizationEngine.RestoreLatestBackup(AppendLog));
                else
                    await RunElevatedArgsAsync("--rollback");

                HomeSuccessBanner.Visibility = Visibility.Collapsed;
                HomeExpressTip.Visibility = Visibility.Visible;
                await RunAuditAsync(true);
            }
            finally { SetBusy(false); }
        }

        private async void BtnRescan_Click(object sender, RoutedEventArgs e) => await RunAuditAsync(false);

        private void BtnCopyReport_Click(object sender, RoutedEventArgs e)
        {
            if (_report == null) return;
            Clipboard.SetText(SystemAuditor.FormatMarkdownReport(_report, _initialScore, _initialFreeRamGb, _initialFreeDiskGb));
            AppendLog("Copied shareable Markdown before/after proof report to clipboard.");
        }

        private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
        {
            Clipboard.SetText(TxtLog.Text ?? "");
            AppendLog("Copied activity log to clipboard.");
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

        private async void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            BtnCheckUpdate.IsEnabled = false;
            AppendLog("Checking GitHub Releases for latest NEANT BOOST version (manual opt-in only)...");
            string msg = await OptimizationEngine.CheckLatestReleaseAsync();
            AppendLog(msg);
            BtnCheckUpdate.IsEnabled = true;
        }

        private void BtnOpenSite_Click(object sender, RoutedEventArgs e) => OpenUrl("https://neant.tv/boost");
        private void BtnOpenExpress_Click(object sender, RoutedEventArgs e) => OpenUrl("https://neant.tv/boost#editions");
        private void BtnOpenGitHub_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/GeoffreyKnobloch/neant-boost");

        private void BtnOpenBackups_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(OptimizationEngine.BackupRoot);
                Process.Start(new ProcessStartInfo(OptimizationEngine.BackupRoot) { UseShellExecute = true });
            }
            catch { }
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private async Task RunElevatedArgsAsync(string baseArgs)
        {
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            string id = Guid.NewGuid().ToString("N");
            string logFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neant-boost-{id}.log");
            string progressFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neant-boost-{id}.prog");
            AppendLog("Requesting Administrator UAC approval...");
            UpdateProgressUi(12, "Waiting for Windows UAC approval...");

            await Task.Run(() =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = exePath,
                        Arguments = $"{baseArgs} --log \"{logFile}\" --progress \"{progressFile}\"",
                        UseShellExecute = true,
                        Verb = "runas"
                    };
                    using (var p = Process.Start(psi))
                    {
                        int readLines = 0;
                        while (p != null && !p.HasExited)
                        {
                            readLines = TailLogFile(logFile, readLines);
                            ReadProgressFile(progressFile);
                            System.Threading.Thread.Sleep(220);
                        }
                        TailLogFile(logFile, readLines);
                        ReadProgressFile(progressFile);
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
                    try { if (File.Exists(progressFile)) File.Delete(progressFile); } catch { }
                }
            });
        }

        private void ReadProgressFile(string progressFile)
        {
            if (!File.Exists(progressFile)) return;
            try
            {
                string raw = File.ReadAllText(progressFile, Encoding.UTF8).Trim();
                int idx = raw.IndexOf('|');
                if (idx > 0 && int.TryParse(raw.Substring(0, idx), out int pct))
                    UpdateProgressUi(pct, raw.Substring(idx + 1));
            }
            catch { }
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

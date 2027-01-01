using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace NeantBoost.Express
{
    public partial class ExpressWindow : Window
    {
        private readonly bool _previewMode;
        private readonly bool _rollbackMode;
        private readonly bool _silentClose;
        private readonly bool _createRestorePoint;
        private DispatcherTimer _closeTimer;
        private int _secondsLeft = 4;

        public ExpressWindow(bool previewMode, bool rollbackMode, bool silentClose, bool createRestorePoint, bool captureMode)
        {
            _previewMode = previewMode;
            _rollbackMode = rollbackMode;
            _silentClose = silentClose;
            _createRestorePoint = createRestorePoint;
            InitializeComponent();
            if (!captureMode)
                Loaded += async (s, e) => await RunExpressWorkflowAsync();
        }

        public void CapturePreviewToPng(string outPng)
        {
            var report = SystemAuditor.RunAudit();
            var plan = OptimizationEngine.SelectGoalPlan(report, "express");
            UpdateScoreArc(report.PerformanceScore, isDone: false);
            ExpressProgress.Value = 100;
            ExpressProgress.Foreground = new SolidColorBrush(Color.FromRgb(255, 215, 0));
            TxtStageTitle.Text = plan.Count > 0
                ? $"Ready to Boost · {plan.Count} safe tweaks + RAM flush"
                : $"Peak Tuned ({report.PerformanceScore}/100) · RAM Refreshed";
            TxtStageSub.Text = "Zero menus: auto-backup, smart boost, flush Standby RAM & close.";
            TxtCountdown.Text = "Closing in 4s...";
            BtnKeepOpen.Visibility = Visibility.Visible;
            BtnUndo.Visibility = Visibility.Visible;

            const double w = 492;
            const double h = 270;
            const double dpi = 144;
            var host = new System.Windows.Controls.Grid
            {
                Width = w,
                Height = h,
                Background = new SolidColorBrush(Color.FromRgb(7, 7, 9))
            };
            Content = null;
            host.Children.Add(ExpressRoot);
            host.Measure(new Size(w, h));
            host.Arrange(new Rect(0, 0, w, h));
            host.UpdateLayout();

            int pxW = (int)Math.Round(w * dpi / 96.0);
            int pxH = (int)Math.Round(h * dpi / 96.0);
            var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
            rtb.Render(host);

            string dir = System.IO.Path.GetDirectoryName(outPng);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = new FileStream(outPng, FileMode.Create, FileAccess.Write))
                enc.Save(fs);
        }

        private async Task RunExpressWorkflowAsync()
        {
            try
            {
                if (_rollbackMode)
                {
                    SetStage(30, "Restoring last NEANT BOOST backup...", "Reverting registry keys, pagefile & config files cleanly.");
                    await Task.Run(() => OptimizationEngine.RestoreLatestBackup(_ => { }));
                    var afterRb = await Task.Run(() => SystemAuditor.RunAudit());
                    UpdateScoreArc(afterRb.PerformanceScore, isDone: true);
                    SetStage(100, "Backup restored cleanly!", "Reboot when convenient to finalize restored system settings.", done: true);
                    StartAutoCloseCountdown(allowUndo: false);
                    return;
                }

                SetStage(12, "Auditing your PC hardware & displays...", "Checking monitor Hz, GPU latency, RAM cache & dev stack.");
                var before = await Task.Run(() => SystemAuditor.RunAudit());
                UpdateScoreArc(before.PerformanceScore, isDone: false);
                var plan = OptimizationEngine.SelectGoalPlan(before, "express");

                if (_previewMode)
                {
                    SetStage(100,
                        plan.Count > 0 ? $"Preview: {plan.Count} safe boosts + Standby RAM flush" : $"Preview: PC Peak Tuned ({before.PerformanceScore}/100)",
                        "Read-only preview mode — no changes made. Launch normally to auto-boost.",
                        done: true);
                    BtnKeepOpen.Visibility = Visibility.Visible;
                    TxtCountdown.Text = "Preview mode · close anytime";
                    return;
                }

                double beforeStandby = before.Memory.StandbyCacheGb;
                await Task.Run(() => OptimizationEngine.ApplyPlan(
                    plan,
                    createRestorePoint: _createRestorePoint,
                    log: _ => { },
                    flushStandbyRam: true,
                    progress: (pct, stage) =>
                    {
                        int mapped = 18 + (int)Math.Round(pct * 0.72);
                        Dispatcher.Invoke(() =>
                        {
                            ExpressProgress.Value = Math.Min(92, mapped);
                            if (!string.IsNullOrWhiteSpace(stage))
                                TxtStageTitle.Text = stage;
                        });
                    }));

                SetStage(95, "Measuring before -> after improvement...", "Verifying score jump & reclaimed Standby RAM.");
                var after = await Task.Run(() => SystemAuditor.RunAudit());
                UpdateScoreArc(after.PerformanceScore, isDone: true);

                int delta = after.PerformanceScore - before.PerformanceScore;
                double freedRam = Math.Max(0, beforeStandby - after.Memory.StandbyCacheGb);
                string title;
                string sub;
                if (delta > 0)
                {
                    title = $"PC Boosted! {before.PerformanceScore} -> {after.PerformanceScore} (+{delta} pts)";
                    sub = freedRam >= 0.15
                        ? $"Applied {plan.Count} safe boosts · Freed ~{freedRam:F1} GB Standby RAM · Backup saved."
                        : $"Applied {plan.Count} safe boosts · Snapshot backup & Restore Point saved.";
                }
                else if (freedRam >= 0.15)
                {
                    title = $"Peak Tuned ({after.PerformanceScore}/100) · Freed {freedRam:F1} GB RAM";
                    sub = "Your Windows & display tweaks are already active — Standby RAM refreshed.";
                }
                else
                {
                    title = $"All Set! Your PC is Peak Tuned ({after.PerformanceScore}/100)";
                    sub = "Displays, GPU, latency, SSD & privacy optimizations are active.";
                }

                SetStage(100, title, sub, done: true);
                StartAutoCloseCountdown(allowUndo: !string.IsNullOrEmpty(OptimizationEngine.GetLatestBackupDir()));
            }
            catch (Exception ex)
            {
                SetStage(100, "Express run encountered an issue", ex.Message, done: false);
                TxtCountdown.Text = "Close anytime";
            }
        }

        private void SetStage(int pct, string title, string sub, bool done = false)
        {
            Dispatcher.Invoke(() =>
            {
                ExpressProgress.Value = Math.Max(4, Math.Min(100, pct));
                if (done)
                    ExpressProgress.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                TxtStageTitle.Text = title;
                TxtStageSub.Text = sub;
            });
        }

        private void UpdateScoreArc(int score, bool isDone)
        {
            Dispatcher.Invoke(() =>
            {
                TxtScore.Text = score.ToString();
                Color col = (isDone || score >= 88) ? Color.FromRgb(52, 211, 153)
                          : score >= 65 ? Color.FromRgb(255, 215, 0)
                          : Color.FromRgb(245, 158, 11);
                ExpressScoreArc.Stroke = new SolidColorBrush(col);

                double clamped = Math.Max(2, Math.Min(99.9, score));
                double angle = clamped / 100.0 * 360.0;
                double rad = (angle - 90.0) * Math.PI / 180.0;
                double cx = 42, cy = 42, r = 35.75;
                var fig = new PathFigure { StartPoint = new Point(cx, cy - r), IsClosed = false };
                fig.Segments.Add(new ArcSegment
                {
                    Point = new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad)),
                    Size = new Size(r, r),
                    IsLargeArc = angle > 180.0,
                    SweepDirection = SweepDirection.Clockwise
                });
                var geo = new PathGeometry();
                geo.Figures.Add(fig);
                ExpressScoreArc.Data = geo;
            });
        }

        private void StartAutoCloseCountdown(bool allowUndo)
        {
            if (_silentClose)
            {
                Close();
                return;
            }

            BtnKeepOpen.Visibility = Visibility.Visible;
            if (allowUndo) BtnUndo.Visibility = Visibility.Visible;
            _secondsLeft = 4;
            TxtCountdown.Text = $"Done · closing in {_secondsLeft}s...";

            _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _closeTimer.Tick += (s, e) =>
            {
                _secondsLeft--;
                if (_secondsLeft <= 0)
                {
                    _closeTimer.Stop();
                    Close();
                }
                else
                {
                    TxtCountdown.Text = $"Done · closing in {_secondsLeft}s...";
                }
            };
            _closeTimer.Start();
        }

        private void Header_Drag(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void BtnKeepOpen_Click(object sender, RoutedEventArgs e)
        {
            _closeTimer?.Stop();
            BtnKeepOpen.Visibility = Visibility.Collapsed;
            TxtCountdown.Text = "Auto-close paused · close anytime";
        }

        private async void BtnUndo_Click(object sender, RoutedEventArgs e)
        {
            _closeTimer?.Stop();
            BtnUndo.IsEnabled = false;
            BtnKeepOpen.Visibility = Visibility.Collapsed;
            SetStage(45, "Restoring previous backup...", "Reverting registry & configuration changes safely.");
            await Task.Run(() => OptimizationEngine.RestoreLatestBackup(_ => { }));
            var refreshed = await Task.Run(() => SystemAuditor.RunAudit());
            UpdateScoreArc(refreshed.PerformanceScore, isDone: true);
            SetStage(100, "Changes undone cleanly", "Original settings restored from Documents\\NeantBoost-Backups.", done: true);
            TxtCountdown.Text = "Restored · close anytime";
        }

        private void BtnOpenFullApp_Click(object sender, RoutedEventArgs e)
        {
            _closeTimer?.Stop();
            try
            {
                string dir = System.IO.Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName) ?? "";
                string sibling = System.IO.Path.Combine(dir, "NeantBoost.exe");
                if (File.Exists(sibling))
                    Process.Start(new ProcessStartInfo(sibling) { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo("https://neant.tv/boost") { UseShellExecute = true });
            }
            catch { }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            _closeTimer?.Stop();
            Close();
        }
    }
}

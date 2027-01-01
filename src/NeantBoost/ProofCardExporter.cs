using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace NeantBoost
{
    /// <summary>
    /// Renders a broadcast-grade 1200x630 Obsidian/White/Gold Before->After Proof Card PNG
    /// natively via WPF RenderTargetBitmap (zero external libraries).
    /// </summary>
    public static class ProofCardExporter
    {
        public static string ExportProofCardPng(
            SystemAuditReport report,
            string outputPath,
            int? initialScore = null,
            double? initialFreeDiskGb = null)
        {
            const int width = 1200;
            const int height = 630;

            int beforeScore = initialScore ?? report.PerformanceScore;
            int afterScore = report.PerformanceScore;
            int delta = afterScore - beforeScore;

            var root = new Grid
            {
                Width = width,
                Height = height,
                Background = new LinearGradientBrush(
                    Color.FromRgb(14, 13, 18),
                    Color.FromRgb(7, 7, 9),
                    new Point(0, 0),
                    new Point(1, 1))
            };

            // Outer subtle gold frame
            var frame = new Border
            {
                Margin = new Thickness(28),
                CornerRadius = new CornerRadius(22),
                BorderBrush = new SolidColorBrush(Color.FromArgb(110, 255, 215, 0)),
                BorderThickness = new Thickness(2),
                Background = new SolidColorBrush(Color.FromRgb(11, 11, 15)),
                Padding = new Thickness(42, 34, 42, 30)
            };

            var mainGrid = new Grid();
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            mainGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ROW 0: Header Brand Lockup + Free/Open-Source Callout
            var header = new Grid { Margin = new Thickness(0, 0, 0, 26) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var brandStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var emblem = new Canvas { Width = 54, Height = 54, Margin = new Thickness(0, 0, 16, 0) };
            emblem.Children.Add(new Ellipse
            {
                Width = 54,
                Height = 54,
                Stroke = new SolidColorBrush(Color.FromRgb(255, 215, 0)),
                StrokeThickness = 2.5,
                Fill = new SolidColorBrush(Color.FromRgb(7, 7, 9))
            });
            emblem.Children.Add(new Line { X1 = 19.5, Y1 = 4, X2 = 19.5, Y2 = 50, Stroke = Brushes.White, StrokeThickness = 4.6 });
            emblem.Children.Add(new Line { X1 = 4, Y1 = 35, X2 = 50, Y2 = 35, Stroke = Brushes.White, StrokeThickness = 3.0 });
            brandStack.Children.Add(emblem);

            var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var wordmark = new StackPanel { Orientation = Orientation.Horizontal };
            wordmark.Children.Add(new TextBlock
            {
                Text = "NEANT",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 36,
                FontWeight = FontWeights.Black,
                Foreground = Brushes.White
            });
            wordmark.Children.Add(new TextBlock
            {
                Text = " BOOST",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 36,
                FontWeight = FontWeights.Black,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 215, 0))
            });
            titleStack.Children.Add(wordmark);
            titleStack.Children.Add(new TextBlock
            {
                Text = $"v{report.Version}  ·  by Neant TV  ·  100% Free & MIT Open Source",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 15,
                Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175))
            });
            brandStack.Children.Add(titleStack);
            header.Children.Add(brandStack);

            var rightUrl = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            rightUrl.Children.Add(new TextBlock
            {
                Text = "neant.tv/boost",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 215, 0)),
                HorizontalAlignment = HorizontalAlignment.Right
            });
            rightUrl.Children.Add(new TextBlock
            {
                Text = "irm https://neant.tv/boost.ps1 | iex",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(rightUrl, 1);
            header.Children.Add(rightUrl);
            mainGrid.Children.Add(header);

            // ROW 1: Left Score Ring + Right 4 Hardware Proof Cards
            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(320) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Score Card
            var scoreCard = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(16, 16, 22)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(46, 42, 26)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 0, 24, 0)
            };
            var scoreStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            var gaugeGrid = new Grid { Width = 176, Height = 176, HorizontalAlignment = HorizontalAlignment.Center };
            gaugeGrid.Children.Add(new Ellipse
            {
                Width = 176,
                Height = 176,
                Stroke = new SolidColorBrush(Color.FromRgb(35, 35, 48)),
                StrokeThickness = 14,
                Fill = new SolidColorBrush(Color.FromRgb(9, 9, 13))
            });

            Color ringColor = afterScore >= 88 ? Color.FromRgb(52, 211, 153)
                            : afterScore >= 65 ? Color.FromRgb(255, 215, 0)
                            : Color.FromRgb(245, 158, 11);
            double clamped = Math.Max(2, Math.Min(99.9, afterScore));
            double angle = clamped / 100.0 * 360.0;
            double rad = (angle - 90.0) * Math.PI / 180.0;
            double cx = 88, cy = 88, r = 81;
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
            gaugeGrid.Children.Add(new System.Windows.Shapes.Path
            {
                Data = geo,
                Stroke = new SolidColorBrush(ringColor),
                StrokeThickness = 14,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });

            var scoreCenter = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            scoreCenter.Children.Add(new TextBlock
            {
                Text = afterScore.ToString(),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 54,
                FontWeight = FontWeights.Black,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            scoreCenter.Children.Add(new TextBlock
            {
                Text = "BOOST SCORE",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -6, 0, 0)
            });
            gaugeGrid.Children.Add(scoreCenter);
            scoreStack.Children.Add(gaugeGrid);

            scoreStack.Children.Add(new TextBlock
            {
                Text = delta > 0 ? $"Before {beforeScore} -> After {afterScore} (+{delta} pts)" : $"Verified Audit: {afterScore} / 100",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(delta > 0 ? Color.FromRgb(52, 211, 153) : Color.FromRgb(255, 215, 0)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 16, 0, 4)
            });
            int optimalCount = report.Findings.Count(f => f.Status == "OPTIMAL");
            int totalChecks = report.Findings.Count(f => f.Status != "ADVISORY");
            scoreStack.Children.Add(new TextBlock
            {
                Text = $"{optimalCount} / {totalChecks} checks optimal",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(156, 163, 175)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            scoreCard.Child = scoreStack;
            body.Children.Add(scoreCard);

            // Right 2x2 Hardware Metrics Grid
            var statsGrid = new Grid();
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            statsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            string displaySummary = report.Displays.Count > 0
                ? string.Join("\n", report.Displays.Take(2).Select(d => $"{d.ShortLabel}: {d.Width}x{d.Height} @ {d.CurrentHz} Hz"))
                : "Virtual / Headless Adapter";
            string diskNote = initialFreeDiskGb.HasValue && Math.Abs(report.SystemDriveFreeGb - initialFreeDiskGb.Value) >= 0.1
                ? $"{report.SystemDriveFreeGb:F1} GB free ({(report.SystemDriveFreeGb - initialFreeDiskGb.Value >= 0 ? "+" : "")}{report.SystemDriveFreeGb - initialFreeDiskGb.Value:F1} GB)"
                : $"{report.SystemDriveFreeGb:F1} / {report.SystemDriveTotalGb:F0} GB free ({report.SystemDriveFreePct:F1}%)";

            AddMetricCard(statsGrid, 0, 0, "PROCESSOR & PLATFORM", report.CpuName,
                $"{report.CpuCores}C / {report.CpuThreads}T  ·  {(report.IsLaptop ? "Laptop (Battery-Safe)" : "Desktop")}");
            AddMetricCard(statsGrid, 0, 1, "GRAPHICS & DISPLAYS", report.GpuName,
                displaySummary);
            AddMetricCard(statsGrid, 1, 0, "MEMORY & STANDBY", $"{report.RamTotalGb:F0} GB {report.RamType}-{report.RamConfiguredMhz} ({report.RamDimms} DIMM{(report.RamDimms == 1 ? "" : "s")})",
                $"Available: {report.Memory.AvailableGb:F1} GB  ·  Standby Cache: {report.Memory.StandbyCacheGb:F1} GB");
            AddMetricCard(statsGrid, 1, 1, "SYSTEM SSD & SAFETY", diskNote,
                $"Pagefile: {report.PagefileAllocatedGb:F1} GB  ·  Zero Telemetry · 1-Click Rollback");

            Grid.SetColumn(statsGrid, 1);
            body.Children.Add(statsGrid);
            Grid.SetRow(body, 1);
            mainGrid.Children.Add(body);

            // ROW 2: Bottom Broadcast Strip
            var footer = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(32, 32, 44)),
                BorderThickness = new Thickness(0, 1.5, 0, 0),
                Padding = new Thickness(0, 16, 0, 0),
                Margin = new Thickness(0, 22, 0, 0)
            };
            var footGrid = new Grid();
            footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footGrid.Children.Add(new TextBlock
            {
                Text = "NEANT TV. ONE APPLICATION. EVERYTHING. EVERYWHERE.",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11))
            });
            var stamp = new TextBlock
            {
                Text = "Zero Paywalls · Zero Adware · github.com/GeoffreyKnobloch/neant-boost",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184))
            };
            Grid.SetColumn(stamp, 1);
            footGrid.Children.Add(stamp);
            footer.Child = footGrid;
            Grid.SetRow(footer, 2);
            mainGrid.Children.Add(footer);

            frame.Child = mainGrid;
            root.Children.Add(frame);

            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();

            var rtb = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(root);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));

            string dir = System.IO.Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
                encoder.Save(fs);

            return outputPath;
        }

        private static void AddMetricCard(Grid parent, int row, int col, string label, string primary, string secondary)
        {
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(16, 16, 22)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(36, 36, 48)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(20, 16, 20, 16),
                Margin = new Thickness(col == 0 ? 0 : 8, row == 0 ? 0 : 8, col == 0 ? 8 : 0, row == 0 ? 8 : 0)
            };
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11)),
                Margin = new Thickness(0, 0, 0, 6)
            });
            sp.Children.Add(new TextBlock
            {
                Text = primary,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            });
            sp.Children.Add(new TextBlock
            {
                Text = secondary,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 13.5,
                Foreground = new SolidColorBrush(Color.FromRgb(180, 190, 206)),
                TextWrapping = TextWrapping.Wrap
            });
            card.Child = sp;
            Grid.SetRow(card, row);
            Grid.SetColumn(card, col);
            parent.Children.Add(card);
        }
    }
}

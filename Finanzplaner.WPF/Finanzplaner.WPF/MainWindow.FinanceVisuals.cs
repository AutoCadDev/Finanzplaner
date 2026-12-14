using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.WPF;
using SkiaSharp;

namespace Finanzplaner_Wpf;

public partial class MainWindow
{
    private static void ChartPair(Panel panel, out StackPanel first, out StackPanel second)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
        first = new StackPanel { Margin = new Thickness(0, 0, 6, 0) };
        second = new StackPanel { Margin = new Thickness(6, 0, 0, 0) };
        Grid.SetColumn(second, 1);
        grid.Children.Add(first);
        grid.Children.Add(second);
        panel.Children.Add(grid);
    }

    private static void AddGauge(Panel panel, string title, decimal? ratio, string note, Brush color)
    {
        var card = VisibleChartSection(panel, title);
        var dial = new Grid { Width = 152, Height = 146, HorizontalAlignment = HorizontalAlignment.Center };
        dial.Children.Add(GaugeArc(1, ThemeBrush("StrokeBrush")));
        if (ratio > 0) dial.Children.Add(GaugeArc((double)Math.Min(ratio.Value, 1), color));

        string label = ratio?.ToString("P0", German) ?? "–";
        dial.Children.Add(new TextBlock
        {
            Text = label, FontSize = 31, FontWeight = FontWeights.SemiBold, Foreground = color,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });
        AutomationProperties.SetName(dial, $"{title}: {label}");
        card.Children.Add(dial);
        Caption(card, note);
    }

    private static System.Windows.Shapes.Path GaugeArc(double fraction, Brush color)
    {
        const double radius = 62;
        const double startAngle = 135;
        const double sweep = 270;
        static Point PointAt(double angle)
        {
            double radians = angle * Math.PI / 180;
            return new Point(76 + radius * Math.Cos(radians), 73 + radius * Math.Sin(radians));
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(PointAt(startAngle), false, false);
            context.ArcTo(PointAt(startAngle + sweep * fraction), new Size(radius, radius), 0,
                sweep * fraction > 180, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return new System.Windows.Shapes.Path
        {
            Data = geometry, Stroke = color, StrokeThickness = 10,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
    }

    private static void AddDonut(Panel panel, string title, IEnumerable<(string Name, decimal Amount)> parts,
        string emptyMessage)
    {
        var card = VisibleChartSection(panel, title);
        var values = parts.Where(x => x.Amount > 0).OrderByDescending(x => x.Amount).ToArray();
        if (values.Length == 0)
        {
            Caption(card, emptyMessage);
            return;
        }

        var shown = values.Take(5).ToList();
        if (values.Length > 5)
            shown.Add(("Weitere", values.Skip(5).Sum(x => x.Amount)));
        decimal total = shown.Sum(x => x.Amount);
        SKColor[] colors = { ChartTeal, ChartAmber, ChartBlue, ChartRed, new(177, 152, 216), new(142, 131, 118) };
        var display = new Grid { MinHeight = 175 };
        display.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        display.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        var ring = new PieChart
        {
            Height = 170, LegendPosition = LegendPosition.Hidden,
            Series = shown.Select((x, i) => new PieSeries<double>
            {
                Name = $"{x.Name} · {Money(x.Amount)}", Values = new[] { (double)x.Amount },
                InnerRadius = 44, Fill = new SolidColorPaint(colors[i])
            }).ToArray()
        };
        display.Children.Add(ring);
        display.Children.Add(new TextBlock
        {
            Text = Money(total), FontWeight = FontWeights.SemiBold, FontSize = 14, Foreground = Navy,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        });
        var legend = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(legend, 1);
        for (int i = 0; i < shown.Count; i++)
        {
            var item = shown[i];
            var color = colors[i];
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), ToolTip = Money(item.Amount) };
            var indicator = new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 0),
                Background = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue))
            };
            DockPanel.SetDock(indicator, Dock.Left);
            row.Children.Add(indicator);
            var share = new TextBlock { Text = (item.Amount / total).ToString("P0", German), Foreground = Muted, Margin = new Thickness(6, 0, 0, 0) };
            DockPanel.SetDock(share, Dock.Right);
            row.Children.Add(share);
            row.Children.Add(new TextBlock { Text = item.Name, Foreground = Navy, TextTrimming = TextTrimming.CharacterEllipsis });
            legend.Children.Add(row);
        }
        display.Children.Add(legend);
        card.Children.Add(display);
    }
}

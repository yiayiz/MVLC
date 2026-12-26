using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Mvlc.Models;
using Mvlc.Services;

namespace Mvlc.Controls;

/// <summary>布局缩略预览：竖屏格用主题强调色、横屏格用青色，与布局选择器一致。</summary>
public sealed class LayoutPreview : FrameworkElement
{
    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
        nameof(Layout), typeof(LayoutDefinition), typeof(LayoutPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public LayoutDefinition? Layout
    {
        get => (LayoutDefinition?)GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    public LayoutPreview()
    {
        ThemeService.ThemeChanged += OnThemeChanged;
        Unloaded += (_, _) => ThemeService.ThemeChanged -= OnThemeChanged;
        Loaded += (_, _) => ThemeService.ThemeChanged += OnThemeChanged;
    }

    private void OnThemeChanged()
    {
        if (Dispatcher.CheckAccess()) InvalidateVisual();
        else Dispatcher.BeginInvoke(new Action(InvalidateVisual), DispatcherPriority.Render);
    }

    private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        var bg = Res("CellBgBrush", Brushes.Black);
        var border = Res("BorderBrush", Brushes.DimGray);
        var labelBrush = Res("TextBrush", Brushes.White);
        var portraitColor = (Res("AccentBrush", Brushes.DodgerBlue) as SolidColorBrush)?.Color ?? Colors.DodgerBlue;
        var landscapeColor = (Res("TealBrush", Brushes.Teal) as SolidColorBrush)?.Color ?? Colors.Teal;

        dc.DrawRoundedRectangle(bg, new Pen(border, 1), new Rect(0.5, 0.5, w - 1, h - 1), 3, 3);

        var layout = Layout;
        if (layout == null || layout.Cells.Length == 0) return;

        double pad = 4, gap = 2.5;
        double availW = w - 2 * pad - gap * (layout.ColCount - 1);
        double availH = h - 2 * pad - gap * (layout.RowCount - 1);
        double sumC = layout.ColWeights.Sum();
        double sumR = layout.RowWeights.Sum();
        if (sumC <= 0 || sumR <= 0) return;

        var cw = layout.ColWeights.Select(x => availW * x / sumC).ToArray();
        var rh = layout.RowWeights.Select(x => availH * x / sumR).ToArray();

        double XOf(int c) { double x = pad; for (int i = 0; i < c; i++) x += cw[i] + gap; return x; }
        double YOf(int r) { double y = pad; for (int i = 0; i < r; i++) y += rh[i] + gap; return y; }
        double WOf(int c, int cs) { double s = 0; for (int i = 0; i < cs; i++) s += cw[c + i]; return s + gap * (cs - 1); }
        double HOf(int r, int rs) { double s = 0; for (int i = 0; i < rs; i++) s += rh[r + i]; return s + gap * (rs - 1); }

        int pc = 0, lc = 0;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var cell in layout.Cells)
        {
            var x = XOf(cell.Col);
            var y = YOf(cell.Row);
            var cwCell = WOf(cell.Col, cell.ColSpan);
            var chCell = HOf(cell.Row, cell.RowSpan);
            bool portrait = cell.Kind == CellKind.Portrait;
            var color = portrait ? portraitColor : landscapeColor;
            var fill = new SolidColorBrush(Color.FromArgb(0x2E, color.R, color.G, color.B));
            var pen = new Pen(new SolidColorBrush(color), 1);
            dc.DrawRoundedRectangle(fill, pen, new Rect(x, y, cwCell, chCell), 2, 2);

            string label = portrait ? $"竖{++pc}" : $"横{++lc}";
            if (cwCell < 22 || chCell < 14) continue;
            double fontSize = Math.Min(10.5, Math.Min(cwCell / 3.4, chCell / 1.7));
            var ft = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                fontSize, labelBrush, dpi);
            dc.DrawText(ft, new Point(x + (cwCell - ft.Width) / 2, y + (chCell - ft.Height) / 2));
        }
    }
}

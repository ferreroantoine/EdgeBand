using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeBand;

/// <summary>
/// Tableau de bord CPU / GPU / RAM affiché dans une bande.
/// Vertical (bandes gauche / droite) : sections détaillées avec mini-graphes.
/// Horizontal (bandes haut / bas) : une ligne compacte qui se réduit pour tenir dans la hauteur.
/// </summary>
public sealed class Dashboard : Border
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    private static readonly Brush Label = Freeze(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x86)));
    private static readonly Brush Value = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE8)));
    private static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x60)));
    private static readonly Brush Track = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x20)));
    private static readonly Brush Divider = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B)));
    private static readonly Brush Warm = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xB3, 0x4C)));
    private static readonly Brush Hot = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0x5C, 0x54)));

    private static readonly Color CpuAccent = Color.FromRgb(0x4C, 0xA8, 0xF0);
    private static readonly Color GpuAccent = Color.FromRgb(0xE8, 0x54, 0x5C);
    private static readonly Color RamAccent = Color.FromRgb(0x5C, 0xC8, 0x8C);
    private static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");

    private readonly bool _vertical;
    private IDisposable? _subscription;

    private TextBlock? _cpuName, _gpuName;
    private Sparkline? _cpuSpark, _gpuSpark;
    private IMetric _cpuLoad = null!, _cpuTemp = null!, _cpuClock = null!;
    private IMetric? _cpuPower, _gpuHot, _gpuClock, _gpuFan;
    private IMetric _gpuLoad = null!, _gpuTemp = null!, _gpuVram = null!, _gpuPower = null!, _ram = null!;

    public Dashboard(bool vertical)
    {
        _vertical = vertical;
        Background = Brushes.Black;
        if (vertical) BuildVertical(); else BuildHorizontal();
    }

    // ---------- Cycle de vie ----------

    public void Start()
    {
        _subscription ??= SensorHub.Subscribe(s => Dispatcher.BeginInvoke(() => { if (_subscription != null) Apply(s); }));
    }

    public void Stop()
    {
        _subscription?.Dispose();
        _subscription = null;
    }

    // ---------- Construction : vertical ----------

    private void BuildVertical()
    {
        Padding = new Thickness(18, 22, 18, 22);
        var root = new StackPanel();
        Child = root;
        var cpu = Freeze(new SolidColorBrush(CpuAccent));
        var gpu = Freeze(new SolidColorBrush(GpuAccent));
        var ram = Freeze(new SolidColorBrush(RamAccent));

        root.Children.Add(Header("PROCESSEUR", cpu, out _cpuName));
        root.Children.Add(_cpuSpark = new Sparkline(CpuAccent));
        _cpuLoad = Add(root, new MetricRow("Charge", cpu, bar: true));
        _cpuTemp = Add(root, new MetricRow("Température"));
        _cpuClock = Add(root, new MetricRow("Fréquence"));
        _cpuPower = Add(root, new MetricRow("Puissance"));
        root.Children.Add(Separator());

        root.Children.Add(Header("CARTE GRAPHIQUE", gpu, out _gpuName));
        root.Children.Add(_gpuSpark = new Sparkline(GpuAccent));
        _gpuLoad = Add(root, new MetricRow("Charge", gpu, bar: true));
        _gpuTemp = Add(root, new MetricRow("Température"));
        _gpuHot = Add(root, new MetricRow("Point chaud"));
        _gpuVram = Add(root, new MetricRow("VRAM", gpu, bar: true));
        _gpuClock = Add(root, new MetricRow("Fréquence"));
        _gpuPower = Add(root, new MetricRow("Puissance"));
        _gpuFan = Add(root, new MetricRow("Ventilateur"));
        root.Children.Add(Separator());

        root.Children.Add(Header("MÉMOIRE", ram, out var ramName));
        ramName.Visibility = Visibility.Collapsed;
        _ram = Add(root, new MetricRow("Utilisée", ram, bar: true));
    }

    // ---------- Construction : horizontal ----------

    private void BuildHorizontal()
    {
        Padding = new Thickness(14, 4, 14, 4);
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // Conçu pour ~40 DIP de haut ; réduit proportionnellement si la bande est plus fine.
        Child = new Viewbox
        {
            Child = line,
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var cpu = Freeze(new SolidColorBrush(CpuAccent));
        var gpu = Freeze(new SolidColorBrush(GpuAccent));
        var ram = Freeze(new SolidColorBrush(RamAccent));

        line.Children.Add(SectionTag("CPU", cpu));
        _cpuLoad = Add(line, new MetricChip(cpu, bar: true));
        _cpuClock = Add(line, new MetricChip());
        _cpuTemp = Add(line, new MetricChip());
        line.Children.Add(Gap());

        line.Children.Add(SectionTag("GPU", gpu));
        _gpuLoad = Add(line, new MetricChip(gpu, bar: true));
        _gpuTemp = Add(line, new MetricChip());
        _gpuVram = Add(line, new MetricChip(gpu, bar: true));
        _gpuPower = Add(line, new MetricChip());
        line.Children.Add(Gap());

        line.Children.Add(SectionTag("RAM", ram));
        _ram = Add(line, new MetricChip(ram, bar: true));
    }

    private static FrameworkElement SectionTag(string text, Brush accent)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        sp.Children.Add(new Border { Width = 3, Height = 12, Background = accent, Margin = new Thickness(0, 0, 6, 0) });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Label, FontFamily = TextFont, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    private static FrameworkElement Gap() => new Border { Width = 1, Height = 18, Background = Divider, Margin = new Thickness(14, 0, 14, 0) };

    // ---------- Affichage ----------

    private void Apply(Snapshot s)
    {
        if (_cpuName != null) _cpuName.Text = s.CpuName;
        _cpuSpark?.Push(s.CpuLoad);
        _cpuLoad.Set(Pct(s.CpuLoad), s.CpuLoad / 100);
        _cpuTemp.Set(Temp(s.CpuTemp, _vertical ? "n/d (admin)" : null), null, TempBrush(s.CpuTemp));
        _cpuClock.Set(s.CpuClockMHz is float c ? (c / 1000).ToString("0.00", Fr) + " GHz" : null);
        _cpuPower?.Set(Watts(s.CpuPower));

        if (_gpuName != null) _gpuName.Text = s.GpuName;
        _gpuSpark?.Push(s.GpuLoad);
        _gpuLoad.Set(Pct(s.GpuLoad), s.GpuLoad / 100);
        _gpuTemp.Set(Temp(s.GpuTemp), null, TempBrush(s.GpuTemp));
        _gpuHot?.Set(Temp(s.GpuHotSpot), null, TempBrush(s.GpuHotSpot, warm: 85, hot: 100));
        if (s.VramUsedMB is float vu && s.VramTotalMB is float vt && vt > 0)
            _gpuVram.Set($"{(vu / 1024).ToString("0.0", Fr)} / {(vt / 1024).ToString("0", Fr)} Go", vu / vt);
        else
            _gpuVram.Set(s.VramUsedMB is float v2 ? (v2 / 1024).ToString("0.0", Fr) + " Go" : null);
        _gpuClock?.Set(s.GpuClockMHz is float g ? g.ToString("0", Fr) + " MHz" : null);
        _gpuPower.Set(Watts(s.GpuPower));
        _gpuFan?.Set(s.GpuFanRpm is float f ? f.ToString("0", Fr) + " tr/min" : null);

        if (s.RamUsedGB is double ru && s.RamTotalGB is double rt && rt > 0)
            _ram.Set($"{ru.ToString("0.0", Fr)} / {rt.ToString("0", Fr)} Go", (float)(ru / rt));
        else
            _ram.Set(null);
    }

    private static string? Pct(float? v) => v is float x ? x.ToString("0", Fr) + " %" : null;
    private static string? Watts(float? v) => v is float x && x > 0 ? x.ToString("0", Fr) + " W" : null;
    private static string? Temp(float? v, string? missing = null) =>
        v is float x && x > 0 ? x.ToString("0", Fr) + " °C" : missing;

    private static Brush TempBrush(float? t, float warm = 75, float hot = 88) =>
        t is not float x || x <= 0 ? Dim : x >= hot ? Hot : x >= warm ? Warm : Value;

    // ---------- Éléments ----------

    private static T Add<T>(Panel p, T m) where T : IMetric { p.Children.Add(m.Element); return m; }

    private static FrameworkElement Header(string title, Brush accent, out TextBlock name)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Border { Width = 3, Height = 11, Background = accent, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Label, FontFamily = TextFont });
        sp.Children.Add(line);
        name = new TextBlock
        {
            Text = "…", FontSize = 14, Foreground = Value, Margin = new Thickness(11, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"),
        };
        sp.Children.Add(name);
        return sp;
    }

    private static FrameworkElement Separator() =>
        new Border { Height = 1, Background = Divider, Margin = new Thickness(0, 16, 0, 16) };

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private interface IMetric
    {
        FrameworkElement Element { get; }
        void Set(string? text, float? fraction = null, Brush? brush = null);
    }

    /// <summary>Ligne « libellé … valeur » avec barre optionnelle (mise en page verticale).</summary>
    private sealed class MetricRow : IMetric
    {
        public FrameworkElement Element { get; }
        private readonly TextBlock _value;
        private readonly ScaleTransform? _bar;

        public MetricRow(string label, Brush? accent = null, bool bar = false)
        {
            var grid = new Grid { Margin = new Thickness(11, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var l = new TextBlock { Text = label, FontSize = 12.5, Foreground = Label, FontFamily = TextFont, TextTrimming = TextTrimming.CharacterEllipsis };
            _value = new TextBlock { Text = "—", FontSize = 12.5, Foreground = Value, FontFamily = TextFont, Margin = new Thickness(8, 0, 0, 0) };
            Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            Grid.SetColumn(_value, 1);
            grid.Children.Add(l);
            grid.Children.Add(_value);

            if (bar && accent != null)
            {
                var host = MakeBar(accent, out _bar, double.NaN);
                Grid.SetRow(host, 1);
                Grid.SetColumnSpan(host, 2);
                grid.Children.Add(host);
            }
            Element = grid;
        }

        public void Set(string? text, float? fraction = null, Brush? brush = null)
        {
            _value.Text = text ?? "—";
            _value.Foreground = text == null ? Dim : brush ?? Value;
            if (_bar != null) _bar.ScaleX = Math.Clamp(fraction ?? 0, 0, 1);
        }
    }

    /// <summary>Valeur compacte avec mini-barre dessous (mise en page horizontale).</summary>
    private sealed class MetricChip : IMetric
    {
        public FrameworkElement Element { get; }
        private readonly TextBlock _value;
        private readonly ScaleTransform? _bar;

        public MetricChip(Brush? accent = null, bool bar = false)
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
            _value = new TextBlock { Text = "—", FontSize = 13, Foreground = Value, FontFamily = TextFont };
            Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            sp.Children.Add(_value);
            if (bar && accent != null) sp.Children.Add(MakeBar(accent, out _bar, 52));
            Element = sp;
        }

        public void Set(string? text, float? fraction = null, Brush? brush = null)
        {
            _value.Text = text ?? "—";
            _value.Foreground = text == null ? Dim : brush ?? Value;
            if (_bar != null) _bar.ScaleX = Math.Clamp(fraction ?? 0, 0, 1);
        }
    }

    private static FrameworkElement MakeBar(Brush accent, out ScaleTransform scale, double width)
    {
        scale = new ScaleTransform(0, 1);
        var track = new Border { Height = 3, Background = Track, CornerRadius = new CornerRadius(1.5) };
        var fill = new Border
        {
            Height = 3, Background = accent, CornerRadius = new CornerRadius(1.5),
            RenderTransform = scale, RenderTransformOrigin = new Point(0, 0.5),
        };
        var host = new Grid { Margin = new Thickness(0, 4, 0, 2), Width = width };
        host.Children.Add(track);
        host.Children.Add(fill);
        return host;
    }

    // ---------- Mini-graphe de charge (60 dernières secondes) ----------

    private sealed class Sparkline : Border
    {
        private const int Capacity = 60;
        private readonly Queue<double> _values = new();
        private readonly Polyline _line;
        private readonly Polygon _area;

        public Sparkline(Color accent)
        {
            Height = 34;
            Margin = new Thickness(11, 2, 0, 8);
            Background = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0D)));
            CornerRadius = new CornerRadius(3);
            ClipToBounds = true;

            var canvas = new Canvas();
            _area = new Polygon { Fill = Freeze(new SolidColorBrush(Color.FromArgb(0x38, accent.R, accent.G, accent.B))) };
            _line = new Polyline { Stroke = Freeze(new SolidColorBrush(accent)), StrokeThickness = 1.25, StrokeLineJoin = PenLineJoin.Round };
            canvas.Children.Add(_area);
            canvas.Children.Add(_line);
            Child = canvas;
            SizeChanged += (_, _) => Redraw();
        }

        public void Push(float? v)
        {
            _values.Enqueue(v ?? 0);
            while (_values.Count > Capacity) _values.Dequeue();
            Redraw();
        }

        private void Redraw()
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0 || _values.Count == 0) return;
            double step = w / (Capacity - 1);
            double x0 = w - step * (_values.Count - 1);
            var pts = new PointCollection(_values.Count);
            int i = 0;
            foreach (var v in _values)
                pts.Add(new Point(x0 + step * i++, h - 2 - Math.Clamp(v, 0, 100) / 100 * (h - 4)));
            _line.Points = pts;
            _area.Points = new PointCollection(pts) { new Point(w, h), new Point(x0, h) };
        }
    }
}

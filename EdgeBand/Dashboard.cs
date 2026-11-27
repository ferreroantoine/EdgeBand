using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeBand;

/// <summary>Mode 2 : tableau de bord sobre CPU / GPU / RAM.</summary>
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

    private readonly Config _cfg;
    private readonly object _sync = new();
    private Sensors? _sensors;
    private Timer? _timer;
    private volatile bool _running;

    private readonly TextBlock _cpuName, _gpuName;
    private readonly Sparkline _cpuSpark, _gpuSpark;
    private readonly MetricRow _cpuLoad, _cpuTemp, _cpuClock, _cpuPower;
    private readonly MetricRow _gpuLoad, _gpuTemp, _gpuHot, _gpuVram, _gpuClock, _gpuPower, _gpuFan;
    private readonly MetricRow _ram;

    public Dashboard(Config cfg)
    {
        _cfg = cfg;
        Background = Brushes.Black;
        Padding = new Thickness(18, 22, 18, 22);

        var root = new StackPanel();
        Child = root;

        var cpuBrush = Freeze(new SolidColorBrush(CpuAccent));
        var gpuBrush = Freeze(new SolidColorBrush(GpuAccent));
        var ramBrush = Freeze(new SolidColorBrush(RamAccent));

        // CPU
        root.Children.Add(Header("PROCESSEUR", cpuBrush, out _cpuName));
        _cpuSpark = new Sparkline(CpuAccent);
        root.Children.Add(_cpuSpark);
        _cpuLoad = Add(root, new MetricRow("Charge", cpuBrush, bar: true));
        _cpuTemp = Add(root, new MetricRow("Température"));
        _cpuClock = Add(root, new MetricRow("Fréquence"));
        _cpuPower = Add(root, new MetricRow("Puissance"));
        root.Children.Add(Separator());

        // GPU
        root.Children.Add(Header("CARTE GRAPHIQUE", gpuBrush, out _gpuName));
        _gpuSpark = new Sparkline(GpuAccent);
        root.Children.Add(_gpuSpark);
        _gpuLoad = Add(root, new MetricRow("Charge", gpuBrush, bar: true));
        _gpuTemp = Add(root, new MetricRow("Température"));
        _gpuHot = Add(root, new MetricRow("Point chaud"));
        _gpuVram = Add(root, new MetricRow("VRAM", gpuBrush, bar: true));
        _gpuClock = Add(root, new MetricRow("Fréquence"));
        _gpuPower = Add(root, new MetricRow("Puissance"));
        _gpuFan = Add(root, new MetricRow("Ventilateur"));
        root.Children.Add(Separator());

        // RAM
        root.Children.Add(Header("MÉMOIRE", ramBrush, out var ramName));
        ramName.Visibility = Visibility.Collapsed;
        _ram = Add(root, new MetricRow("Utilisée", ramBrush, bar: true));
    }

    // ---------- Cycle de vie ----------

    public void Start()
    {
        if (_running) return;
        _running = true;
        _timer = new Timer(Tick, null, 0, Timeout.Infinite);
    }

    public void Stop()
    {
        _running = false;
        _timer?.Dispose();
        _timer = null;
        lock (_sync)
        {
            _sensors?.Dispose();   // libère LibreHardwareMonitor quand la bande repasse en noir
            _sensors = null;
        }
    }

    private void Tick(object? _)
    {
        if (!_running) return;
        Snapshot? snap = null;
        lock (_sync)
        {
            try
            {
                if (_sensors == null)
                {
                    _sensors = new Sensors();
                    _sensors.Open();
                }
                snap = _sensors.Read();
            }
            catch (Exception ex) { Log.Write("Tableau de bord : " + ex.Message); }
        }

        if (snap != null && _running)
            Dispatcher.BeginInvoke(() => { if (_running) Apply(snap); });

        if (_running)
        {
            try { _timer?.Change(_cfg.RefreshMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    // ---------- Affichage ----------

    private void Apply(Snapshot s)
    {
        _cpuName.Text = s.CpuName;
        _cpuSpark.Push(s.CpuLoad);
        _cpuLoad.Set(Pct(s.CpuLoad), s.CpuLoad / 100);
        _cpuTemp.Set(Temp(s.CpuTemp, "n/d (admin)"), null, TempBrush(s.CpuTemp));
        _cpuClock.Set(s.CpuClockMHz is float c ? (c / 1000).ToString("0.00", Fr) + " GHz" : null);
        _cpuPower.Set(Watts(s.CpuPower));

        _gpuName.Text = s.GpuName;
        _gpuSpark.Push(s.GpuLoad);
        _gpuLoad.Set(Pct(s.GpuLoad), s.GpuLoad / 100);
        _gpuTemp.Set(Temp(s.GpuTemp), null, TempBrush(s.GpuTemp));
        _gpuHot.Set(Temp(s.GpuHotSpot), null, TempBrush(s.GpuHotSpot, warm: 85, hot: 100));
        if (s.VramUsedMB is float vu && s.VramTotalMB is float vt && vt > 0)
            _gpuVram.Set($"{(vu / 1024).ToString("0.0", Fr)} / {(vt / 1024).ToString("0", Fr)} Go", vu / vt);
        else
            _gpuVram.Set(s.VramUsedMB is float v2 ? (v2 / 1024).ToString("0.0", Fr) + " Go" : null);
        _gpuClock.Set(s.GpuClockMHz is float g ? g.ToString("0", Fr) + " MHz" : null);
        _gpuPower.Set(Watts(s.GpuPower));
        _gpuFan.Set(s.GpuFanRpm is float f ? f.ToString("0", Fr) + " tr/min" : null);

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

    // ---------- Construction ----------

    private static MetricRow Add(Panel p, MetricRow r) { p.Children.Add(r.Element); return r; }

    private static FrameworkElement Header(string title, Brush accent, out TextBlock name)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Border { Width = 3, Height = 11, Background = accent, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock
        {
            Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Label,
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
        });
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

    // ---------- Ligne de mesure ----------

    private sealed class MetricRow
    {
        public readonly FrameworkElement Element;
        private readonly TextBlock _value;
        private readonly ScaleTransform? _bar;

        public MetricRow(string label, Brush? accent = null, bool bar = false)
        {
            var grid = new Grid { Margin = new Thickness(11, 3, 0, 3) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var font = new FontFamily("Segoe UI Variable Text, Segoe UI");
            var l = new TextBlock { Text = label, FontSize = 12.5, Foreground = Label, FontFamily = font, TextTrimming = TextTrimming.CharacterEllipsis };
            _value = new TextBlock { Text = "—", FontSize = 12.5, Foreground = Value, FontFamily = font, Margin = new Thickness(8, 0, 0, 0) };
            Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
            Grid.SetColumn(_value, 1);
            grid.Children.Add(l);
            grid.Children.Add(_value);

            if (bar && accent != null)
            {
                _bar = new ScaleTransform(0, 1);
                var track = new Border { Height = 3, Background = Track, Margin = new Thickness(0, 4, 0, 2), CornerRadius = new CornerRadius(1.5) };
                var fill = new Border
                {
                    Height = 3, Background = accent, CornerRadius = new CornerRadius(1.5),
                    RenderTransform = _bar, RenderTransformOrigin = new Point(0, 0.5),
                };
                var host = new Grid();
                host.Children.Add(track);
                host.Children.Add(new Border { Margin = track.Margin, Child = fill });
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

    // ---------- Mini-graphe de charge (60 dernières secondes) ----------

    private sealed class Sparkline : Border
    {
        private const int Capacity = 60;
        private readonly Queue<double> _values = new();
        private readonly Polyline _line;
        private readonly Polygon _area;
        private readonly Canvas _canvas;

        public Sparkline(Color accent)
        {
            Height = 34;
            Margin = new Thickness(11, 2, 0, 8);
            Background = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0D)));
            CornerRadius = new CornerRadius(3);
            ClipToBounds = true;

            _canvas = new Canvas();
            _area = new Polygon { Fill = Freeze(new SolidColorBrush(Color.FromArgb(0x38, accent.R, accent.G, accent.B))) };
            _line = new Polyline
            {
                Stroke = Freeze(new SolidColorBrush(accent)), StrokeThickness = 1.25,
                StrokeLineJoin = PenLineJoin.Round,
            };
            _canvas.Children.Add(_area);
            _canvas.Children.Add(_line);
            Child = _canvas;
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

            var area = new PointCollection(pts) { new Point(w, h), new Point(x0, h) };
            _area.Points = area;
        }
    }
}

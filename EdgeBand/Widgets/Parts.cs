using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace EdgeBand;

/// <summary>Palette, polices et formats communs aux widgets (fond noir de la bande).</summary>
internal static class W
{
    public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static readonly Brush Label = Freeze(new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x86)));
    public static readonly Brush Value = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE8)));
    public static readonly Brush Dim = Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x60)));
    public static readonly Brush Track = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x20)));
    public static readonly Brush Divider = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1B)));
    public static readonly Brush Panel = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0B, 0x0D)));
    public static readonly Brush Warm = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0xB3, 0x4C)));
    public static readonly Brush Hot = Freeze(new SolidColorBrush(Color.FromRgb(0xF2, 0x5C, 0x54)));

    public static readonly Color CpuAccent = Color.FromRgb(0x4C, 0xA8, 0xF0);
    public static readonly Color GpuAccent = Color.FromRgb(0xE8, 0x54, 0x5C);
    public static readonly Color RamAccent = Color.FromRgb(0x5C, 0xC8, 0x8C);
    public static readonly Color NetAccent = Color.FromRgb(0xB0, 0x7C, 0xF0);
    public static readonly Color NetUpAccent = Color.FromRgb(0xF0, 0x9C, 0x5C);
    public static readonly Color DiskAccent = Color.FromRgb(0x4C, 0xD0, 0xC8);
    public static readonly Color MediaAccent = Color.FromRgb(0x5C, 0xD6, 0x7A);
    public static readonly Color WeatherAccent = Color.FromRgb(0xF2, 0xC2, 0x4C);
    public static readonly Color ClockAccent = Color.FromRgb(0xE4, 0xE4, 0xE8);

    public static readonly FontFamily TextFont = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    public static readonly FontFamily SymbolFont = new("Segoe UI Emoji, Segoe UI Symbol");

    public static Brush Solid(Color c) => Freeze(new SolidColorBrush(c));

    public static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    // ---------- Formats ----------

    public static string? Pct(float? v) => v is float x ? x.ToString("0", Fr) + " %" : null;
    public static string? Watts(float? v) => v is float x && x > 0 ? x.ToString("0", Fr) + " W" : null;
    public static string? Temp(float? v, string? missing = null) =>
        v is float x && x > 0 ? x.ToString("0", Fr) + " °C" : missing;

    public static Brush TempBrush(float? t, float warm = 75, float hot = 88) =>
        t is not float x || x <= 0 ? Dim : x >= hot ? Hot : x >= warm ? Warm : Value;

    /// <summary>Débit en octets/s : « 12,3 Mo/s », « 850 Ko/s ».</summary>
    public static string Rate(double bytesPerSec)
    {
        if (bytesPerSec >= 1024d * 1024 * 1024) return (bytesPerSec / (1024d * 1024 * 1024)).ToString("0.0", Fr) + " Go/s";
        if (bytesPerSec >= 1024d * 1024 * 10) return (bytesPerSec / (1024d * 1024)).ToString("0", Fr) + " Mo/s";
        if (bytesPerSec >= 1024d * 1024) return (bytesPerSec / (1024d * 1024)).ToString("0.0", Fr) + " Mo/s";
        if (bytesPerSec >= 1024) return (bytesPerSec / 1024).ToString("0", Fr) + " Ko/s";
        return bytesPerSec.ToString("0", Fr) + " o/s";
    }

    /// <summary>Taille en octets : « 412 Go », « 1,8 To ».</summary>
    public static string Size(double bytes)
    {
        const double G = 1024d * 1024 * 1024;
        if (bytes >= G * 1024) return (bytes / (G * 1024)).ToString("0.0", Fr) + " To";
        if (bytes >= G * 100) return (bytes / G).ToString("0", Fr) + " Go";
        return (bytes / G).ToString("0.0", Fr) + " Go";
    }

    // ---------- Éléments ----------

    public static FrameworkElement Header(string title, Brush accent, out TextBlock name)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Border { Width = 3, Height = 11, Background = accent, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        line.Children.Add(new TextBlock { Text = title, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Label, FontFamily = TextFont });
        sp.Children.Add(line);
        name = new TextBlock
        {
            Text = "…", FontSize = 14, Foreground = Value, Margin = new Thickness(11, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis, FontFamily = DisplayFont,
        };
        sp.Children.Add(name);
        return sp;
    }

    public static FrameworkElement Header(string title, Brush accent)
    {
        var h = Header(title, accent, out var name);
        name.Visibility = Visibility.Collapsed;
        return h;
    }

    /// <summary>Étiquette « ▌CPU » de la mise en page horizontale.</summary>
    public static FrameworkElement Tag(string text, Brush accent)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        sp.Children.Add(new Border { Width = 3, Height = 12, Background = accent, Margin = new Thickness(0, 0, 6, 0) });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Label, FontFamily = TextFont, VerticalAlignment = VerticalAlignment.Center });
        return sp;
    }

    public static TextBlock Text(string text, double size, Brush? fg = null, FontFamily? font = null, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, Foreground = fg ?? Value, FontFamily = font ?? TextFont,
        FontWeight = weight ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    public static T Add<T>(Panel p, T m) where T : IMetric { p.Children.Add(m.Element); return m; }

    public static FrameworkElement MakeBar(Brush accent, out ScaleTransform scale, double width, double height = 3)
    {
        scale = new ScaleTransform(0, 1);
        var track = new Border { Height = height, Background = Track, CornerRadius = new CornerRadius(height / 2) };
        var fill = new Border
        {
            Height = height, Background = accent, CornerRadius = new CornerRadius(height / 2),
            RenderTransform = scale, RenderTransformOrigin = new Point(0, 0.5),
        };
        var host = new Grid { Margin = new Thickness(0, 4, 0, 2), Width = width };
        host.Children.Add(track);
        host.Children.Add(fill);
        return host;
    }
}

internal interface IMetric
{
    FrameworkElement Element { get; }
    void Set(string? text, float? fraction = null, Brush? brush = null);
}

/// <summary>Ligne « libellé … valeur » avec barre optionnelle (mise en page verticale).</summary>
internal sealed class MetricRow : IMetric
{
    public FrameworkElement Element { get; }
    private readonly TextBlock _label;
    private readonly TextBlock _value;
    private readonly ScaleTransform? _bar;

    public MetricRow(string label, Brush? accent = null, bool bar = false)
    {
        var grid = new Grid { Margin = new Thickness(11, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _label = new TextBlock { Text = label, FontSize = 12.5, Foreground = W.Label, FontFamily = W.TextFont, TextTrimming = TextTrimming.CharacterEllipsis };
        _value = new TextBlock { Text = "—", FontSize = 12.5, Foreground = W.Value, FontFamily = W.TextFont, Margin = new Thickness(8, 0, 0, 0) };
        Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
        Grid.SetColumn(_value, 1);
        grid.Children.Add(_label);
        grid.Children.Add(_value);

        if (bar && accent != null)
        {
            var host = W.MakeBar(accent, out _bar, double.NaN);
            Grid.SetRow(host, 1);
            Grid.SetColumnSpan(host, 2);
            grid.Children.Add(host);
        }
        Element = grid;
    }

    public string Label { set => _label.Text = value; }

    public void Set(string? text, float? fraction = null, Brush? brush = null)
    {
        _value.Text = text ?? "—";
        _value.Foreground = text == null ? W.Dim : brush ?? W.Value;
        if (_bar != null) _bar.ScaleX = Math.Clamp(fraction ?? 0, 0, 1);
    }
}

/// <summary>Valeur compacte avec mini-barre dessous (mise en page horizontale).</summary>
internal sealed class MetricChip : IMetric
{
    public FrameworkElement Element { get; }
    private readonly TextBlock _value;
    private readonly ScaleTransform? _bar;

    public MetricChip(Brush? accent = null, bool bar = false, string? prefix = null, Brush? prefixBrush = null)
    {
        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        if (prefix != null)
            line.Children.Add(new TextBlock { Text = prefix, FontSize = 13, Foreground = prefixBrush ?? W.Label, FontFamily = W.TextFont, Margin = new Thickness(0, 0, 4, 0) });
        _value = new TextBlock { Text = "—", FontSize = 13, Foreground = W.Value, FontFamily = W.TextFont };
        Typography.SetNumeralAlignment(_value, FontNumeralAlignment.Tabular);
        line.Children.Add(_value);
        sp.Children.Add(line);
        if (bar && accent != null) sp.Children.Add(W.MakeBar(accent, out _bar, 52));
        Element = sp;
    }

    public void Set(string? text, float? fraction = null, Brush? brush = null)
    {
        _value.Text = text ?? "—";
        _value.Foreground = text == null ? W.Dim : brush ?? W.Value;
        if (_bar != null) _bar.ScaleX = Math.Clamp(fraction ?? 0, 0, 1);
    }
}

/// <summary>
/// Mini-graphe des 60 dernières mesures, une ou plusieurs séries.
/// Échelle fixe (0–100 %) ou automatique (débits).
/// </summary>
internal sealed class Sparkline : Border
{
    private const int Capacity = 60;
    private readonly Queue<double>[] _values;
    private readonly Polyline[] _lines;
    private readonly Polygon[] _areas;
    private readonly double? _fixedMax;

    public Sparkline(double? fixedMax, params Color[] series)
    {
        _fixedMax = fixedMax;
        Height = 34;
        Margin = new Thickness(11, 2, 0, 8);
        Background = W.Panel;
        CornerRadius = new CornerRadius(3);
        ClipToBounds = true;

        var canvas = new Canvas();
        _values = series.Select(_ => new Queue<double>()).ToArray();
        _areas = series.Select(c => new Polygon { Fill = W.Solid(Color.FromArgb(series.Length > 1 ? (byte)0x20 : (byte)0x38, c.R, c.G, c.B)) }).ToArray();
        _lines = series.Select(c => new Polyline { Stroke = W.Solid(c), StrokeThickness = 1.25, StrokeLineJoin = PenLineJoin.Round }).ToArray();
        foreach (var a in _areas) canvas.Children.Add(a);
        foreach (var l in _lines) canvas.Children.Add(l);
        Child = canvas;
        SizeChanged += (_, _) => Redraw();
    }

    /// <summary>Graphe de charge en % (une série).</summary>
    public Sparkline(Color accent) : this(100, accent) { }

    public void Push(params double?[] v)
    {
        for (int i = 0; i < _values.Length; i++)
        {
            _values[i].Enqueue(i < v.Length ? v[i] ?? 0 : 0);
            while (_values[i].Count > Capacity) _values[i].Dequeue();
        }
        Redraw();
    }

    private void Redraw()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _values[0].Count == 0) return;
        double max = _fixedMax ?? Math.Max(1, _values.SelectMany(q => q).DefaultIfEmpty(0).Max() * 1.15);
        double step = w / (Capacity - 1);
        for (int s = 0; s < _values.Length; s++)
        {
            var q = _values[s];
            double x0 = w - step * (q.Count - 1);
            var pts = new PointCollection(q.Count);
            int i = 0;
            foreach (var v in q)
                pts.Add(new Point(x0 + step * i++, h - 2 - Math.Clamp(v, 0, max) / max * (h - 4)));
            _lines[s].Points = pts;
            _areas[s].Points = new PointCollection(pts) { new Point(w, h), new Point(x0, h) };
        }
    }
}

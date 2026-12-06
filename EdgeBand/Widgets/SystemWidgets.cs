using System.Windows;
using System.Windows.Controls;

namespace EdgeBand;

/// <summary>Processeur : charge (avec graphe), température, fréquence, puissance.</summary>
public sealed class CpuWidget : Widget
{
    private readonly TextBlock? _name;
    private readonly Sparkline? _spark;
    private readonly IMetric _load, _temp, _clock;
    private readonly IMetric? _power;

    public CpuWidget(WidgetContext ctx) : base(ctx)
    {
        var accent = W.Solid(W.CpuAccent);
        var p = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Child = p;
        if (Vertical)
        {
            p.Children.Add(W.Header("PROCESSEUR", accent, out _name));
            p.Children.Add(_spark = new Sparkline(W.CpuAccent));
            _load = W.Add(p, new MetricRow("Charge", accent, bar: true));
            _temp = W.Add(p, new MetricRow("Température"));
            _clock = W.Add(p, new MetricRow("Fréquence"));
            _power = W.Add(p, new MetricRow("Puissance"));
        }
        else
        {
            p.Children.Add(W.Tag("CPU", accent));
            _load = W.Add(p, new MetricChip(accent, bar: true));
            _clock = W.Add(p, new MetricChip());
            _temp = W.Add(p, new MetricChip());
        }
    }

    protected override void OnStart() => Listen(Hubs.Sensors, s =>
    {
        if (_name != null) _name.Text = s.CpuName;
        _spark?.Push(s.CpuLoad);
        _load.Set(W.Pct(s.CpuLoad), s.CpuLoad / 100);
        _temp.Set(W.Temp(s.CpuTemp, Vertical ? "n/d (admin)" : null), null, W.TempBrush(s.CpuTemp));
        _clock.Set(s.CpuClockMHz is float c ? (c / 1000).ToString("0.00", W.Fr) + " GHz" : null);
        _power?.Set(W.Watts(s.CpuPower));
    });
}

/// <summary>Carte graphique : charge (avec graphe), températures, VRAM, fréquence, puissance, ventilateur.</summary>
public sealed class GpuWidget : Widget
{
    private readonly TextBlock? _name;
    private readonly Sparkline? _spark;
    private readonly IMetric _load, _temp, _vram, _power;
    private readonly IMetric? _hot, _clock, _fan;

    public GpuWidget(WidgetContext ctx) : base(ctx)
    {
        var accent = W.Solid(W.GpuAccent);
        var p = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Child = p;
        if (Vertical)
        {
            p.Children.Add(W.Header("CARTE GRAPHIQUE", accent, out _name));
            p.Children.Add(_spark = new Sparkline(W.GpuAccent));
            _load = W.Add(p, new MetricRow("Charge", accent, bar: true));
            _temp = W.Add(p, new MetricRow("Température"));
            _hot = W.Add(p, new MetricRow("Point chaud"));
            _vram = W.Add(p, new MetricRow("VRAM", accent, bar: true));
            _clock = W.Add(p, new MetricRow("Fréquence"));
            _power = W.Add(p, new MetricRow("Puissance"));
            _fan = W.Add(p, new MetricRow("Ventilateur"));
        }
        else
        {
            p.Children.Add(W.Tag("GPU", accent));
            _load = W.Add(p, new MetricChip(accent, bar: true));
            _temp = W.Add(p, new MetricChip());
            _vram = W.Add(p, new MetricChip(accent, bar: true));
            _power = W.Add(p, new MetricChip());
        }
    }

    protected override void OnStart() => Listen(Hubs.Sensors, s =>
    {
        if (_name != null) _name.Text = s.GpuName;
        _spark?.Push(s.GpuLoad);
        _load.Set(W.Pct(s.GpuLoad), s.GpuLoad / 100);
        _temp.Set(W.Temp(s.GpuTemp), null, W.TempBrush(s.GpuTemp));
        _hot?.Set(W.Temp(s.GpuHotSpot), null, W.TempBrush(s.GpuHotSpot, warm: 85, hot: 100));
        if (s.VramUsedMB is float vu && s.VramTotalMB is float vt && vt > 0)
            _vram.Set($"{(vu / 1024).ToString("0.0", W.Fr)} / {(vt / 1024).ToString("0", W.Fr)} Go", vu / vt);
        else
            _vram.Set(s.VramUsedMB is float v2 ? (v2 / 1024).ToString("0.0", W.Fr) + " Go" : null);
        _clock?.Set(s.GpuClockMHz is float g ? g.ToString("0", W.Fr) + " MHz" : null);
        _power.Set(W.Watts(s.GpuPower));
        _fan?.Set(s.GpuFanRpm is float f ? f.ToString("0", W.Fr) + " tr/min" : null);
    });
}

/// <summary>Mémoire vive utilisée.</summary>
public sealed class RamWidget : Widget
{
    private readonly IMetric _ram;

    public RamWidget(WidgetContext ctx) : base(ctx)
    {
        var accent = W.Solid(W.RamAccent);
        var p = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Child = p;
        if (Vertical)
        {
            p.Children.Add(W.Header("MÉMOIRE", accent));
            _ram = W.Add(p, new MetricRow("Utilisée", accent, bar: true));
        }
        else
        {
            p.Children.Add(W.Tag("RAM", accent));
            _ram = W.Add(p, new MetricChip(accent, bar: true));
        }
    }

    protected override void OnStart() => Listen(Hubs.Sensors, s =>
    {
        if (s.RamUsedGB is double ru && s.RamTotalGB is double rt && rt > 0)
            _ram.Set($"{ru.ToString("0.0", W.Fr)} / {rt.ToString("0", W.Fr)} Go", (float)(ru / rt));
        else
            _ram.Set(null);
    });
}

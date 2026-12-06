using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using static EdgeBand.Native;

namespace EdgeBand;

public sealed class DiskSnapshot
{
    public readonly List<DriveSnap> Drives = new();
    public double? ReadBps, WriteBps;
}

public readonly record struct DriveSnap(string Letter, string Label, long Free, long Total);

/// <summary>Lecteurs fixes (espace libre) et activité disque totale (compteurs de performance Windows).</summary>
public sealed class DiskSource : IDataSource<DiskSnapshot>
{
    private IntPtr _query, _read, _write;
    private int _age = 1000;        // grand : lecture dès la première mesure
    private List<DriveSnap> _drives = new();

    public void Open()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) == 0
                && PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec", IntPtr.Zero, out _read) == 0
                && PdhAddEnglishCounter(_query, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec", IntPtr.Zero, out _write) == 0)
                PdhCollectQueryData(_query);
            else
                Close();
        }
        catch (Exception ex) { Log.Write("Compteurs disque indisponibles : " + ex.Message); Close(); }
    }

    public DiskSnapshot? Read()
    {
        var s = new DiskSnapshot();
        if (_query != IntPtr.Zero && PdhCollectQueryData(_query) == 0)
        {
            if (PdhGetFormattedCounterValue(_read, PDH_FMT_DOUBLE, out _, out var r) == 0) s.ReadBps = r.doubleValue;
            if (PdhGetFormattedCounterValue(_write, PDH_FMT_DOUBLE, out _, out var w) == 0) s.WriteBps = w.doubleValue;
        }

        // Espace libre : il bouge lentement, relu toutes les ~15 s.
        if (++_age >= 15)
        {
            _age = 0;
            var list = new List<DriveSnap>();
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType != DriveType.Fixed || !d.IsReady || d.TotalSize <= 0) continue;
                    list.Add(new DriveSnap(d.Name.TrimEnd('\\'), d.VolumeLabel, d.AvailableFreeSpace, d.TotalSize));
                }
                catch { }
            }
            _drives = list;
        }
        s.Drives.AddRange(_drives);
        return s;
    }

    private void Close()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = _read = _write = IntPtr.Zero;
    }

    public void Dispose() => Close();
}

/// <summary>Disques : une barre d'occupation par lecteur, plus le débit lecture / écriture.</summary>
public sealed class DiskWidget : Widget
{
    private readonly StackPanel _drivesPanel;
    private readonly Sparkline? _spark;
    private readonly IMetric _read, _write;
    private readonly Dictionary<string, IMetric> _driveRows = new();
    private readonly System.Windows.Media.Brush _accent = W.Solid(W.DiskAccent);

    public DiskWidget(WidgetContext ctx) : base(ctx)
    {
        var p = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Child = p;
        _drivesPanel = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal };
        if (Vertical)
        {
            p.Children.Add(W.Header("DISQUES", _accent));
            p.Children.Add(_spark = new Sparkline(null, W.DiskAccent, W.NetUpAccent));
            _read = W.Add(p, new MetricRow("Lecture"));
            _write = W.Add(p, new MetricRow("Écriture"));
            _drivesPanel.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(_drivesPanel);
        }
        else
        {
            p.Children.Add(W.Tag("DISQUES", _accent));
            _read = W.Add(p, new MetricChip(prefix: "L", prefixBrush: _accent));
            _write = W.Add(p, new MetricChip(prefix: "É", prefixBrush: W.Solid(W.NetUpAccent)));
            p.Children.Add(_drivesPanel);
        }
    }

    protected override void OnStart() => Listen(Hubs.Disks, s =>
    {
        _spark?.Push(s.ReadBps, s.WriteBps);
        _read.Set(s.ReadBps is double r ? W.Rate(r) : null);
        _write.Set(s.WriteBps is double w ? W.Rate(w) : null);

        // Lecteurs ajoutés / retirés : on reconstruit la liste.
        if (!s.Drives.Select(d => d.Letter).SequenceEqual(_driveRows.Keys))
        {
            _drivesPanel.Children.Clear();
            _driveRows.Clear();
            foreach (var d in s.Drives)
            {
                IMetric m = Vertical
                    ? new MetricRow(string.IsNullOrWhiteSpace(d.Label) ? d.Letter : $"{d.Letter} {d.Label}", _accent, bar: true)
                    : new MetricChip(_accent, bar: true, prefix: d.Letter);
                _driveRows[d.Letter] = m;
                _drivesPanel.Children.Add(m.Element);
            }
        }
        foreach (var d in s.Drives)
        {
            float used = (float)(d.Total - d.Free) / d.Total;
            string text = Vertical ? $"{W.Size(d.Free)} libres" : W.Size(d.Free);
            _driveRows[d.Letter].Set(text, used, used >= 0.95f ? W.Hot : used >= 0.85f ? W.Warm : null);
        }
    });
}

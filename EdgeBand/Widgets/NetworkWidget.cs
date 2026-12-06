using System;
using System.Diagnostics;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;

namespace EdgeBand;

public sealed class NetSnapshot
{
    public double DownBps, UpBps;
    public string? Adapter;
    public string? Ip;
    public bool Connected;
}

/// <summary>Débit total des cartes réseau actives (hors boucle locale et tunnels).</summary>
public sealed class NetworkSource : IDataSource<NetSnapshot>
{
    private long _rx, _tx;
    private readonly Stopwatch _clock = new();
    private bool _primed;
    private int _infoAge = 1000;    // grand : lecture dès la première mesure
    private string? _adapter, _ip;

    public void Open() { }

    public NetSnapshot? Read()
    {
        var nics = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .ToList();

        long rx = 0, tx = 0;
        foreach (var n in nics)
        {
            try { var st = n.GetIPStatistics(); rx += st.BytesReceived; tx += st.BytesSent; }
            catch { }
        }

        var snap = new NetSnapshot { Connected = nics.Count > 0 };
        double dt = _clock.Elapsed.TotalSeconds;
        if (_primed && dt > 0)
        {
            snap.DownBps = Math.Max(0, (rx - _rx) / dt);
            snap.UpBps = Math.Max(0, (tx - _tx) / dt);
        }
        _rx = rx; _tx = tx; _primed = true;
        _clock.Restart();

        // Carte principale et adresse : relues toutes les ~10 s seulement.
        if (++_infoAge >= 10)
        {
            _infoAge = 0;
            var main = nics
                .Select(n => (n, p: SafeProps(n)))
                .Where(x => x.p != null && x.p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
                .OrderBy(x => x.n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 0 : 1)
                .FirstOrDefault();
            _adapter = main.n == null ? null
                     : main.n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : "Ethernet";
            _ip = main.p?.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
        }
        snap.Adapter = _adapter;
        snap.Ip = _ip;
        return snap;
    }

    private static IPInterfaceProperties? SafeProps(NetworkInterface n)
    {
        try { return n.GetIPProperties(); } catch { return null; }
    }

    public void Dispose() { }
}

/// <summary>Réseau : débit descendant / montant avec graphe, connexion et adresse IP locale.</summary>
public sealed class NetworkWidget : Widget
{
    private readonly TextBlock? _name;
    private readonly Sparkline? _spark;
    private readonly IMetric _down, _up;
    private readonly IMetric? _ip;

    public NetworkWidget(WidgetContext ctx) : base(ctx)
    {
        var accent = W.Solid(W.NetAccent);
        var upAccent = W.Solid(W.NetUpAccent);
        var p = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        Child = p;
        if (Vertical)
        {
            p.Children.Add(W.Header("RÉSEAU", accent, out _name));
            p.Children.Add(_spark = new Sparkline(null, W.NetAccent, W.NetUpAccent));
            _down = W.Add(p, new MetricRow("↓ Réception"));
            _up = W.Add(p, new MetricRow("↑ Envoi"));
            _ip = W.Add(p, new MetricRow("Adresse IP"));
        }
        else
        {
            p.Children.Add(W.Tag("NET", accent));
            _down = W.Add(p, new MetricChip(prefix: "↓", prefixBrush: accent));
            _up = W.Add(p, new MetricChip(prefix: "↑", prefixBrush: upAccent));
        }
    }

    protected override void OnStart() => Listen(Hubs.Network, s =>
    {
        if (_name != null) _name.Text = s.Connected ? s.Adapter ?? "Connecté" : "Déconnecté";
        _spark?.Push(s.DownBps, s.UpBps);
        _down.Set(s.Connected ? W.Rate(s.DownBps) : null);
        _up.Set(s.Connected ? W.Rate(s.UpBps) : null);
        _ip?.Set(s.Ip);
    });
}

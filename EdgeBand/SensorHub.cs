using System;
using System.Collections.Generic;
using System.Threading;

namespace EdgeBand;

/// <summary>Source de mesures lue périodiquement par un <see cref="DataHub{T}"/>.</summary>
public interface IDataSource<out T> : IDisposable where T : class
{
    void Open();
    T? Read();
}

/// <summary>
/// Lecture périodique partagée entre tous les widgets abonnés à une même source.
/// La source n'est ouverte que tant qu'au moins un abonné existe, et refermée ensuite.
/// </summary>
public sealed class DataHub<T> where T : class
{
    private readonly object _sync = new();
    private readonly List<Action<T>> _subscribers = new();
    private readonly Func<IDataSource<T>> _factory;
    private readonly string _name;
    private IDataSource<T>? _source;
    private Timer? _timer;
    private T? _last;

    public DataHub(string name, Func<IDataSource<T>> factory, int intervalMs)
    {
        _name = name;
        _factory = factory;
        IntervalMs = intervalMs;
    }

    public int IntervalMs { get; set; }

    public IDisposable Subscribe(Action<T> onData)
    {
        T? last;
        lock (_sync)
        {
            _subscribers.Add(onData);
            _timer ??= new Timer(Tick, null, 0, Timeout.Infinite);
            last = _last;
        }
        if (last != null) ThreadPool.QueueUserWorkItem(_ => Safe(onData, last));   // affichage immédiat
        return new Subscription(this, onData);
    }

    private void Unsubscribe(Action<T> onData)
    {
        lock (_sync)
        {
            _subscribers.Remove(onData);
            if (_subscribers.Count > 0) return;
            _timer?.Dispose();
            _timer = null;
            _source?.Dispose();
            _source = null;
            _last = null;
        }
    }

    private void Tick(object? _)
    {
        T? data = null;
        Action<T>[] subs;
        lock (_sync)
        {
            if (_timer == null) return;
            try
            {
                if (_source == null) { _source = _factory(); _source.Open(); }
                data = _source.Read();
                if (data != null) _last = data;
            }
            catch (Exception ex) { Log.Write($"{_name} : {ex.Message}"); }
            subs = _subscribers.ToArray();
        }

        if (data != null)
            foreach (var s in subs) Safe(s, data);

        lock (_sync)
        {
            try { _timer?.Change(IntervalMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    private void Safe(Action<T> a, T data)
    {
        try { a(data); } catch (Exception ex) { Log.Write($"{_name} (affichage) : {ex.Message}"); }
    }

    private sealed class Subscription : IDisposable
    {
        private readonly DataHub<T> _hub;
        private Action<T>? _action;
        public Subscription(DataHub<T> hub, Action<T> a) { _hub = hub; _action = a; }
        public void Dispose()
        {
            var a = Interlocked.Exchange(ref _action, null);
            if (a != null) _hub.Unsubscribe(a);
        }
    }
}

/// <summary>Les sources de données des widgets, partagées par toutes les bandes.</summary>
internal static class Hubs
{
    /// <summary>CPU / GPU / RAM (LibreHardwareMonitor ouvert seulement si un widget l'utilise).</summary>
    public static readonly DataHub<Snapshot> Sensors = new("Capteurs", () => new Sensors(), 1000);

    /// <summary>Débit réseau et adresse IP.</summary>
    public static readonly DataHub<NetSnapshot> Network = new("Réseau", () => new NetworkSource(), 1000);

    /// <summary>Espace libre et activité des disques.</summary>
    public static readonly DataHub<DiskSnapshot> Disks = new("Disques", () => new DiskSource(), 1000);

    /// <summary>Intervalle des mesures système (réglage RefreshMs).</summary>
    public static int IntervalMs
    {
        set { Sensors.IntervalMs = value; Network.IntervalMs = value; Disks.IntervalMs = value; }
    }
}

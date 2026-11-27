using System;
using System.Collections.Generic;
using System.Threading;

namespace EdgeBand;

/// <summary>
/// Lecture des capteurs partagée entre toutes les bandes qui affichent le tableau de bord.
/// Les capteurs ne sont ouverts que tant qu'au moins un abonné existe.
/// </summary>
internal static class SensorHub
{
    private static readonly object Sync = new();
    private static readonly List<Action<Snapshot>> Subscribers = new();
    private static Sensors? _sensors;
    private static Timer? _timer;

    public static int IntervalMs { get; set; } = 1000;

    public static IDisposable Subscribe(Action<Snapshot> onSnapshot)
    {
        lock (Sync)
        {
            Subscribers.Add(onSnapshot);
            _timer ??= new Timer(Tick, null, 0, Timeout.Infinite);
        }
        return new Subscription(onSnapshot);
    }

    private static void Unsubscribe(Action<Snapshot> onSnapshot)
    {
        lock (Sync)
        {
            Subscribers.Remove(onSnapshot);
            if (Subscribers.Count > 0) return;
            _timer?.Dispose();
            _timer = null;
            _sensors?.Dispose();          // libère LibreHardwareMonitor
            _sensors = null;
        }
    }

    private static void Tick(object? _)
    {
        Snapshot? snap = null;
        Action<Snapshot>[] subs;
        lock (Sync)
        {
            if (_timer == null) return;
            try
            {
                if (_sensors == null) { _sensors = new Sensors(); _sensors.Open(); }
                snap = _sensors.Read();
            }
            catch (Exception ex) { Log.Write("Capteurs : " + ex.Message); }
            subs = Subscribers.ToArray();
        }

        if (snap != null)
            foreach (var s in subs)
                try { s(snap); } catch (Exception ex) { Log.Write("Tableau de bord : " + ex.Message); }

        lock (Sync)
        {
            try { _timer?.Change(IntervalMs, Timeout.Infinite); } catch (ObjectDisposedException) { }
        }
    }

    private sealed class Subscription : IDisposable
    {
        private Action<Snapshot>? _action;
        public Subscription(Action<Snapshot> a) => _action = a;
        public void Dispose()
        {
            var a = Interlocked.Exchange(ref _action, null);
            if (a != null) Unsubscribe(a);
        }
    }
}

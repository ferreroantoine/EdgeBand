using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using System.Windows.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Chef d'orchestre : calcule le placement des bandes, crée / retire les fenêtres, gère la
/// barrière souris, le recouvrement de la barre des tâches et les changements d'écran.
/// </summary>
public sealed class BandManager : IDisposable
{
    private readonly Config _cfg;
    private readonly Dispatcher _dispatcher;
    private readonly Dictionary<Edge, BandWindow> _bands = new();
    private readonly MouseBarrier _barrier = new();
    private readonly DispatcherTimer _relayoutTimer;
    private readonly DispatcherTimer _zOrderTimer;

    private volatile BandWindow[] _snapshot = Array.Empty<BandWindow>();
    private HwndSource? _messageWindow;
    private uint _callbackMsg, _taskbarCreatedMsg;
    private IntPtr _winEventHook;
    private WinEventProc? _winEventProc;
    private bool _fullscreen;
    private bool _closing;

    public Config Config => _cfg;
    public MonitorInfo? CurrentMonitor { get; private set; }
    public IReadOnlyList<TaskbarInfo> CurrentTaskbars { get; private set; } = Array.Empty<TaskbarInfo>();
    public IReadOnlyList<BandPlan> CurrentPlans { get; private set; } = Array.Empty<BandPlan>();

    /// <summary>Déclenché après chaque nouveau placement (pour rafraîchir l'interface).</summary>
    public event Action? Changed;

    public BandManager(Config cfg, Dispatcher dispatcher)
    {
        _cfg = cfg;
        _dispatcher = dispatcher;
        _relayoutTimer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
        _relayoutTimer.Tick += (_, _) => { _relayoutTimer.Stop(); Relayout(); };
        _zOrderTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(300) };
        _zOrderTimer.Tick += (_, _) => KeepAboveTaskbar();
    }

    public void Start()
    {
        _callbackMsg = RegisterWindowMessage("EdgeBand.AppBarCallback");
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

        // Fenêtre cachée de premier niveau : reçoit WM_DISPLAYCHANGE et TaskbarCreated même sans bande.
        var p = new HwndSourceParameters("EdgeBand.Controller")
        {
            WindowStyle = unchecked((int)0x80000000),          // WS_POPUP, invisible
            ExtendedWindowStyle = (int)WS_EX_TOOLWINDOW,
            Width = 0, Height = 0, PositionX = -32000, PositionY = -32000,
        };
        _messageWindow = new HwndSource(p);
        _messageWindow.AddHook(ControllerProc);

        _barrier.Start();

        // Quand une autre fenêtre passe au premier plan (dont la barre des tâches), on revérifie l'ordre Z.
        _winEventProc = (_, _, _, _, _, _, _) => KeepAboveTaskbar();
        _winEventHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
            _winEventProc, 0, 0, WINEVENT_OUTOFCONTEXT);

        Relayout();
    }

    // ---------- Placement ----------

    public void ScheduleRelayout()
    {
        if (_closing) return;
        _relayoutTimer.Stop();
        _relayoutTimer.Start();
    }

    public void Relayout()
    {
        if (_closing) return;

        var mon = Monitors.Resolve(_cfg.Monitor);
        if (mon == null)
            Log.Write($"Écran « {_cfg.Monitor} » introuvable : bandes retirées en attendant son retour.");

        if (CurrentMonitor != null && mon != null && CurrentMonitor.DeviceName != mon.DeviceName)
            foreach (var b in _bands.Values) b.Unregister();     // nouvel écran : réservations à refaire
        CurrentMonitor = mon;

        var taskbars = mon != null ? Taskbars.On(mon) : new List<TaskbarInfo>();
        var plans = mon != null ? Layout.Compute(_cfg, mon, taskbars) : new List<BandPlan>();
        CurrentTaskbars = taskbars;

        // Bandes devenues inutiles
        foreach (var edge in _bands.Keys.Where(e => plans.All(p => p.Edge != e)).ToList())
        {
            _bands[edge].Shutdown();
            _bands.Remove(edge);
        }

        foreach (var plan in plans)
        {
            if (!_bands.TryGetValue(plan.Edge, out var band))
            {
                band = new BandWindow(this, plan.Edge, _callbackMsg);
                band.Show();
                _bands[plan.Edge] = band;
            }
            band.Reserve(mon!, plan.Reserve);
            band.Place(plan.Window, topmost: !_fullscreen);
            band.SetWidgets(plan.Widgets, WidgetSettingsKey());
        }

        CurrentPlans = plans;
        _snapshot = _bands.Values.ToArray();
        Cleanup.SaveState(_snapshot.Select(b => b.Hwnd));
        UpdateBarrier();

        bool cover = plans.Any(p => p.CoversTaskbar);
        if (cover && !_zOrderTimer.IsEnabled) _zOrderTimer.Start();
        if (!cover && _zOrderTimer.IsEnabled) _zOrderTimer.Stop();
        KeepAboveTaskbar();

        if (mon != null)
            Log.Write($"Placement sur {mon.DeviceName} « {mon.FriendlyName} » ({mon.ScalePercent} %) : " +
                      (plans.Count == 0 ? "aucune bande" : string.Join(", ", plans.Select(p => $"{p.Edge} {p.Window} réserve {p.Reserve}"))));
        Changed?.Invoke();
    }

    public void SetFullscreen(bool fullscreen)
    {
        if (_fullscreen == fullscreen) return;
        _fullscreen = fullscreen;
        foreach (var plan in CurrentPlans)
            if (_bands.TryGetValue(plan.Edge, out var b)) b.Place(plan.Window, topmost: !fullscreen);
        UpdateBarrier();       // jeux / vidéos plein écran : la souris doit pouvoir aller partout
    }

    private void UpdateBarrier()
    {
        var zones = CurrentPlans.Select(p => new BarrierBand(p.Edge, p.Window)).ToArray();
        _barrier.Update(zones, _cfg.BlockMouse && !_fullscreen && zones.Length > 0);
    }

    /// <summary>
    /// Recouvrement : si la barre des tâches est repassée devant une bande, on remet la bande
    /// juste au-dessus d'elle (et pas au-dessus de tout : le menu Démarrer reste devant).
    /// </summary>
    private void KeepAboveTaskbar()
    {
        if (_closing || _fullscreen || !_cfg.CoverTaskbar) return;
        foreach (var plan in CurrentPlans.Where(p => p.CoversTaskbar))
        {
            if (!_bands.TryGetValue(plan.Edge, out var band) || band.Hwnd == IntPtr.Zero) continue;
            foreach (var tb in CurrentTaskbars)
            {
                if (!Intersects(tb.Rect, plan.Window) || !IsAbove(tb.Hwnd, band.Hwnd)) continue;
                IntPtr above = GetWindow(tb.Hwnd, GW_HWNDPREV);
                SetWindowPos(band.Hwnd, above == IntPtr.Zero ? HWND_TOPMOST : above, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            }
        }
    }

    /// <summary>true si <paramref name="a"/> est devant <paramref name="b"/> dans l'ordre Z.</summary>
    private static bool IsAbove(IntPtr a, IntPtr b)
    {
        IntPtr h = b;
        for (int i = 0; i < 2000 && h != IntPtr.Zero; i++)
        {
            h = GetWindow(h, GW_HWNDPREV);
            if (h == a) return true;
        }
        return false;
    }

    private IntPtr ControllerProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg)
        {
            Log.Write("Explorer redémarré : réenregistrement des bandes.");
            foreach (var b in _bands.Values) b.ForgetRegistration();
            ScheduleRelayout();
        }
        else if (msg == WM_DISPLAYCHANGE)
        {
            ScheduleRelayout();     // résolution, branchement / débranchement d'écran
        }
        return IntPtr.Zero;
    }

    // ---------- Réglages (appelés par l'interface) ----------

    public int MaxSize(Edge e) => CurrentMonitor != null ? Layout.MaxSize(CurrentMonitor, e)
                                : (e.IsVertical() ? 1280 : 720);

    public void SetEnabled(bool on) { _cfg.Enabled = on; Commit(); }
    public void SetEdgeEnabled(Edge e, bool on) { _cfg.Bands[e].Enabled = on; Commit(); }
    public void SetSize(Edge e, int size)
    {
        size = Math.Clamp(size, Config.MinSize, MaxSize(e));
        if (_cfg.Bands[e].Size == size) return;
        _cfg.Bands[e].Size = size;
        Commit();
    }
    public void SetWidgets(Edge e, IEnumerable<string> ids)
    {
        _cfg.Bands[e].Widgets = ids.Where(WidgetCatalog.Exists).Distinct().ToList();
        Commit();
    }

    public void SetClockSeconds(bool on) { _cfg.WidgetSettings.ClockSeconds = on; Commit(); }

    /// <summary>Nouvelle ville météo : ses coordonnées seront recherchées au prochain affichage.</summary>
    public void SetWeatherCity(string city)
    {
        var ws = _cfg.WidgetSettings;
        city = (city ?? "").Trim();
        if (city == ws.WeatherCity && ws.WeatherLatitude != null) return;
        ws.WeatherCity = city;
        ws.WeatherLatitude = ws.WeatherLongitude = null;
        ws.WeatherPlace = null;
        Commit();
    }

    // ---------- Widgets ----------

    /// <summary>Change quand un réglage des widgets change : les widgets affichés sont alors recréés.</summary>
    private string WidgetSettingsKey()
    {
        var ws = _cfg.WidgetSettings;
        return $"{ws.ClockSeconds}|{ws.WeatherCity}";
    }

    public WidgetContext WidgetContext(bool vertical) => new()
    {
        Vertical = vertical,
        Settings = _cfg.WidgetSettings,
        // Peut venir d'un thread de lecture (météo) : enregistrement sur le thread UI.
        SaveSettings = () => _dispatcher.BeginInvoke(() => { _cfg.Save(); Changed?.Invoke(); }),
    };
    public void SetCoverTaskbar(bool on) { _cfg.CoverTaskbar = on; Commit(); }
    public void SetBlockMouse(bool on) { _cfg.BlockMouse = on; _cfg.Save(); UpdateBarrier(); Changed?.Invoke(); }

    public void SetMonitor(string spec)
    {
        _cfg.Monitor = spec;
        foreach (var b in _bands.Values) b.Unregister();
        CurrentMonitor = null;
        Commit();
    }

    public void ReloadConfig()
    {
        _cfg.CopyFrom(Config.Load(_cfg.FilePath));
        _cfg.Normalize();
        Relayout();
    }

    private void Commit()
    {
        _cfg.Save();
        Relayout();
    }

    // ---------- Fermeture ----------

    /// <summary>Retire toutes les réservations. Sûr depuis n'importe quel thread (gestionnaires de plantage).</summary>
    public void UnregisterAll()
    {
        foreach (var b in _snapshot) b.Unregister();
        _barrier.Update(Array.Empty<BarrierBand>(), false);
    }

    public void Dispose()
    {
        if (_closing) return;
        _closing = true;
        _relayoutTimer.Stop();
        _zOrderTimer.Stop();
        if (_winEventHook != IntPtr.Zero) UnhookWinEvent(_winEventHook);
        _barrier.Dispose();
        foreach (var b in _bands.Values) b.Shutdown();
        _bands.Clear();
        _snapshot = Array.Empty<BandWindow>();
        Cleanup.ClearState();
        _messageWindow?.Dispose();
        Log.Write("Bandes retirées, zone de travail restaurée.");
    }
}

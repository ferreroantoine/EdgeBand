using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeBand;

/// <summary>
/// Un widget affiché dans une bande. Deux mises en page : détaillée dans une bande verticale
/// (gauche / droite), compacte sur une ligne dans une bande horizontale (haut / bas).
/// Les données ne sont lues que pendant que le widget est démarré.
/// </summary>
public abstract class Widget : Border
{
    private readonly List<IDisposable> _subs = new();
    private bool _running;

    protected Widget(WidgetContext ctx)
    {
        Ctx = ctx;
        Vertical = ctx.Vertical;
    }

    protected WidgetContext Ctx { get; }
    protected bool Vertical { get; }

    public void Start()
    {
        if (_running) return;
        _running = true;
        OnStart();
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        foreach (var s in _subs) s.Dispose();
        _subs.Clear();
        OnStop();
    }

    protected abstract void OnStart();
    protected virtual void OnStop() { }

    /// <summary>S'abonne à une source partagée ; <paramref name="apply"/> est appelé sur le thread UI.</summary>
    protected void Listen<T>(DataHub<T> hub, Action<T> apply) where T : class =>
        _subs.Add(hub.Subscribe(d => Dispatcher.BeginInvoke(() => { if (_running) apply(d); })));

    /// <summary>Minuterie sur le thread UI, arrêtée avec le widget.</summary>
    protected DispatcherTimer Every(TimeSpan interval, Action tick)
    {
        var t = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = interval };
        t.Tick += (_, _) => { if (_running) tick(); };
        t.Start();
        _subs.Add(new Disposer(t.Stop));
        return t;
    }

    protected void OnStopDo(Action a) => _subs.Add(new Disposer(a));

    protected sealed class Disposer : IDisposable
    {
        private Action? _a;
        public Disposer(Action a) => _a = a;
        public void Dispose() { var a = _a; _a = null; a?.Invoke(); }
    }
}

/// <summary>Ce qu'un widget sait de l'endroit où il est affiché.</summary>
public sealed class WidgetContext
{
    public required bool Vertical { get; init; }
    public required WidgetSettings Settings { get; init; }
    /// <summary>Enregistre des réglages modifiés par un widget (ex. coordonnées de la ville météo).</summary>
    public required Action SaveSettings { get; init; }
}

/// <summary>Un type de widget proposé dans les Paramètres.</summary>
public sealed record WidgetInfo(string Id, string Name, string Glyph, string Description, Func<WidgetContext, Widget> Create);

/// <summary>Tous les widgets disponibles, dans l'ordre du menu « Ajouter un widget ».</summary>
public static class WidgetCatalog
{
    public static readonly IReadOnlyList<WidgetInfo> All = new WidgetInfo[]
    {
        new("clock",   "Horloge",          "", "Heure et date",                                     c => new ClockWidget(c)),
        new("cpu",     "Processeur",       "", "Charge, température, fréquence, puissance",         c => new CpuWidget(c)),
        new("gpu",     "Carte graphique",  "", "Charge, températures, VRAM, ventilateur",           c => new GpuWidget(c)),
        new("ram",     "Mémoire",          "", "Mémoire vive utilisée",                             c => new RamWidget(c)),
        new("network", "Réseau",           "", "Débit montant / descendant, adresse IP",            c => new NetworkWidget(c)),
        new("disks",   "Disques",          "", "Espace libre et activité lecture / écriture",      c => new DiskWidget(c)),
        new("media",   "Lecture en cours", "", "Titre, artiste et progression (Spotify, navigateur…)", c => new MediaWidget(c)),
        new("weather", "Météo",            "", "Température et prévisions (Open-Meteo)",            c => new WeatherWidget(c)),
    };

    /// <summary>Ce qu'affichait l'ancien « tableau de bord ».</summary>
    public static readonly string[] LegacyDashboard = { "cpu", "gpu", "ram" };

    public static WidgetInfo? Find(string id) =>
        All.FirstOrDefault(w => w.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static bool Exists(string id) => Find(id) != null;
}

/// <summary>
/// Contenu d'une bande : sa liste de widgets, empilés (bande verticale) ou alignés (bande horizontale).
/// </summary>
public sealed class WidgetHost : Border
{
    private readonly bool _vertical;
    private readonly Func<WidgetContext> _context;
    private readonly List<Widget> _widgets = new();
    private string _key = "";
    private bool _running;

    public WidgetHost(bool vertical, Func<WidgetContext> context)
    {
        _vertical = vertical;
        _context = context;
        Background = Brushes.Black;
        ClipToBounds = true;
    }

    /// <summary>
    /// Affiche ces widgets. <paramref name="settingsKey"/> change quand un réglage des widgets change :
    /// ils sont alors recréés.
    /// </summary>
    public void SetWidgets(IReadOnlyList<string> ids, string settingsKey)
    {
        string key = string.Join(",", ids) + "|" + settingsKey;
        if (key == _key) return;
        _key = key;

        foreach (var w in _widgets) w.Stop();
        _widgets.Clear();
        Child = null;
        if (ids.Count == 0) return;

        var ctx = _context();
        foreach (var id in ids)
        {
            var info = WidgetCatalog.Find(id);
            if (info == null) continue;
            try { _widgets.Add(info.Create(ctx)); }
            catch (Exception ex) { Log.Write($"Widget « {id} » : {ex.Message}"); }
        }

        if (_vertical)
        {
            Padding = new Thickness(18, 22, 18, 22);
            var stack = new StackPanel();
            for (int i = 0; i < _widgets.Count; i++)
            {
                if (i > 0) stack.Children.Add(new Border { Height = 1, Background = W.Divider, Margin = new Thickness(0, 16, 0, 16) });
                stack.Children.Add(_widgets[i]);
            }
            Child = stack;
        }
        else
        {
            Padding = new Thickness(14, 4, 14, 4);
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < _widgets.Count; i++)
            {
                if (i > 0) line.Children.Add(new Border { Width = 1, Height = 18, Background = W.Divider, Margin = new Thickness(14, 0, 14, 0) });
                line.Children.Add(_widgets[i]);
            }
            // Conçu pour ~40 DIP de haut ; réduit proportionnellement si la bande est plus fine.
            Child = new Viewbox
            {
                Child = line,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }

        if (_running) foreach (var w in _widgets) w.Start();
    }

    public void Start()
    {
        _running = true;
        foreach (var w in _widgets) w.Start();
    }

    public void Stop()
    {
        _running = false;
        foreach (var w in _widgets) w.Stop();
    }
}

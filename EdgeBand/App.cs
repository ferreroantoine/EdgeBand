using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace EdgeBand;

public sealed class App : Application
{
    public const string QuitEventName = @"Local\EdgeBand.Quit";
    public const string ShowEventName = @"Local\EdgeBand.Show";

    private readonly Config _cfg;
    private readonly bool _background;
    private BandManager? _mgr;
    private TrayIcon? _tray;
    private SettingsWindow? _settings;
    private EventWaitHandle? _quitEvent;
    private EventWaitHandle? _showEvent;

    public App(Config cfg, bool background)
    {
        _cfg = cfg;
        _background = background;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une instance précédente tuée a pu laisser des réservations : on les retire.
        Cleanup.RemoveStale();
        Autostart.RefreshPathIfEnabled();
        SensorHub.IntervalMs = _cfg.RefreshMs;

        // Filets de sécurité : la zone de travail doit être restaurée quoi qu'il arrive.
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            Log.Write("Exception fatale : " + ex.ExceptionObject);
            _mgr?.UnregisterAll();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _mgr?.UnregisterAll();
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Write("Exception UI : " + ex.Exception);
            _mgr?.UnregisterAll();      // on laisse planter : la zone de travail est déjà restaurée
        };
        SessionEnding += (_, _) => _mgr?.UnregisterAll();

        _mgr = new BandManager(_cfg, Dispatcher);
        _mgr.Start();
        Cleanup.SpawnWatchdog();
        _tray = new TrayIcon(this, _mgr);

        // « EdgeBand --quit » : fermeture propre.
        _quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        ThreadPool.RegisterWaitForSingleObject(_quitEvent,
            (_, _) => Dispatcher.BeginInvoke(Quit), null, Timeout.Infinite, executeOnlyOnce: true);

        // Relance de l'exe (menu Démarrer…) : affiche la fenêtre Paramètres ; « --flyout » : le panneau rapide.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        ThreadPool.RegisterWaitForSingleObject(_showEvent,
            (_, _) => Dispatcher.BeginInvoke(OpenSettings), null, Timeout.Infinite, executeOnlyOnce: false);
        _flyoutEvent = new EventWaitHandle(false, EventResetMode.AutoReset, FlyoutEventName);
        ThreadPool.RegisterWaitForSingleObject(_flyoutEvent,
            (_, _) => Dispatcher.BeginInvoke(() => _tray?.ShowFlyoutNearTray()), null, Timeout.Infinite, executeOnlyOnce: false);

        if (!_background) OpenSettings();
    }

    public const string FlyoutEventName = @"Local\EdgeBand.Flyout";
    private EventWaitHandle? _flyoutEvent;

    public void OpenSettings()
    {
        if (_mgr == null) return;
        if (_settings == null)
        {
            _settings = new SettingsWindow(this, _mgr);
            _settings.Closed += (_, _) => _settings = null;
            _settings.Show();
        }
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }

    public void Quit()
    {
        _settings?.Close();
        _tray?.Dispose();
        _tray = null;
        _mgr?.Dispose();
        _cfg.Save();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mgr?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}

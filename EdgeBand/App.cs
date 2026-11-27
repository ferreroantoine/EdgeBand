using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace EdgeBand;

public sealed class App : Application
{
    private readonly Config _cfg;
    private BandWindow? _band;
    private TrayIcon? _tray;

    public App(Config cfg)
    {
        _cfg = cfg;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une instance précédente tuée a pu laisser une réservation : on la retire.
        Cleanup.RemoveStale();
        Autostart.RefreshPathIfEnabled();

        // Filets de sécurité : la zone de travail doit être restaurée quoi qu'il arrive.
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            Log.Write("Exception fatale : " + ex.ExceptionObject);
            _band?.Unregister();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => _band?.Unregister();
        DispatcherUnhandledException += OnDispatcherException;
        SessionEnding += (_, _) => _band?.Unregister();

        _band = new BandWindow(_cfg);
        _band.Show();
        Cleanup.SpawnWatchdog(_band.Hwnd);

        _tray = new TrayIcon(this, _cfg, _band);

        // « EdgeBand --quit » depuis une autre invite : fermeture propre.
        _quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        ThreadPool.RegisterWaitForSingleObject(_quitEvent,
            (_, _) => Dispatcher.BeginInvoke(Quit), null, Timeout.Infinite, executeOnlyOnce: true);

        // Relance de l'exe (menu Démarrer…) ou « --settings » : ouvre le panneau près de la zone de notification.
        _flyoutEvent = new EventWaitHandle(false, EventResetMode.AutoReset, FlyoutEventName);
        ThreadPool.RegisterWaitForSingleObject(_flyoutEvent,
            (_, _) => Dispatcher.BeginInvoke(() => _tray?.ShowFlyoutNearTray()), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public const string QuitEventName = @"Local\EdgeBand.Quit";
    public const string FlyoutEventName = @"Local\EdgeBand.Flyout";
    private EventWaitHandle? _quitEvent;
    private EventWaitHandle? _flyoutEvent;

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("Exception UI : " + e.Exception);
        _band?.Unregister();
        // On laisse planter (e.Handled = false) : la zone de travail est déjà restaurée.
    }

    public void Quit()
    {
        _tray?.Dispose();
        _tray = null;
        _band?.Shutdown();
        _cfg.Save();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _band?.Unregister();
        _tray?.Dispose();
        base.OnExit(e);
    }
}

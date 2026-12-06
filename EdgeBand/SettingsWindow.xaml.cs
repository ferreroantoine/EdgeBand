using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace EdgeBand;

/// <summary>Fenêtre principale « Paramètres » : une vraie fenêtre d'application (Mica, barre des tâches, Alt+Tab).</summary>
public partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly BandManager _m;
    private readonly List<EdgeEditor> _editors = new();
    private readonly ScreenPreview _preview;
    private readonly bool _light;
    private bool _loading;

    public SettingsWindow(App app, BandManager m)
    {
        _app = app; _m = m;
        InitializeComponent();

        _light = Theme.AppsAreLight;
        Theme.Apply(Resources, _light, Theme.SupportsBackdrop);
        Icon = Theme.AppIcon(32);
        AppIcon.Source = Theme.AppIcon(64);
        VersionText.Text = $"EdgeBand {Theme.Version}";
        ConfigPathText.Text = m.Config.FilePath;

        _preview = new ScreenPreview(m);
        PreviewHost.Child = _preview;
        foreach (var e in EdgeExt.All)
        {
            var ed = new EdgeEditor(this, m, e, compact: false);
            _editors.Add(ed);
            EdgesPanel.Children.Add(ed.Element);
        }

        EnabledSwitch.Click += (_, _) => _m.SetEnabled(EnabledSwitch.IsChecked == true);
        CoverSwitch.Click += (_, _) => _m.SetCoverTaskbar(CoverSwitch.IsChecked == true);
        MouseSwitch.Click += (_, _) => _m.SetBlockMouse(MouseSwitch.IsChecked == true);
        SecondsSwitch.Click += (_, _) => _m.SetClockSeconds(SecondsSwitch.IsChecked == true);
        CityBox.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) _m.SetWeatherCity(CityBox.Text); };
        CityBox.LostKeyboardFocus += (_, _) => _m.SetWeatherCity(CityBox.Text);
        StartupSwitch.Click += (_, _) =>
        {
            try { Autostart.Set(StartupSwitch.IsChecked == true); }
            catch (Exception ex) { Log.Write("Démarrage auto : " + ex.Message); }
            StartupSwitch.IsChecked = Autostart.IsEnabled;
        };
        OpenConfigButton.Click += (_, _) => TrayIcon.OpenConfigFile(_m.Config);
        ReloadButton.Click += (_, _) => _m.ReloadConfig();
        LogsButton.Click += (_, _) => Open(Log.FilePath);
        RepoLink.RequestNavigate += (_, e) => { Open(e.Uri.AbsoluteUri); e.Handled = true; };
        QuitButton.Click += (_, _) => _app.Quit();

        _m.Changed += OnChanged;
        Closed += (_, _) => { _m.Changed -= OnChanged; foreach (var ed in _editors) ed.FlushPending(); };
        SourceInitialized += OnSourceInitialized;
        Refresh();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (Theme.SupportsBackdrop)
        {
            var src = HwndSource.FromHwnd(hwnd);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
        if (!Theme.ApplyMica(hwnd, _light) && Theme.SupportsBackdrop)
            Theme.Apply(Resources, _light, translucent: false);    // pas de Mica : fond opaque
    }

    private void OnChanged() => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        if (_loading) return;
        _loading = true;
        var c = _m.Config;
        StatusText.Text = UiHelpers.Status(_m);
        EnabledSwitch.IsChecked = c.Enabled;
        EnabledLabel.Text = c.Enabled ? "Actif" : "En pause";
        CoverSwitch.IsChecked = c.CoverTaskbar;
        MouseSwitch.IsChecked = c.BlockMouse;
        var ws = c.WidgetSettings;
        SecondsSwitch.IsChecked = ws.ClockSeconds;
        if (!CityBox.IsKeyboardFocusWithin) CityBox.Text = ws.WeatherCity;
        WeatherStatus.Text = ws.WeatherCity.Length == 0
            ? "Tape une ville puis Entrée. Seul son nom, puis ses coordonnées, sont envoyés à Open-Meteo (gratuit, sans compte)."
            : ws.WeatherLatitude is double lat && ws.WeatherLongitude is double lon
                ? $"{ws.WeatherPlace ?? ws.WeatherCity} · {lat.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}, {lon.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}"
                : "Recherche de la ville au prochain affichage du widget Météo…";
        try { StartupSwitch.IsChecked = Autostart.IsEnabled; } catch { StartupSwitch.IsEnabled = false; }
        foreach (var ed in _editors) ed.Refresh();
        UiHelpers.BuildMonitorPills(MonitorPanel, this, _m, "settings-monitor");
        _preview.InvalidateVisual();
        _loading = false;
    }

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { Log.Write($"Ouverture de {target} : {ex.Message}"); }
    }
}

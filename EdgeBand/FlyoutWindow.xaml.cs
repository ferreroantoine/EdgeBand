using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Panneau rapide façon Windows 11 / Twinkle Tray : s'ouvre au-dessus de la zone de notification
/// d'un clic gauche sur l'icône, se ferme dès qu'il perd le focus.
/// </summary>
public partial class FlyoutWindow : Window
{
    private const int SliderMin = 40;

    private readonly App _app;
    private readonly Config _cfg;
    private readonly BandWindow _band;
    private readonly DispatcherTimer _applyTimer;
    private readonly bool _light;
    private bool _translucent;
    private bool _loading;
    private bool _closing;
    private IntPtr _hwnd;

    public FlyoutWindow(App app, Config cfg, BandWindow band)
    {
        _app = app; _cfg = cfg; _band = band;
        InitializeComponent();

        _light = Theme.SystemIsLight;            // comme les autres panneaux de la barre des tâches
        _translucent = Theme.SupportsBackdrop;
        Theme.Apply(Resources, _light, _translucent);

        _applyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        _applyTimer.Tick += (_, _) => { _applyTimer.Stop(); ApplyWidth((int)WidthSlider.Value); };

        AppIcon.Source = LoadAppIcon();
        VersionText.Text = "v" + Version;
        LoadState();
        Wire();

        SourceInitialized += OnSourceInitialized;
        Deactivated += (_, _) => CloseNow();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) CloseNow(); };
    }

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "1.0.0";
            int plus = v.IndexOf('+');
            return plus > 0 ? v[..plus] : v;
        }
    }

    // ---------- État ----------

    private void LoadState()
    {
        _loading = true;
        EnabledSwitch.IsChecked = _cfg.Enabled;
        MouseSwitch.IsChecked = _cfg.BlockMouse;
        DashboardSwitch.IsChecked = _cfg.ShowDashboard;
        try { StartupSwitch.IsChecked = Autostart.IsEnabled; } catch { StartupSwitch.IsEnabled = false; }

        UpdateSliderRange();
        WidthSlider.Value = Math.Clamp(_cfg.Width, WidthSlider.Minimum, WidthSlider.Maximum);
        WidthBox.Text = _cfg.Width.ToString();
        BuildMonitorPills();
        UpdateStatus();
        _loading = false;
    }

    private void UpdateSliderRange()
    {
        int max = Math.Max(SliderMin + 10, _band.MaxBandWidth / 10 * 10);
        WidthSlider.Minimum = SliderMin;
        WidthSlider.Maximum = max;
        MinLabel.Text = $"{SliderMin} px";
        MaxLabel.Text = $"{max} px";
    }

    private void BuildMonitorPills()
    {
        MonitorPanel.Children.Clear();
        var all = Monitors.GetAll();
        bool auto = _cfg.Monitor.Equals("auto", StringComparison.OrdinalIgnoreCase);

        var autoPill = Pill("Automatique", "Écran 2560×1440 (le plus grand s'il y en a plusieurs)", auto);
        autoPill.Checked += (_, _) => { if (!_loading) ChangeMonitor("auto"); };
        MonitorPanel.Children.Add(autoPill);

        foreach (var m in all)
        {
            string id = Monitors.StableId(m, all);
            string name = string.IsNullOrWhiteSpace(m.FriendlyName) ? m.DeviceName : m.FriendlyName;
            bool current = !auto && _band.CurrentMonitor?.DeviceName == m.DeviceName;
            var pill = Pill($"{m.Number} · {name}", m.Label, current);
            pill.Checked += (_, _) => { if (!_loading) ChangeMonitor(id); };
            MonitorPanel.Children.Add(pill);
        }
    }

    private RadioButton Pill(string text, string tip, bool isChecked) => new()
    {
        Content = text,
        ToolTip = tip,
        GroupName = "monitor",
        IsChecked = isChecked,
        Style = (Style)FindResource("Pill"),
    };

    private void UpdateStatus()
    {
        if (!_cfg.Enabled) { StatusText.Text = "En pause : zone de travail normale"; return; }
        var m = _band.CurrentMonitor;
        string where = m == null ? "écran introuvable"
                     : string.IsNullOrWhiteSpace(m.FriendlyName) ? m.DeviceName : m.FriendlyName;
        StatusText.Text = $"{_cfg.Width} px réservés · {where}";
    }

    // ---------- Actions ----------

    private void Wire()
    {
        EnabledSwitch.Click += (_, _) =>
        {
            _band.SetEnabled(EnabledSwitch.IsChecked == true);
            Save();
        };
        MouseSwitch.Click += (_, _) => { _band.SetBlockMouse(MouseSwitch.IsChecked == true); Save(); };
        DashboardSwitch.Click += (_, _) => { _band.SetDashboardVisible(DashboardSwitch.IsChecked == true); Save(); };
        StartupSwitch.Click += (_, _) =>
        {
            try { Autostart.Set(StartupSwitch.IsChecked == true); }
            catch (Exception ex) { Log.Write("Démarrage auto : " + ex.Message); StartupSwitch.IsChecked = Autostart.IsEnabled; }
        };

        WidthSlider.ValueChanged += (_, e) =>
        {
            if (_loading) return;
            WidthBox.Text = ((int)e.NewValue).ToString();
            _applyTimer.Stop();
            _applyTimer.Start();                 // application en direct, légèrement temporisée
        };

        WidthBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { CommitWidthBox(); e.Handled = true; }
        };
        WidthBox.PreviewKeyDown += (_, e) =>
        {
            // Flèches haut / bas : ±1 px (Maj : ±10) pour un réglage au pixel près.
            if (e.Key is not (Key.Up or Key.Down)) return;
            int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
            int cur = int.TryParse(WidthBox.Text, out int v) ? v : _cfg.Width;
            SetWidth(cur + (e.Key == Key.Up ? step : -step));
            WidthBox.SelectAll();
            e.Handled = true;
        };
        WidthBox.LostKeyboardFocus += (_, _) => CommitWidthBox();
        WidthBox.GotKeyboardFocus += (_, _) => WidthBox.SelectAll();

        ConfigButton.Click += (_, _) => { CloseNow(); TrayIcon.OpenConfigFile(_cfg); };
        QuitButton.Click += (_, _) => { CloseNow(); _app.Quit(); };
    }

    private void CommitWidthBox()
    {
        if (int.TryParse(WidthBox.Text.Trim(), out int v)) SetWidth(v);
        else WidthBox.Text = _cfg.Width.ToString();
    }

    private void SetWidth(int width)
    {
        width = Math.Clamp(width, Config.MinWidth, Math.Max(Config.MinWidth, _band.MaxBandWidth));
        _loading = true;
        WidthBox.Text = width.ToString();
        WidthSlider.Value = Math.Clamp(width, WidthSlider.Minimum, WidthSlider.Maximum);
        _loading = false;
        ApplyWidth(width);
    }

    private void ApplyWidth(int width)
    {
        if (width == _cfg.Width) return;
        _band.ApplyWidth(width);
        Save();
    }

    private void ChangeMonitor(string id)
    {
        _band.ApplyMonitor(id);
        _loading = true;
        UpdateSliderRange();
        WidthSlider.Value = Math.Clamp(_cfg.Width, WidthSlider.Minimum, WidthSlider.Maximum);
        _loading = false;
        Save();
    }

    private void Save()
    {
        _cfg.Save();
        UpdateStatus();
    }

    // ---------- Fenêtre ----------

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW;
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(ex));

        if (_translucent)
        {
            var src = HwndSource.FromHwnd(_hwnd);
            if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
        bool backdrop = Theme.ApplyWindowEffects(_hwnd, _light);
        if (_translucent && !backdrop)
        {
            _translucent = false;                 // pas d'acrylique : fond opaque
            Theme.Apply(Resources, _light, false);
        }
    }

    /// <summary>Affiche le panneau dans le coin de la zone de travail de l'écran qui contient anchor (pixels physiques).</summary>
    public void ShowNear(POINT anchor)
    {
        Root.Opacity = 0;
        Show();
        UpdateLayout();
        bool fromTop = Position(anchor);
        // Second passage : si l'écran a un autre DPI, WPF vient de redimensionner la fenêtre.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Position(anchor);
            Activate();
            WidthSlider.Focus();
            Animate(fromTop);
        });
    }

    private bool Position(POINT anchor)
    {
        IntPtr hmon = MonitorFromPoint(anchor, 2 /* MONITOR_DEFAULTTONEAREST */);
        var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
        if (!GetMonitorInfo(hmon, ref mi) || !GetWindowRect(_hwnd, out var wr)) return false;

        uint dpi = 96;
        try { if (GetDpiForMonitor(hmon, 0, out var dx, out _) == 0) dpi = dx; } catch { }
        int margin = (int)Math.Round(12 * dpi / 96.0);
        int w = wr.Width, h = wr.Height;
        RECT work = mi.rcWork, mon = mi.rcMonitor;

        bool top = work.Top > mon.Top;            // barre des tâches en haut
        int x = work.Left > mon.Left ? work.Left + margin : work.Right - w - margin;
        int y = top ? work.Top + margin : work.Bottom - h - margin;
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        return top;
    }

    private void Animate(bool fromTop)
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        Slide.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(fromTop ? -18 : 18, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
    }

    public void CloseNow()
    {
        if (_closing) return;
        _closing = true;
        if (_applyTimer.IsEnabled) { _applyTimer.Stop(); ApplyWidth((int)WidthSlider.Value); }
        Close();
    }

    private static ImageSource? LoadAppIcon()
    {
        try
        {
            using var s = typeof(FlyoutWindow).Assembly.GetManifestResourceStream("EdgeBand.ico");
            if (s == null) return null;
            var dec = new IconBitmapDecoder(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            return dec.Frames.OrderBy(f => Math.Abs(f.PixelWidth - 48)).First();
        }
        catch { return null; }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
}

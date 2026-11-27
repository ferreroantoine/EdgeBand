using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Panneau rapide façon Windows 11 / Twinkle Tray : s'ouvre au-dessus de la zone de notification
/// d'un clic gauche sur l'icône, se ferme dès qu'il perd le focus.
/// </summary>
public partial class FlyoutWindow : Window
{
    private readonly App _app;
    private readonly BandManager _m;
    private readonly bool _light;
    private readonly List<EdgeEditor> _editors = new();
    private readonly Dictionary<Edge, ToggleButton> _chips = new();
    private bool _translucent;
    private bool _closing;
    private bool _loading;
    private IntPtr _hwnd;
    private POINT _anchor;

    public FlyoutWindow(App app, BandManager m)
    {
        _app = app; _m = m;
        InitializeComponent();

        _light = Theme.SystemIsLight;            // comme les autres panneaux de la barre des tâches
        _translucent = Theme.SupportsBackdrop;
        Theme.Apply(Resources, _light, _translucent);

        AppIcon.Source = Theme.AppIcon(48);
        VersionText.Text = "v" + Theme.Version;

        foreach (var e in EdgeExt.All)
        {
            var content = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            content.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = EdgeEditor.GlyphOf(e), FontFamily = (FontFamily)FindResource("Icons"), FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
            });
            content.Children.Add(new System.Windows.Controls.TextBlock { Text = e.Label(), VerticalAlignment = VerticalAlignment.Center });
            var chip = new ToggleButton
            {
                Style = (Style)FindResource("Pill"),
                Content = content,
                ToolTip = $"Bande {e.Label().ToLowerInvariant()}",
            };
            Edge edge = e;
            chip.Click += (_, _) => _m.SetEdgeEnabled(edge, chip.IsChecked == true);
            _chips[e] = chip;
            EdgeChips.Children.Add(chip);
        }

        EnabledSwitch.Click += (_, _) => _m.SetEnabled(EnabledSwitch.IsChecked == true);
        CoverSwitch.Click += (_, _) => _m.SetCoverTaskbar(CoverSwitch.IsChecked == true);
        MouseSwitch.Click += (_, _) => _m.SetBlockMouse(MouseSwitch.IsChecked == true);
        SettingsButton.Click += (_, _) => { CloseNow(); _app.OpenSettings(); };
        QuitButton.Click += (_, _) => { CloseNow(); _app.Quit(); };

        Refresh();
        _m.Changed += OnChanged;
        Closed += (_, _) => _m.Changed -= OnChanged;
        SourceInitialized += OnSourceInitialized;
        Deactivated += (_, _) => CloseNow();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) CloseNow(); };
        SizeChanged += (_, _) => { if (IsVisible && _hwnd != IntPtr.Zero) Position(_anchor); };
    }

    private void OnChanged() => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        if (_loading || _closing) return;
        _loading = true;
        var c = _m.Config;
        StatusText.Text = UiHelpers.Status(_m);
        EnabledSwitch.IsChecked = c.Enabled;
        CoverSwitch.IsChecked = c.CoverTaskbar;
        MouseSwitch.IsChecked = c.BlockMouse;
        foreach (var (edge, chip) in _chips) chip.IsChecked = c.Bands[edge].Enabled;

        // Un éditeur compact par bande activée (recréé seulement si la liste change).
        var wanted = EdgeExt.All.Where(e => c.Bands[e].Enabled).ToList();
        if (!wanted.SequenceEqual(_editors.Select(x => x.Edge)))
        {
            foreach (var ed in _editors) ed.FlushPending();
            _editors.Clear();
            EditorsPanel.Children.Clear();
            foreach (var e in wanted)
            {
                var ed = new EdgeEditor(this, _m, e, compact: true);
                _editors.Add(ed);
                EditorsPanel.Children.Add(ed.Element);
            }
        }
        else foreach (var ed in _editors) ed.Refresh();

        UiHelpers.BuildMonitorPills(MonitorPanel, this, _m, "flyout-monitor");
        _loading = false;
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
        if (!Theme.ApplyWindowEffects(_hwnd, _light) && _translucent)
        {
            _translucent = false;                 // pas d'acrylique : fond opaque
            Theme.Apply(Resources, _light, false);
        }
    }

    /// <summary>Affiche le panneau dans le coin de la zone de travail de l'écran qui contient anchor (pixels physiques).</summary>
    public void ShowNear(POINT anchor)
    {
        _anchor = anchor;
        Root.Opacity = 0;
        Show();
        UpdateLayout();
        bool fromTop = Position(anchor);
        // Second passage : si l'écran a un autre DPI, WPF vient de redimensionner la fenêtre.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Position(anchor);
            Activate();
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
        RECT work = mi.rcWork, mon = mi.rcMonitor;

        bool top = work.Top > mon.Top;            // barre des tâches en haut
        int x = work.Left > mon.Left ? work.Left + margin : work.Right - wr.Width - margin;
        int y = top ? work.Top + margin : work.Bottom - wr.Height - margin;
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
        foreach (var ed in _editors) ed.FlushPending();
        Close();
    }
}

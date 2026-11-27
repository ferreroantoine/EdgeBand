using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// La bande elle-même : une fenêtre WPF sans bordure enregistrée comme AppBar (arête gauche).
/// Toutes les coordonnées sont en pixels physiques (processus PerMonitorV2).
/// </summary>
public sealed class BandWindow : Window
{
    private readonly Config _cfg;
    private readonly Dashboard _dashboard;
    private readonly DispatcherTimer _redockTimer;
    private readonly MouseBarrier _barrier = new();

    private IntPtr _hwnd;
    private uint _callbackMsg;
    private uint _taskbarCreatedMsg;
    private int _registered;           // 0/1, accès atomique (Unregister peut venir d'un autre thread)
    private RECT _rect;
    private bool _hasRect;
    private bool _fullscreenApp;
    private bool _closing;

    public MonitorInfo? CurrentMonitor { get; private set; }
    public IntPtr Hwnd => _hwnd;
    public RECT CurrentRect => _rect;

    public BandWindow(Config cfg)
    {
        _cfg = cfg;

        Title = "EdgeBand";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000; Width = 1; Height = 1;   // repositionnée dès l'enregistrement
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

        _dashboard = new Dashboard(cfg) { Visibility = Visibility.Collapsed };
        Content = _dashboard;

        _redockTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = TimeSpan.FromMilliseconds(300) };
        _redockTimer.Tick += (_, _) => { _redockTimer.Stop(); Dock(); };

        Loaded += (_, _) => SetDashboardVisible(_cfg.ShowDashboard);
    }

    // ---------- Initialisation Win32 ----------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        long ex = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;   // absente d'Alt+Tab, ne prend jamais le focus
        ex &= ~WS_EX_APPWINDOW;
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(ex));

        HwndSource.FromHwnd(_hwnd)!.AddHook(WndProc);
        _callbackMsg = RegisterWindowMessage("EdgeBand.AppBarCallback");
        _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");

        _barrier.Start();
        Dock();
    }

    // ---------- AppBar ----------

    private void Register()
    {
        var abd = NewAppBarData(_hwnd);
        abd.uCallbackMessage = _callbackMsg;
        SHAppBarMessage(ABM_NEW, ref abd);   // FALSE si déjà enregistrée : sans conséquence
        Interlocked.Exchange(ref _registered, 1);
        Cleanup.SaveState(_hwnd);
        Log.Write($"AppBar enregistrée (hwnd 0x{_hwnd.ToInt64():X}).");
    }

    /// <summary>Retire l'AppBar et restaure la zone de travail. Sûr depuis n'importe quel thread, idempotent.</summary>
    public void Unregister()
    {
        _barrier.Update(default, false);
        if (Interlocked.Exchange(ref _registered, 0) == 0) return;
        var abd = NewAppBarData(_hwnd);
        SHAppBarMessage(ABM_REMOVE, ref abd);
        _hasRect = false;
        Cleanup.ClearState();
        Log.Write("AppBar retirée, zone de travail restaurée.");
    }

    /// <summary>(Re)calcule et applique la position de la bande sur l'écran cible.</summary>
    public void Dock()
    {
        if (_hwnd == IntPtr.Zero || _closing) return;

        if (!_cfg.Enabled)
        {
            Unregister();
            CurrentMonitor = null;
            if (IsVisible) Hide();
            return;
        }

        var all = Monitors.GetAll();
        var mon = Monitors.Resolve(_cfg.Monitor, all);
        if (mon == null)
        {
            Log.Write($"Écran « {_cfg.Monitor} » introuvable : bande retirée en attendant son retour.");
            Unregister();
            CurrentMonitor = null;
            if (IsVisible) Hide();
            return;
        }

        bool force = CurrentMonitor == null || CurrentMonitor.DeviceName != mon.DeviceName;
        CurrentMonitor = mon;

        if (Volatile.Read(ref _registered) == 0) { Register(); force = true; }

        int width = Math.Clamp(_cfg.Width, Config.MinWidth, Math.Max(Config.MinWidth, mon.Bounds.Width / 2));

        // Hauteur : celle de la zone de travail (la barre des tâches garde le bas de l'écran).
        var abd = NewAppBarData(_hwnd);
        abd.uEdge = ABE_LEFT;
        abd.rc = new RECT(mon.Bounds.Left, mon.Work.Top, mon.Bounds.Left + width, mon.Work.Bottom);

        SHAppBarMessage(ABM_QUERYPOS, ref abd);      // le shell peut décaler le bord gauche (autre AppBar)
        abd.rc.Right = abd.rc.Left + width;

        if (!force && _hasRect && abd.rc.Equals(_rect))
        {
            if (!IsVisible) Show();
            UpdateBarrier();
            return;                                   // rien n'a changé : évite toute boucle de notifications
        }

        SHAppBarMessage(ABM_SETPOS, ref abd);
        _rect = abd.rc;
        _hasRect = true;

        if (!IsVisible && IsLoaded) Show();
        SetWindowPos(_hwnd, _fullscreenApp ? HWND_NOTOPMOST : HWND_TOPMOST,
            _rect.Left, _rect.Top, _rect.Width, _rect.Height, SWP_NOACTIVATE);
        UpdateBarrier();

        Log.Write($"Bande placée sur {mon.DeviceName} « {mon.FriendlyName} » : {_rect} (échelle {mon.ScalePercent} %).");
    }

    /// <summary>Active la barrière souris si la bande est en place, l'option cochée et aucune app en plein écran.</summary>
    private void UpdateBarrier() =>
        _barrier.Update(_rect, _cfg.BlockMouse && _hasRect && !_fullscreenApp && Volatile.Read(ref _registered) == 1);

    public void SetBlockMouse(bool block)
    {
        _cfg.BlockMouse = block;
        UpdateBarrier();
    }

    public void ScheduleRedock()
    {
        _redockTimer.Stop();
        _redockTimer.Start();
    }

    private void SetFullscreenApp(bool fullscreen)
    {
        if (_fullscreenApp == fullscreen) return;
        _fullscreenApp = fullscreen;
        // Une app plein écran passe devant ; la bande redevient « toujours visible » ensuite.
        Topmost = !fullscreen;
        if (!fullscreen)
            SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        UpdateBarrier();   // jeux / vidéos plein écran : la souris doit pouvoir aller partout
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_callbackMsg != 0 && msg == (int)_callbackMsg)
        {
            switch (wParam.ToInt32())
            {
                case ABN_POSCHANGED: ScheduleRedock(); break;
                case ABN_FULLSCREENAPP: SetFullscreenApp(lParam != IntPtr.Zero); break;
            }
            handled = true;
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMsg != 0 && msg == (int)_taskbarCreatedMsg)
        {
            // Explorer a redémarré : sa liste d'AppBars est perdue, on se réenregistre.
            Log.Write("Explorer redémarré : réenregistrement.");
            Interlocked.Exchange(ref _registered, 0);
            _hasRect = false;
            ScheduleRedock();
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case WM_WINDOWPOSCHANGING:
                if (_hasRect) EnforceRect(lParam);
                break;

            case WM_WINDOWPOSCHANGED:
                if (Volatile.Read(ref _registered) == 1)
                {
                    var abd = NewAppBarData(_hwnd);
                    SHAppBarMessage(ABM_WINDOWPOSCHANGED, ref abd);
                }
                break;

            case WM_ACTIVATE:
                if (Volatile.Read(ref _registered) == 1)
                {
                    var abd = NewAppBarData(_hwnd);
                    SHAppBarMessage(ABM_ACTIVATE, ref abd);
                }
                break;

            case WM_MOUSEACTIVATE:
                handled = true;
                return new IntPtr(MA_NOACTIVATE);

            case WM_DISPLAYCHANGE:     // résolution, branchement / débranchement d'écran
            case WM_DPICHANGED:        // mise à l'échelle modifiée (WPF ajuste son rendu ; on garde notre rectangle)
                ScheduleRedock();
                break;
        }
        return IntPtr.Zero;
    }

    /// <summary>Empêche tout déplacement / redimensionnement (Win+flèches, WPF après WM_DPICHANGED…).</summary>
    private void EnforceRect(IntPtr lParam)
    {
        var wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
        bool changed = false;
        if ((wp.flags & SWP_NOMOVE) == 0 && (wp.x != _rect.Left || wp.y != _rect.Top))
        {
            wp.x = _rect.Left; wp.y = _rect.Top; changed = true;
        }
        if ((wp.flags & SWP_NOSIZE) == 0 && (wp.cx != _rect.Width || wp.cy != _rect.Height))
        {
            wp.cx = _rect.Width; wp.cy = _rect.Height; changed = true;
        }
        if (changed) Marshal.StructureToPtr(wp, lParam, false);
    }

    // ---------- Contenu ----------

    public void SetDashboardVisible(bool visible)
    {
        _cfg.ShowDashboard = visible;
        _dashboard.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (visible) _dashboard.Start(); else _dashboard.Stop();
    }

    public void SetEnabled(bool enabled)
    {
        _cfg.Enabled = enabled;
        Dock();
    }

    /// <summary>Largeur maximale autorisée sur l'écran actuel (moitié de l'écran).</summary>
    public int MaxBandWidth =>CurrentMonitor != null ? CurrentMonitor.Bounds.Width / 2
                         : (Monitors.Resolve(_cfg.Monitor)?.Bounds.Width ?? 2560) / 2;

    public void ApplyWidth(int width)
    {
        _cfg.Width = width;
        _cfg.Normalize();
        Dock();
    }

    public void ApplyMonitor(string spec)
    {
        _cfg.Monitor = spec;
        Unregister();          // repart de zéro sur le nouvel écran
        CurrentMonitor = null;
        Dock();
    }

    // ---------- Fermeture ----------

    public void Shutdown()
    {
        _closing = true;
        _dashboard.Stop();
        Unregister();
        _barrier.Dispose();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closing) e.Cancel = true;   // seule « Quitter » ferme la bande
        base.OnClosing(e);
    }
}

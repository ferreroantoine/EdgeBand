using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Une bande sur un bord de l'écran : fenêtre WPF sans bordure + AppBar Windows.
/// La réservation (zone de travail) et la position de la fenêtre sont gérées séparément, ce qui
/// permet à la fenêtre de recouvrir la barre des tâches tout en réservant la bonne épaisseur.
/// Coordonnées en pixels physiques (processus PerMonitorV2).
/// </summary>
public sealed class BandWindow : Window
{
    private readonly BandManager _mgr;
    private readonly WidgetHost _widgets;
    private readonly uint _callbackMsg;

    private IntPtr _hwnd;
    private int _registered;               // 0/1, atomique : Unregister peut venir d'un autre thread
    private RECT _rect;
    private bool _hasRect;
    private bool _topmost = true;
    private RECT _reserved;
    private bool _hasReserved;
    private bool _closing;

    public Edge Edge { get; }
    public IntPtr Hwnd => _hwnd;

    public BandWindow(BandManager mgr, Edge edge, uint callbackMsg)
    {
        _mgr = mgr;
        _callbackMsg = callbackMsg;
        Edge = edge;

        Title = $"EdgeBand — {edge.Label()}";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000; Top = -32000; Width = 1; Height = 1;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

        _widgets = new WidgetHost(edge.IsVertical(), () => mgr.WidgetContext(edge.IsVertical())) { Visibility = Visibility.Collapsed };
        Content = _widgets;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        long ex = GetWindowLongPtr(_hwnd, GWL_EXSTYLE).ToInt64();
        ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;   // absente d'Alt+Tab, ne prend jamais le focus
        ex &= ~WS_EX_APPWINDOW;
        SetWindowLongPtr(_hwnd, GWL_EXSTYLE, new IntPtr(ex));
        HwndSource.FromHwnd(_hwnd)!.AddHook(WndProc);
    }

    // ---------- Réservation (AppBar) ----------

    /// <summary>Réserve <paramref name="thickness"/> pixels sur le bord de l'écran (0 = AppBar sans réservation).</summary>
    public void Reserve(MonitorInfo mon, int thickness)
    {
        if (_hwnd == IntPtr.Zero || _closing) return;

        if (Volatile.Read(ref _registered) == 0)
        {
            var reg = NewAppBarData(_hwnd);
            reg.uCallbackMessage = _callbackMsg;
            SHAppBarMessage(ABM_NEW, ref reg);
            Interlocked.Exchange(ref _registered, 1);
            _hasReserved = false;
        }

        var b = mon.Bounds;
        var abd = NewAppBarData(_hwnd);
        abd.uEdge = Edge.AppBarCode();
        abd.rc = Edge switch
        {
            Edge.Left => new RECT(b.Left, b.Top, b.Left + thickness, b.Bottom),
            Edge.Right => new RECT(b.Right - thickness, b.Top, b.Right, b.Bottom),
            Edge.Top => new RECT(b.Left, b.Top, b.Right, b.Top + thickness),
            _ => new RECT(b.Left, b.Bottom - thickness, b.Right, b.Bottom),
        };

        // Le shell décale le bord extérieur (barre des tâches, autres AppBars) ; on garde l'épaisseur.
        SHAppBarMessage(ABM_QUERYPOS, ref abd);
        switch (Edge)
        {
            case Edge.Left: abd.rc.Right = abd.rc.Left + thickness; break;
            case Edge.Right: abd.rc.Left = abd.rc.Right - thickness; break;
            case Edge.Top: abd.rc.Bottom = abd.rc.Top + thickness; break;
            default: abd.rc.Top = abd.rc.Bottom - thickness; break;
        }

        if (_hasReserved && abd.rc.Equals(_reserved)) return;   // inchangé : évite les boucles de notifications
        SHAppBarMessage(ABM_SETPOS, ref abd);
        _reserved = abd.rc;
        _hasReserved = true;
    }

    /// <summary>Retire l'AppBar. Sûr depuis n'importe quel thread, idempotent.</summary>
    public void Unregister()
    {
        if (Interlocked.Exchange(ref _registered, 0) == 0) return;
        var abd = NewAppBarData(_hwnd);
        SHAppBarMessage(ABM_REMOVE, ref abd);
        _hasReserved = false;
    }

    /// <summary>Explorer a redémarré : sa liste d'AppBars est perdue.</summary>
    public void ForgetRegistration()
    {
        Interlocked.Exchange(ref _registered, 0);
        _hasReserved = false;
    }

    // ---------- Fenêtre ----------

    public void Place(RECT rect, bool topmost)
    {
        if (_hwnd == IntPtr.Zero || _closing) return;
        if (_hasRect && rect.Equals(_rect) && topmost == _topmost && IsVisible) return;
        _rect = rect;
        _hasRect = true;
        _topmost = topmost;
        if (!IsVisible) Show();
        if (Topmost != topmost) Topmost = topmost;
        SetWindowPos(_hwnd, topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
            rect.Left, rect.Top, rect.Width, rect.Height, SWP_NOACTIVATE);
    }

    /// <summary>Affiche ces widgets (aucun = noir uni). Les mesures ne tournent que si au moins un widget est affiché.</summary>
    public void SetWidgets(IReadOnlyList<string> ids, string settingsKey)
    {
        _widgets.SetWidgets(ids, settingsKey);
        bool visible = ids.Count > 0;
        bool shown = _widgets.Visibility == Visibility.Visible;
        if (shown == visible) return;
        _widgets.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (visible) _widgets.Start(); else _widgets.Stop();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_callbackMsg != 0 && msg == (int)_callbackMsg)
        {
            switch (wParam.ToInt32())
            {
                case ABN_STATECHANGE:              // ex. masquage automatique de la barre des tâches
                case ABN_POSCHANGED: _mgr.ScheduleRelayout(); break;
                case ABN_FULLSCREENAPP: _mgr.SetFullscreen(lParam != IntPtr.Zero); break;
            }
            handled = true;
            return IntPtr.Zero;
        }

        switch (msg)
        {
            case WM_WINDOWPOSCHANGING:
                if (_hasRect) EnforceRect(lParam);
                break;

            // Pas d'ABM_WINDOWPOSCHANGED / ABM_ACTIVATE : ils ne servent qu'aux AppBars à masquage
            // automatique, et en réponse le shell remet la barre des tâches au premier plan, ce qui
            // annulerait le recouvrement.

            case WM_MOUSEACTIVATE:
                handled = true;
                return new IntPtr(MA_NOACTIVATE);

            case WM_DPICHANGED:
                _mgr.ScheduleRelayout();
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

    /// <summary>
    /// « Afficher le bureau » (Win+D) ou certains verrouillages réduisent aussi les bandes :
    /// une bande doit rester en place, on la restaure aussitôt.
    /// </summary>
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (_closing || WindowState == WindowState.Normal) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (_closing || WindowState == WindowState.Normal) return;
            WindowState = WindowState.Normal;
            if (_hasRect)
                SetWindowPos(_hwnd, _topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
                    _rect.Left, _rect.Top, _rect.Width, _rect.Height, SWP_NOACTIVATE);
        });
    }

    public void Shutdown()
    {
        _closing = true;
        _widgets.Stop();
        Unregister();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closing) e.Cancel = true;
        base.OnClosing(e);
    }
}

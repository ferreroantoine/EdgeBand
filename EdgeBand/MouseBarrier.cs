using System;
using System.Runtime.InteropServices;
using System.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>Zone interdite à la souris : une bande et le bord de l'écran auquel elle est collée.</summary>
public readonly record struct BarrierBand(Edge Edge, RECT Rect);

/// <summary>
/// Empêche le curseur d'entrer dans les bandes, comme des zones « condamnées » :
///  - s'il y a un écran de l'autre côté d'une bande, le curseur la traverse (saut par-dessus) ;
///  - sinon il bloque au bord de la bande ;
///  - arrivé par le côté (barre des tâches, autre bande), il reste du côté d'où il vient.
/// Hook souris bas niveau (WH_MOUSE_LL) sur un thread dédié, pour ne jamais dépendre du thread UI
/// (Windows retire silencieusement un hook qui tarde à répondre).
/// </summary>
internal sealed class MouseBarrier : IDisposable
{
    /// <summary>Distance maximale conservée après un saut, pour garder un mouvement naturel.</summary>
    private const int MaxCarry = 48;

    private sealed record State(BarrierBand[] Bands, bool Active);

    private volatile State _state = new(Array.Empty<BarrierBand>(), false);
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private LowLevelMouseProc? _proc;     // référence gardée : sinon le délégué serait collecté
    private POINT _last;
    private bool _hasLast;

    public void Start()
    {
        if (_thread != null) return;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "EdgeBand.MouseBarrier" };
        _thread.Start();
        ready.Wait(2000);
    }

    /// <summary>Met à jour les zones interdites (pixels physiques). Appelable depuis n'importe quel thread.</summary>
    public void Update(BarrierBand[] bands, bool active)
    {
        active &= bands.Length > 0;
        _state = new State(bands, active);

        // Si le curseur est déjà dans une bande (elle vient d'apparaître dessous), on le sort.
        if (active && GetCursorPos(out var p) && Find(bands, p) is { } b)
        {
            var t = Inner(b, p);
            SetCursorPos(t.X, t.Y);
        }
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        _proc = HookProc;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        Log.Write(_hook == IntPtr.Zero
            ? $"Barrière souris : SetWindowsHookEx a échoué (erreur {Marshal.GetLastWin32Error()})."
            : "Barrière souris prête.");
        ready.Set();

        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { /* boucle requise par le hook */ }

        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam.ToInt32() == WM_MOUSEMOVE)
        {
            var s = _state;
            if (s.Active)
            {
                var p = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam).pt;
                if (Find(s.Bands, p) is { } band)
                {
                    var target = Redirect(s.Bands, band, p);
                    _last = target; _hasLast = true;
                    SetCursorPos(target.X, target.Y);
                    return new IntPtr(1);        // mouvement d'origine annulé
                }
                _last = p; _hasLast = true;
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private POINT Redirect(BarrierBand[] all, BarrierBand band, POINT p)
    {
        var prev = _hasLast ? _last : Inner(band, p);
        if (Find(all, prev) != null) return Inner(band, p);   // cas initial : vers la zone utile

        var r = band.Rect;
        bool vertical = band.Edge.IsVertical();
        // Position de prev le long de l'axe qui traverse la bande : côté extérieur (bord d'écran) ou intérieur.
        bool fromOuter = band.Edge switch
        {
            Edge.Left => prev.X < r.Left,
            Edge.Right => prev.X >= r.Right,
            Edge.Top => prev.Y < r.Top,
            _ => prev.Y >= r.Bottom,
        };
        bool fromInner = band.Edge switch
        {
            Edge.Left => prev.X >= r.Right,
            Edge.Right => prev.X < r.Left,
            Edge.Top => prev.Y >= r.Bottom,
            _ => prev.Y < r.Top,
        };

        POINT target;
        if (fromOuter)
        {
            target = Inner(band, p, Carry(band, p, towardInner: true));     // arrive de l'écran voisin → saute vers la zone utile
        }
        else if (fromInner)
        {
            var jump = Outer(band, p, Carry(band, p, towardInner: false));   // vers le bord : saute s'il y a un écran
            if (MonitorFromPoint(jump, MONITOR_DEFAULTTONULL) != IntPtr.Zero) target = jump;
            else
            {
                var edge = Outer(band, p, 0);
                target = MonitorFromPoint(edge, MONITOR_DEFAULTTONULL) != IntPtr.Zero ? edge : Inner(band, p);
            }
        }
        else
        {
            // Entrée par le côté (barre des tâches, autre bande…) : on reste du côté d'origine.
            target = vertical
                ? new POINT(Math.Clamp(p.X, r.Left, r.Right - 1), prev.Y)
                : new POINT(prev.X, Math.Clamp(p.Y, r.Top, r.Bottom - 1));
        }

        // Ne jamais atterrir dans une autre bande.
        return Find(all, target) == null ? target : prev;
    }

    /// <summary>Profondeur de pénétration dans la bande, limitée, pour prolonger le mouvement après le saut.</summary>
    private static int Carry(BarrierBand b, POINT p, bool towardInner)
    {
        var r = b.Rect;
        int depthFromOuter = b.Edge switch
        {
            Edge.Left => p.X - r.Left,
            Edge.Right => r.Right - 1 - p.X,
            Edge.Top => p.Y - r.Top,
            _ => r.Bottom - 1 - p.Y,
        };
        int thickness = b.Edge.IsVertical() ? r.Width : r.Height;
        int d = towardInner ? depthFromOuter : thickness - 1 - depthFromOuter;
        return Math.Clamp(d, 0, MaxCarry);
    }

    /// <summary>Premier pixel côté zone utile.</summary>
    private static POINT Inner(BarrierBand b, POINT p, int carry = 0)
    {
        var r = b.Rect;
        return b.Edge switch
        {
            Edge.Left => new POINT(r.Right + carry, p.Y),
            Edge.Right => new POINT(r.Left - 1 - carry, p.Y),
            Edge.Top => new POINT(p.X, r.Bottom + carry),
            _ => new POINT(p.X, r.Top - 1 - carry),
        };
    }

    /// <summary>Premier pixel au-delà du bord de l'écran (écran voisin éventuel).</summary>
    private static POINT Outer(BarrierBand b, POINT p, int carry)
    {
        var r = b.Rect;
        return b.Edge switch
        {
            Edge.Left => new POINT(r.Left - 1 - carry, p.Y),
            Edge.Right => new POINT(r.Right + carry, p.Y),
            Edge.Top => new POINT(p.X, r.Top - 1 - carry),
            _ => new POINT(p.X, r.Bottom + carry),
        };
    }

    private static BarrierBand? Find(BarrierBand[] bands, POINT p)
    {
        foreach (var b in bands)
            if (p.X >= b.Rect.Left && p.X < b.Rect.Right && p.Y >= b.Rect.Top && p.Y < b.Rect.Bottom) return b;
        return null;
    }

    public void Dispose()
    {
        _state = new State(Array.Empty<BarrierBand>(), false);
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(1000);
        _thread = null;
    }
}

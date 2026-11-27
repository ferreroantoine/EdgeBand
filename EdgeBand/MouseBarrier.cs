using System;
using System.Runtime.InteropServices;
using System.Threading;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Empêche le curseur d'entrer dans la bande, comme une zone « condamnée » :
///  - s'il y a un écran de l'autre côté de la bande, le curseur la traverse (saut par-dessus) ;
///  - sinon il bloque au bord de la bande.
/// Hook souris bas niveau (WH_MOUSE_LL) sur un thread dédié, pour ne jamais dépendre du thread UI
/// (Windows retire silencieusement un hook qui tarde à répondre).
/// </summary>
internal sealed class MouseBarrier : IDisposable
{
    /// <summary>Distance maximale conservée après un saut, pour garder un mouvement naturel.</summary>
    private const int MaxCarry = 48;

    private sealed record State(RECT Band, bool Active);

    private volatile State _state = new(default, false);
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

    /// <summary>Met à jour la zone interdite (pixels physiques). Appelable depuis n'importe quel thread.</summary>
    public void Update(RECT band, bool active)
    {
        active &= band.Width > 0 && band.Height > 0;
        _state = new State(band, active);

        // Si le curseur est déjà dans la bande (elle vient d'apparaître dessous), on le sort.
        if (active && GetCursorPos(out var p) && Inside(band, p))
            SetCursorPos(band.Right, p.Y);
    }

    private void Run(ManualResetEventSlim ready)
    {
        _threadId = GetCurrentThreadId();
        _proc = HookProc;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
            Log.Write($"Barrière souris : SetWindowsHookEx a échoué (erreur {Marshal.GetLastWin32Error()}).");
        else
            Log.Write("Barrière souris active.");
        ready.Set();

        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { /* boucle requise par le hook */ }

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
                if (Inside(s.Band, p))
                {
                    var target = Redirect(s.Band, p);
                    _last = target; _hasLast = true;
                    SetCursorPos(target.X, target.Y);
                    return new IntPtr(1);        // mouvement d'origine annulé
                }
                _last = p; _hasLast = true;
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private POINT Redirect(RECT b, POINT p)
    {
        var prev = _hasLast ? _last : new POINT(b.Right, p.Y);

        if (Inside(b, prev))                       // cas initial : on pousse vers la zone utile
            return new POINT(b.Right, p.Y);

        if (prev.X < b.Left)                       // arrive de l'écran voisin à gauche → saute à droite
        {
            int carry = Math.Min(Math.Max(p.X - b.Left, 0), MaxCarry);
            return new POINT(b.Right + carry, p.Y);
        }

        if (prev.X >= b.Right)                     // arrive de la zone utile → saute à gauche s'il y a un écran
        {
            int carry = Math.Min(Math.Max(b.Right - 1 - p.X, 0), MaxCarry);
            var jump = new POINT(b.Left - 1 - carry, p.Y);
            if (MonitorFromPoint(jump, MONITOR_DEFAULTTONULL) != IntPtr.Zero) return jump;
            var edge = new POINT(b.Left - 1, p.Y);
            if (MonitorFromPoint(edge, MONITOR_DEFAULTTONULL) != IntPtr.Zero) return edge;
            return new POINT(b.Right, p.Y);         // rien de l'autre côté : ça bloque
        }

        // Entrée verticale (depuis la barre des tâches ou un écran au-dessus) : on reste du côté d'origine.
        return new POINT(Math.Clamp(p.X, b.Left, b.Right - 1), prev.Y);
    }

    private static bool Inside(RECT r, POINT p) =>
        p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;

    public void Dispose()
    {
        _state = new State(default, false);
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread?.Join(1000);
        _thread = null;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>Une barre des tâches Windows présente sur un écran.</summary>
public readonly record struct TaskbarInfo(Edge Edge, int Thickness, RECT Rect, IntPtr Hwnd);

public static class Taskbars
{
    /// <summary>Barres des tâches visibles (non masquées automatiquement) sur cet écran.</summary>
    public static List<TaskbarInfo> On(MonitorInfo mon)
    {
        var list = new List<TaskbarInfo>();
        if (IsAutoHide()) return list;          // masquée : elle ne réserve rien

        var b = mon.Bounds;
        EnumWindows((h, _) =>
        {
            string cls = ClassOf(h);
            if ((cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") && IsWindowVisible(h) && GetWindowRect(h, out var r))
            {
                var i = new RECT(Math.Max(r.Left, b.Left), Math.Max(r.Top, b.Top), Math.Min(r.Right, b.Right), Math.Min(r.Bottom, b.Bottom));
                if (i.Width > 0 && i.Height > 0)
                {
                    if (i.Width >= i.Height && i.Height >= 8)
                    {
                        var edge = Math.Abs(i.Bottom - b.Bottom) <= Math.Abs(i.Top - b.Top) ? Edge.Bottom : Edge.Top;
                        list.Add(new TaskbarInfo(edge, i.Height, i, h));
                    }
                    else if (i.Height > i.Width && i.Width >= 8)
                    {
                        var edge = Math.Abs(i.Right - b.Right) <= Math.Abs(i.Left - b.Left) ? Edge.Right : Edge.Left;
                        list.Add(new TaskbarInfo(edge, i.Width, i, h));
                    }
                }
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static bool IsAutoHide()
    {
        var abd = NewAppBarData(IntPtr.Zero);
        return ((long)SHAppBarMessage(ABM_GETSTATE, ref abd) & ABS_AUTOHIDE) != 0;
    }
}

/// <summary>Placement calculé d'une bande.</summary>
public sealed class BandPlan
{
    public Edge Edge { get; init; }
    /// <summary>Rectangle de la fenêtre (pixels physiques).</summary>
    public RECT Window { get; init; }
    /// <summary>Épaisseur retirée à la zone de travail (en plus de la barre des tâches si elle est recouverte).</summary>
    public int Reserve { get; init; }
    public bool CoversTaskbar { get; init; }
    /// <summary>Widgets affichés, dans l'ordre (vide = noir uni).</summary>
    public IReadOnlyList<string> Widgets { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Calcul déterministe des bandes : haut / bas sur toute la largeur, gauche / droite entre les deux.
/// Sans recouvrement, la barre des tâches est exclue ; avec, les bandes passent par-dessus.
/// </summary>
public static class Layout
{
    public static int MaxSize(MonitorInfo mon, Edge e) => (e.IsVertical() ? mon.Bounds.Width : mon.Bounds.Height) / 2;

    public static List<BandPlan> Compute(Config cfg, MonitorInfo mon, List<TaskbarInfo> taskbars)
    {
        var plans = new List<BandPlan>();
        if (!cfg.Enabled) return plans;

        var b = mon.Bounds;
        int Tb(Edge e) => taskbars.Where(t => t.Edge == e).Select(t => t.Thickness).DefaultIfEmpty(0).Max();

        var area = b;
        if (!cfg.CoverTaskbar)
            area = new RECT(b.Left + Tb(Edge.Left), b.Top + Tb(Edge.Top), b.Right - Tb(Edge.Right), b.Bottom - Tb(Edge.Bottom));

        int Size(Edge e)
        {
            var bc = cfg.Bands[e];
            if (!bc.Enabled) return 0;
            int s = Math.Clamp(bc.Size, Config.MinSize, MaxSize(mon, e));
            if (cfg.CoverTaskbar) s = Math.Max(s, Tb(e));   // du côté de la barre : la recouvre entièrement
            return s;
        }

        int l = Size(Edge.Left), t = Size(Edge.Top), r = Size(Edge.Right), bo = Size(Edge.Bottom);

        void Add(Edge e, RECT win, int size)
        {
            if (size <= 0 || win.Width <= 0 || win.Height <= 0) return;
            int reserve = cfg.CoverTaskbar && Tb(e) > 0 ? Math.Max(0, size - Tb(e)) : size;
            plans.Add(new BandPlan
            {
                Edge = e,
                Window = win,
                Reserve = reserve,
                CoversTaskbar = cfg.CoverTaskbar && taskbars.Any(tb => Intersects(tb.Rect, win)),
                Widgets = cfg.Bands[e].Widgets.ToArray(),
            });
        }

        Add(Edge.Top, new RECT(area.Left, area.Top, area.Right, area.Top + t), t);
        Add(Edge.Bottom, new RECT(area.Left, area.Bottom - bo, area.Right, area.Bottom), bo);
        Add(Edge.Left, new RECT(area.Left, area.Top + t, area.Left + l, area.Bottom - bo), l);
        Add(Edge.Right, new RECT(area.Right - r, area.Top + t, area.Right, area.Bottom - bo), r);
        return plans;
    }
}

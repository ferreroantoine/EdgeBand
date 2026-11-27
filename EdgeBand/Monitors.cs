using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static EdgeBand.Native;

namespace EdgeBand;

public sealed class MonitorInfo
{
    /// <summary>Numéro n de \\.\DISPLAYn.</summary>
    public int Number { get; init; }
    public IntPtr Handle { get; init; }
    public string DeviceName { get; init; } = "";
    public string FriendlyName { get; init; } = "";
    /// <summary>Rectangle complet en pixels physiques.</summary>
    public RECT Bounds { get; init; }
    /// <summary>Zone de travail en pixels physiques.</summary>
    public RECT Work { get; init; }
    public bool Primary { get; init; }
    public uint Dpi { get; init; } = 96;
    public double DiagonalInches { get; init; }

    public int ScalePercent => (int)Math.Round(Dpi * 100.0 / 96.0);

    public string Label
    {
        get
        {
            var parts = new List<string> { $"{Bounds.Width}×{Bounds.Height}", $"{ScalePercent} %" };
            if (DiagonalInches > 5) parts.Add($"{DiagonalInches:0}\"");
            if (Primary) parts.Add("principal");
            string name = string.IsNullOrWhiteSpace(FriendlyName) ? DeviceName : FriendlyName;
            return $"{Number} — {name} ({string.Join(", ", parts)})";
        }
    }
}

public static class Monitors
{
    public static List<MonitorInfo> GetAll()
    {
        var friendly = GetFriendlyNames();
        var list = new List<MonitorInfo>();

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (!GetMonitorInfo(hMon, ref mi)) return true;

            uint dpi = 96;
            try { if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out var dx, out _) == 0) dpi = dx; } catch { }

            double diag = 0;
            try
            {
                IntPtr hdc = CreateDC(mi.szDevice, mi.szDevice, null, IntPtr.Zero);
                if (hdc != IntPtr.Zero)
                {
                    int wmm = GetDeviceCaps(hdc, HORZSIZE), hmm = GetDeviceCaps(hdc, VERTSIZE);
                    DeleteDC(hdc);
                    if (wmm > 0 && hmm > 0) diag = Math.Sqrt(wmm * wmm + hmm * hmm) / 25.4;
                }
            }
            catch { }

            list.Add(new MonitorInfo
            {
                Number = ParseNumber(mi.szDevice),
                Handle = hMon,
                DeviceName = mi.szDevice,
                FriendlyName = friendly.TryGetValue(mi.szDevice, out var f) ? f : "",
                Bounds = mi.rcMonitor,
                Work = mi.rcWork,
                Primary = (mi.dwFlags & MONITORINFOF_PRIMARY) != 0,
                Dpi = dpi,
                DiagonalInches = diag,
            });
            return true;
        }, IntPtr.Zero);

        return list.OrderBy(m => m.Number).ToList();
    }

    /// <summary>
    /// Résout l'écran cible. spec : "auto" | numéro (1, 2…) | "\\.\DISPLAYn" | nom (ou partie du nom) du moniteur.
    /// </summary>
    public static MonitorInfo? Resolve(string? spec, List<MonitorInfo>? all = null)
    {
        all ??= GetAll();
        if (all.Count == 0) return null;
        spec = (spec ?? "auto").Trim();

        if (spec.Length == 0 || spec.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            // Par défaut : l'écran 2560x1440 ; s'il y en a plusieurs, le plus grand physiquement.
            var qhd = all.Where(m => m.Bounds.Width == 2560 && m.Bounds.Height == 1440)
                         .OrderByDescending(m => m.DiagonalInches).ThenBy(m => m.Number).FirstOrDefault();
            return qhd ?? all.FirstOrDefault(m => m.Primary) ?? all[0];
        }

        if (int.TryParse(spec, out int n))
            return all.FirstOrDefault(m => m.Number == n);

        var byDevice = all.FirstOrDefault(m => m.DeviceName.Equals(spec, StringComparison.OrdinalIgnoreCase));
        if (byDevice != null) return byDevice;

        return all.FirstOrDefault(m => m.FriendlyName.Equals(spec, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(m => m.FriendlyName.Contains(spec, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Identifiant à enregistrer dans la config pour désigner cet écran le plus durablement possible.</summary>
    public static string StableId(MonitorInfo m, List<MonitorInfo> all)
    {
        bool uniqueName = !string.IsNullOrWhiteSpace(m.FriendlyName)
                          && all.Count(x => x.FriendlyName.Equals(m.FriendlyName, StringComparison.OrdinalIgnoreCase)) == 1;
        return uniqueName ? m.FriendlyName : m.DeviceName;
    }

    private static int ParseNumber(string device)
    {
        int i = device.Length;
        while (i > 0 && char.IsDigit(device[i - 1])) i--;
        return int.TryParse(device.AsSpan(i), out int n) ? n : 0;
    }

    private static Dictionary<string, string> GetFriendlyNames()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint np, out uint nm) != 0) return map;
            var paths = new DISPLAYCONFIG_PATH_INFO[np];
            var modes = new DISPLAYCONFIG_MODE_INFO[nm];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return map;

            for (int i = 0; i < np; i++)
            {
                var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                        adapterId = paths[i].sourceInfo.adapterId,
                        id = paths[i].sourceInfo.id,
                    },
                    viewGdiDeviceName = "",
                };
                if (DisplayConfigGetDeviceInfo(ref src) != 0) continue;

                var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                        adapterId = paths[i].targetInfo.adapterId,
                        id = paths[i].targetInfo.id,
                    },
                    monitorFriendlyDeviceName = "",
                    monitorDevicePath = "",
                };
                if (DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;

                if (!string.IsNullOrWhiteSpace(tgt.monitorFriendlyDeviceName))
                    map.TryAdd(src.viewGdiDeviceName, tgt.monitorFriendlyDeviceName);
            }
        }
        catch (Exception ex) { Log.Write("Noms d'écrans : " + ex.Message); }
        return map;
    }
}

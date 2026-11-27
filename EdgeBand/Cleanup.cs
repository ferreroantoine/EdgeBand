using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Restauration de la zone de travail même en cas de plantage ou de « Fin de tâche » :
///  1. un processus « chien de garde » (le même exe lancé avec --watchdog) attend la fin du
///     processus principal, relit le fichier d'état et envoie ABM_REMOVE pour chaque bande ;
///  2. au lancement suivant, des bandes orphelines (processus mort) sont retirées.
/// Fichier d'état : « pid hwnd1 hwnd2 … ».
/// </summary>
internal static class Cleanup
{
    private static string StatePath => Path.Combine(Config.LocalDataDir, "appbar.state");

    public static void SaveState(IEnumerable<IntPtr> hwnds)
    {
        try
        {
            Directory.CreateDirectory(Config.LocalDataDir);
            var parts = new[] { Environment.ProcessId.ToString(CultureInfo.InvariantCulture) }
                .Concat(hwnds.Where(h => h != IntPtr.Zero).Select(h => h.ToInt64().ToString(CultureInfo.InvariantCulture)));
            File.WriteAllText(StatePath, string.Join(' ', parts));
        }
        catch { }
    }

    public static void ClearState()
    {
        try { File.Delete(StatePath); } catch { }
    }

    private static (int Pid, List<IntPtr> Hwnds)? ReadState()
    {
        try
        {
            if (!File.Exists(StatePath)) return null;
            var parts = File.ReadAllText(StatePath).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !int.TryParse(parts[0], out int pid)) return null;
            var hwnds = parts.Skip(1).Select(p => long.TryParse(p, out long h) ? new IntPtr(h) : IntPtr.Zero)
                             .Where(h => h != IntPtr.Zero).ToList();
            return (pid, hwnds);
        }
        catch { return null; }
    }

    /// <summary>Retire les bandes laissées par une instance précédente morte. force = même si le processus vit.</summary>
    public static void RemoveStale(bool force = false)
    {
        var state = ReadState();
        if (state == null) { ClearState(); return; }
        var (pid, hwnds) = state.Value;
        if (!force && IsAlive(pid)) return;
        foreach (var h in hwnds) RemoveAppBar(h);
        if (hwnds.Count > 0) Log.Write($"{hwnds.Count} bande(s) orpheline(s) retirée(s) (pid {pid}).");
        ClearState();
    }

    public static void RemoveAppBar(IntPtr hwnd)
    {
        var abd = NewAppBarData(hwnd);
        SHAppBarMessage(ABM_REMOVE, ref abd);
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited && p.ProcessName.Equals("EdgeBand", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    // ---------- Chien de garde ----------

    public static void SpawnWatchdog()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe == null) return;
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("--watchdog");
            psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { Log.Write("Chien de garde non lancé : " + ex.Message); }
    }

    /// <summary>Point d'entrée du processus chien de garde : --watchdog &lt;pid&gt;.</summary>
    public static int RunWatchdog(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out int pid)) return 2;

        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit();
        }
        catch { /* déjà terminé */ }

        // Fermeture propre : le fichier d'état a déjà été effacé, rien à faire.
        var state = ReadState();
        if (state is { } s && s.Pid == pid)
        {
            foreach (var h in s.Hwnds) RemoveAppBar(h);
            ClearState();
            Log.Write($"Chien de garde : zone de travail restaurée après la fin du pid {pid}.");
        }
        return 0;
    }
}

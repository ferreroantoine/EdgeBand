using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using static EdgeBand.Native;

namespace EdgeBand;

/// <summary>
/// Restauration de la zone de travail même en cas de plantage ou de « Fin de tâche » :
///  1. un processus « chien de garde » (le même exe lancé avec --watchdog) attend la fin du
///     processus principal puis envoie ABM_REMOVE pour son handle de fenêtre ;
///  2. le handle de la barre est noté dans un fichier d'état ; au lancement suivant, une barre
///     orpheline (processus mort) est retirée.
/// </summary>
internal static class Cleanup
{
    private static string StatePath => Path.Combine(Config.LocalDataDir, "appbar.state");

    public static void SaveState(IntPtr hwnd)
    {
        try
        {
            Directory.CreateDirectory(Config.LocalDataDir);
            File.WriteAllText(StatePath, $"{Environment.ProcessId} {hwnd.ToInt64()}");
        }
        catch { }
    }

    public static void ClearState()
    {
        try { File.Delete(StatePath); } catch { }
    }

    /// <summary>Retire une AppBar laissée par une instance précédente morte. force = même si le processus vit.</summary>
    public static void RemoveStale(bool force = false)
    {
        try
        {
            if (!File.Exists(StatePath)) return;
            var parts = File.ReadAllText(StatePath).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2
                || !int.TryParse(parts[0], out int pid)
                || !long.TryParse(parts[1], out long h)) { ClearState(); return; }

            if (!force && IsAlive(pid)) return;
            RemoveAppBar(new IntPtr(h));
            Log.Write($"AppBar orpheline retirée (pid {pid}, hwnd 0x{h:X}).");
            ClearState();
        }
        catch (Exception ex) { Log.Write("RemoveStale : " + ex.Message); }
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

    public static void SpawnWatchdog(IntPtr hwnd)
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe == null) return;
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("--watchdog");
            psi.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            psi.ArgumentList.Add(hwnd.ToInt64().ToString(CultureInfo.InvariantCulture));
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { Log.Write("Chien de garde non lancé : " + ex.Message); }
    }

    /// <summary>Point d'entrée du processus chien de garde : --watchdog &lt;pid&gt; &lt;hwnd&gt;.</summary>
    public static int RunWatchdog(string[] args)
    {
        if (args.Length < 3
            || !int.TryParse(args[1], out int pid)
            || !long.TryParse(args[2], out long h)) return 2;

        try
        {
            using var p = Process.GetProcessById(pid);
            p.WaitForExit();
        }
        catch { /* déjà terminé */ }

        // Sans effet si l'app s'est fermée proprement (barre déjà retirée).
        RemoveAppBar(new IntPtr(h));

        // N'efface l'état que s'il concerne bien ce processus.
        try
        {
            if (File.Exists(StatePath) && File.ReadAllText(StatePath).StartsWith(pid + " ", StringComparison.Ordinal))
            {
                ClearState();
                Log.Write($"Chien de garde : zone de travail restaurée après la fin du pid {pid}.");
            }
        }
        catch { }
        return 0;
    }
}

using System;
using System.IO;

namespace EdgeBand;

internal static class Log
{
    private static readonly object Sync = new();
    public static string FilePath => Path.Combine(Config.LocalDataDir, "edgeband.log");

    public static void Write(string message)
    {
        try
        {
            lock (Sync)
            {
                Directory.CreateDirectory(Config.LocalDataDir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{Environment.ProcessId}] {message}{Environment.NewLine}");
            }
        }
        catch { /* le journal ne doit jamais faire planter l'app */ }
    }
}

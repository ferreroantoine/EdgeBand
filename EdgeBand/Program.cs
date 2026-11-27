using System;
using System.Linq;
using System.Text;
using System.Threading;

namespace EdgeBand;

public static class Program
{
    private const string Usage =
        "EdgeBand [options]\n\n" +
        "  --width N, -w N       largeur de la bande en pixels physiques (défaut 360)\n" +
        "  --monitor X, -m X     écran : auto | numéro | \\\\.\\DISPLAYn | nom du moniteur\n" +
        "  --dashboard           afficher le tableau de bord (mode 2)\n" +
        "  --black               bande noire unie (mode 1)\n" +
        "  --config CHEMIN       fichier de configuration à utiliser\n" +
        "  --list-screens        afficher la liste des écrans détectés\n" +
        "  --settings            ouvrir le panneau de réglages (comme relancer l'app)\n" +
        "  --quit                fermer proprement l'instance en cours\n" +
        "  --reset               retirer une bande restée bloquée après un plantage\n\n" +
        "Les options passées en ligne de commande sont enregistrées dans la configuration.";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--watchdog")
            return Cleanup.RunWatchdog(args);

        string? configPath = null, width = null, monitor = null;
        bool? dashboard = null;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a.ToLowerInvariant())
            {
                case "--width": case "-w": width = Next(); break;
                case "--monitor": case "-m": monitor = Next(); break;
                case "--dashboard": dashboard = true; break;
                case "--black": dashboard = false; break;
                case "--config": configPath = Next(); break;
                case "--settings": break;   // ouvre le panneau si déjà lancé (voir plus bas)
                case "--list-screens": ShowScreens(); return 0;
                case "--reset":
                    Cleanup.RemoveStale(force: true);
                    return 0;
                case "--quit":
                    try
                    {
                        using var ev = EventWaitHandle.OpenExisting(App.QuitEventName);
                        ev.Set();
                    }
                    catch (WaitHandleCannotBeOpenedException) { /* pas d'instance lancée */ }
                    return 0;
                case "--help": case "-h": case "/?":
                    Info(Usage); return 0;
                default:
                    Info($"Option inconnue : {a}\n\n{Usage}"); return 2;
            }
        }

        using var mutex = new Mutex(true, @"Local\EdgeBand.SingleInstance", out bool first);
        if (!first)
        {
            // Déjà lancé : on ouvre le panneau de réglages de l'instance en cours.
            try
            {
                AllowSetForegroundWindow(-1);   // lui permet de prendre le premier plan
                using var ev = EventWaitHandle.OpenExisting(App.FlyoutEventName);
                ev.Set();
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                Info("EdgeBand est déjà lancé (icône dans la zone de notification).");
            }
            return 0;
        }

        var cfg = Config.Load(configPath);
        bool changed = false;
        if (width != null)
        {
            if (!int.TryParse(width, out int w)) { Info($"Largeur invalide : {width}"); return 2; }
            cfg.Width = w; changed = true;
        }
        if (monitor != null) { cfg.Monitor = monitor; changed = true; }
        if (dashboard != null) { cfg.ShowDashboard = dashboard.Value; changed = true; }
        if (changed) { cfg.Normalize(); cfg.Save(); }

        Log.Write($"Démarrage : largeur {cfg.Width}px, écran « {cfg.Monitor} », tableau de bord {(cfg.ShowDashboard ? "oui" : "non")}.");

        var app = new App(cfg);
        int code = app.Run();
        GC.KeepAlive(mutex);
        return code;
    }

    private static void ShowScreens()
    {
        var all = Monitors.GetAll();
        var target = Monitors.Resolve("auto", all);
        var sb = new StringBuilder("Écrans détectés (pixels physiques) :\n\n");
        foreach (var m in all)
            sb.AppendLine($"{(m == target ? "► " : "   ")}{m.Label}\n      {m.DeviceName}  position {m.Bounds.Left},{m.Bounds.Top}");
        sb.AppendLine("\n► = écran choisi par « auto ».");
        sb.AppendLine("Dans la config, \"Monitor\" accepte le numéro, le nom \\\\.\\DISPLAYn ou le nom du moniteur.");
        Info(sb.ToString());
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static void Info(string text) =>
        System.Windows.MessageBox.Show(text, "EdgeBand", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
}

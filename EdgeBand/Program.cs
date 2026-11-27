using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace EdgeBand;

public static class Program
{
    private const string Usage =
        "EdgeBand [options]\n\n" +
        "  --left N, --top N, --right N, --bottom N\n" +
        "                        active la bande de ce bord avec N pixels (0 = désactive)\n" +
        "  --width N             équivalent de --left N (compatibilité v1)\n" +
        "  --monitor X, -m X     écran : auto | numéro | \\\\.\\DISPLAYn | nom du moniteur\n" +
        "  --cover-taskbar on|off  recouvrir la barre des tâches\n" +
        "  --config CHEMIN       fichier de configuration à utiliser\n" +
        "  --background          démarrer sans ouvrir la fenêtre Paramètres\n" +
        "  --flyout              ouvrir le panneau rapide de l'instance en cours\n" +
        "  --list-screens        afficher la liste des écrans détectés\n" +
        "  --quit                fermer proprement l'instance en cours\n" +
        "  --reset               retirer des bandes restées bloquées après un plantage\n\n" +
        "Les options de réglage sont enregistrées dans la configuration.";

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--watchdog")
            return Cleanup.RunWatchdog(args);

        string? configPath = null, monitor = null, cover = null;
        var sizes = new (Edge Edge, string Value)?[4];
        bool background = false, flyout = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (a.ToLowerInvariant())
            {
                case "--left": case "--width": case "-w": sizes[0] = (Edge.Left, Next() ?? ""); break;
                case "--top": sizes[1] = (Edge.Top, Next() ?? ""); break;
                case "--right": sizes[2] = (Edge.Right, Next() ?? ""); break;
                case "--bottom": sizes[3] = (Edge.Bottom, Next() ?? ""); break;
                case "--monitor": case "-m": monitor = Next(); break;
                case "--cover-taskbar": cover = Next(); break;
                case "--config": configPath = Next(); break;
                case "--background": case "--autostart": background = true; break;
                case "--flyout": flyout = true; break;
                case "--settings": break;                                   // comportement par défaut
                case "--list-screens": ShowScreens(); return 0;
                case "--reset": Cleanup.RemoveStale(force: true); return 0;
                case "--quit": Signal(App.QuitEventName); return 0;
                case "--help": case "-h": case "/?": Info(Usage); return 0;
                default: Info($"Option inconnue : {a}\n\n{Usage}"); return 2;
            }
        }

        using var mutex = new Mutex(true, @"Local\EdgeBand.SingleInstance", out bool first);
        if (!first)
        {
            // Déjà lancé : on affiche la fenêtre Paramètres (ou le panneau) de l'instance en cours.
            if (!background)
            {
                AllowSetForegroundWindow(-1);
                if (!Signal(flyout ? App.FlyoutEventName : App.ShowEventName))
                    Info("EdgeBand est déjà lancé (icône dans la zone de notification).");
            }
            return 0;
        }

        var cfg = Config.Load(configPath);
        bool changed = false;
        foreach (var s in sizes)
        {
            if (s is not { } v) continue;
            if (!int.TryParse(v.Value, out int n) || n < 0) { Info($"Valeur invalide pour {v.Edge} : {v.Value}"); return 2; }
            cfg.Bands[v.Edge].Enabled = n > 0;
            if (n > 0) cfg.Bands[v.Edge].Size = n;
            changed = true;
        }
        if (monitor != null) { cfg.Monitor = monitor; changed = true; }
        if (cover != null) { cfg.CoverTaskbar = cover.Equals("on", StringComparison.OrdinalIgnoreCase) || cover == "1" || cover.Equals("true", StringComparison.OrdinalIgnoreCase); changed = true; }
        if (changed) { cfg.Normalize(); cfg.Save(); }

        Log.Write($"Démarrage v{Theme.Version}{(background ? " (arrière-plan)" : "")} : écran « {cfg.Monitor} », recouvrement {(cfg.CoverTaskbar ? "oui" : "non")}.");

        var app = new App(cfg, background);
        int code = app.Run();
        GC.KeepAlive(mutex);
        return code;
    }

    private static bool Signal(string name)
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(name);
            ev.Set();
            return true;
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }

    private static void ShowScreens()
    {
        var all = Monitors.GetAll();
        var target = Monitors.Resolve("auto", all);
        var sb = new StringBuilder("Écrans détectés (pixels physiques) :\n\n");
        foreach (var m in all)
        {
            sb.AppendLine($"{(m == target ? "► " : "   ")}{m.Label}\n      {m.DeviceName}  position {m.Bounds.Left},{m.Bounds.Top}");
            foreach (var tb in Taskbars.On(m)) sb.AppendLine($"      barre des tâches : {tb.Edge}, {tb.Thickness} px");
        }
        sb.AppendLine("\n► = écran choisi par « auto ».");
        sb.AppendLine("Dans la config, \"Monitor\" accepte le numéro, le nom \\\\.\\DISPLAYn ou le nom du moniteur.");
        Info(sb.ToString());
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static void Info(string text) =>
        System.Windows.MessageBox.Show(text, "EdgeBand", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
}

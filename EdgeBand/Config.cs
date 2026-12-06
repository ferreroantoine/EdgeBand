using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeBand;

public enum Edge { Left, Top, Right, Bottom }

public static class EdgeExt
{
    public static bool IsVertical(this Edge e) => e is Edge.Left or Edge.Right;

    public static string Label(this Edge e) => e switch
    {
        Edge.Left => "Gauche",
        Edge.Top => "Haut",
        Edge.Right => "Droite",
        _ => "Bas",
    };

    /// <summary>Code ABE_* de SHAppBarMessage.</summary>
    public static uint AppBarCode(this Edge e) => e switch
    {
        Edge.Left => 0,
        Edge.Top => 1,
        Edge.Right => 2,
        _ => 3,
    };

    public static readonly Edge[] All = { Edge.Left, Edge.Top, Edge.Right, Edge.Bottom };
}

public sealed class BandConfig
{
    public bool Enabled { get; set; }

    /// <summary>Épaisseur en pixels physiques : largeur (gauche / droite) ou hauteur (haut / bas).</summary>
    public int Size { get; set; }

    /// <summary>Widgets affichés dans la bande, dans l'ordre (identifiants de <see cref="WidgetCatalog"/>). Vide = noir uni.</summary>
    public List<string> Widgets { get; set; } = new();

    /// <summary>Ancienne clé (v2.0) : true = CPU / GPU / RAM. Lue pour migrer, jamais réécrite.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Dashboard { get; set; }
}

/// <summary>Réglages des widgets, communs à toutes les bandes.</summary>
public sealed class WidgetSettings
{
    /// <summary>Horloge : afficher les secondes.</summary>
    public bool ClockSeconds { get; set; } = true;

    /// <summary>Météo : ville cherchée sur Open-Meteo (vide = widget en attente de réglage).</summary>
    public string WeatherCity { get; set; } = "";

    /// <summary>Coordonnées de la ville, résolues automatiquement à partir de <see cref="WeatherCity"/>.</summary>
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }
    public string? WeatherPlace { get; set; }
}

public sealed class BandsConfig
{
    public BandConfig Left { get; set; } = new() { Enabled = true, Size = 360 };
    public BandConfig Top { get; set; } = new() { Size = 48 };
    public BandConfig Right { get; set; } = new() { Size = 360 };
    public BandConfig Bottom { get; set; } = new() { Size = 48 };

    public BandConfig this[Edge e] => e switch
    {
        Edge.Left => Left,
        Edge.Top => Top,
        Edge.Right => Right,
        _ => Bottom,
    };
}

public sealed class Config
{
    /// <summary>Interrupteur général : false = toutes les bandes en pause (zone de travail normale).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>"auto" (écran 2560x1440), numéro d'écran (1, 2…), "\\.\DISPLAYn" ou nom du moniteur.</summary>
    public string Monitor { get; set; } = "auto";

    /// <summary>Une bande par bord de l'écran, combinables.</summary>
    public BandsConfig Bands { get; set; } = new();

    /// <summary>
    /// true = les bandes passent par-dessus la barre des tâches Windows au lieu de s'arrêter au-dessus.
    /// Une bande du même côté que la barre des tâches la recouvre entièrement.
    /// </summary>
    public bool CoverTaskbar { get; set; } = false;

    /// <summary>La souris ne peut pas entrer dans les bandes (traverse vers l'écran voisin, sinon bloque).</summary>
    public bool BlockMouse { get; set; } = true;

    /// <summary>Réglages des widgets (horloge, météo…).</summary>
    public WidgetSettings WidgetSettings { get; set; } = new();

    /// <summary>Intervalle de rafraîchissement du tableau de bord (ms).</summary>
    public int RefreshMs { get; set; } = 1000;

    // --- Anciennes clés (v1) : lues pour migrer, jamais réécrites ---
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? Width { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? ShowDashboard { get; set; }

    public const int MinSize = 4;

    [JsonIgnore] public string FilePath { get; private set; } = "";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
    };

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EdgeBand");

    public static string LocalDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EdgeBand");

    /// <summary>
    /// Ordre : chemin explicite (--config) ; sinon EdgeBand.json à côté de l'exe (mode portable) ;
    /// sinon %APPDATA%\EdgeBand\config.json.
    /// </summary>
    public static Config Load(string? explicitPath)
    {
        string path = explicitPath ?? DefaultPath();
        Config cfg = new();
        try
        {
            if (File.Exists(path))
                cfg = JsonSerializer.Deserialize<Config>(File.ReadAllText(path), Json) ?? new Config();
        }
        catch (Exception ex) { Log.Write($"Config illisible ({path}) : {ex.Message} — valeurs par défaut utilisées."); }

        cfg.FilePath = path;
        bool migrated = cfg.Normalize();
        if (!File.Exists(path) || migrated) cfg.Save();
        return cfg;
    }

    private static string DefaultPath()
    {
        string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (exeDir != null)
        {
            string portable = Path.Combine(exeDir, "EdgeBand.json");
            if (File.Exists(portable)) return portable;
        }
        return Path.Combine(AppDataDir, "config.json");
    }

    /// <summary>Corrige les valeurs hors limites ; renvoie true si une ancienne config a été migrée.</summary>
    public bool Normalize()
    {
        bool migrated = false;
        Bands ??= new BandsConfig();
        if (Width is int w) { Bands.Left.Size = w; Bands.Left.Enabled = true; Width = null; migrated = true; }
        if (ShowDashboard is bool d) { Bands.Left.Dashboard = d; ShowDashboard = null; migrated = true; }
        WidgetSettings ??= new WidgetSettings();
        WidgetSettings.WeatherCity ??= "";

        foreach (var e in EdgeExt.All)
        {
            var b = Bands[e];
            b.Widgets ??= new List<string>();
            if (b.Dashboard is bool dash)
            {
                if (dash && b.Widgets.Count == 0) b.Widgets.AddRange(WidgetCatalog.LegacyDashboard);
                b.Dashboard = null;
                migrated = true;
            }
            b.Widgets = b.Widgets.Where(WidgetCatalog.Exists).Distinct().ToList();
            b.Size = Math.Clamp(b.Size <= 0 ? (e.IsVertical() ? 360 : 48) : b.Size, MinSize, 4000);
        }
        if (RefreshMs < 250) RefreshMs = 250;
        if (string.IsNullOrWhiteSpace(Monitor)) Monitor = "auto";
        return migrated;
    }

    /// <summary>Recopie les réglages d'une config rechargée depuis le disque.</summary>
    public void CopyFrom(Config other)
    {
        Enabled = other.Enabled;
        Monitor = other.Monitor;
        Bands = other.Bands;
        CoverTaskbar = other.CoverTaskbar;
        BlockMouse = other.BlockMouse;
        WidgetSettings = other.WidgetSettings;
        RefreshMs = other.RefreshMs;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) { Log.Write($"Impossible d'enregistrer la config : {ex.Message}"); }
    }
}

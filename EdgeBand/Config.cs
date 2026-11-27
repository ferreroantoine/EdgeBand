using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeBand;

public sealed class Config
{
    /// <summary>false = bande en pause (zone de travail normale) sans quitter l'app.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Largeur de la bande en pixels physiques.</summary>
    public int Width { get; set; } = 360;

    /// <summary>"auto" (écran 2560x1440), numéro d'écran (1, 2…), "\\.\DISPLAYn" ou nom du moniteur.</summary>
    public string Monitor { get; set; } = "auto";

    /// <summary>false = bande noire unie (mode 1) ; true = tableau de bord (mode 2).</summary>
    public bool ShowDashboard { get; set; } = false;

    /// <summary>
    /// true = la souris ne peut pas entrer dans la bande : elle la traverse s'il y a un écran
    /// de l'autre côté, sinon elle bloque au bord.
    /// </summary>
    public bool BlockMouse { get; set; } = true;

    /// <summary>Intervalle de rafraîchissement du tableau de bord (ms).</summary>
    public int RefreshMs { get; set; } = 1000;

    public const int MinWidth = 8;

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
        cfg.Normalize();
        if (!File.Exists(path)) cfg.Save();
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

    public void Normalize()
    {
        if (Width < MinWidth) Width = MinWidth;
        if (Width > 4000) Width = 4000;
        if (RefreshMs < 250) RefreshMs = 250;
        if (string.IsNullOrWhiteSpace(Monitor)) Monitor = "auto";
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

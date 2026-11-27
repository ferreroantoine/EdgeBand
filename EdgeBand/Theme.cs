using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace EdgeBand;

/// <summary>Thème Windows (clair / sombre, couleur d'accentuation) et effets DWM du panneau.</summary>
internal static class Theme
{
    /// <summary>Thème « système » (barre des tâches, zone de notification), pas celui des apps.</summary>
    public static bool SystemIsLight => ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme") == 1;

    public static bool AppsAreLight => ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme") != 0;

    public static Color Accent
    {
        get
        {
            int? abgr = ReadDword(@"Software\Microsoft\Windows\DWM", "AccentColor");
            if (abgr is int v)
                return Color.FromRgb((byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF));
            return Color.FromRgb(0x00, 0x67, 0xC0);
        }
    }

    public static bool SupportsBackdrop => Environment.OSVersion.Version.Build >= 22621;

    /// <summary>Remplit les ressources du panneau (DynamicResource dans le XAML).</summary>
    public static void Apply(ResourceDictionary r, bool light, bool translucent)
    {
        var accent = Accent;
        // Comme Windows 11 : accent éclairci en sombre, assombri en clair, pour le contraste.
        var a = light ? Mix(accent, Colors.Black, 0.18) : Mix(accent, Colors.White, 0.38);

        byte alpha = translucent ? (byte)(light ? 0xB8 : 0xC0) : (byte)0xFF;
        Set(r, "FlyBg", light ? Color.FromArgb(alpha, 0xF3, 0xF3, 0xF3) : Color.FromArgb(alpha, 0x22, 0x22, 0x22));
        Set(r, "FooterBg", light ? Color.FromArgb(0x60, 0xE6, 0xE6, 0xE6) : Color.FromArgb(0x60, 0x14, 0x14, 0x14));
        Set(r, "CardBg", light ? Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF));
        Set(r, "CardHover", light ? Color.FromArgb(0xE0, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        Set(r, "CardPressed", light ? Color.FromArgb(0x80, 0xF5, 0xF5, 0xF5) : Color.FromArgb(0x0A, 0xFF, 0xFF, 0xFF));
        Set(r, "Stroke", light ? Color.FromArgb(0x14, 0x00, 0x00, 0x00) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF));
        Set(r, "Fg", light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White);
        Set(r, "FgDim", light ? Color.FromRgb(0x60, 0x60, 0x60) : Color.FromRgb(0xA8, 0xA8, 0xA8));
        Set(r, "Track", light ? Color.FromArgb(0x72, 0x00, 0x00, 0x00) : Color.FromArgb(0x8B, 0xFF, 0xFF, 0xFF));
        Set(r, "Accent", a);
        Set(r, "AccentHover", Mix(a, light ? Colors.Black : Colors.White, 0.1));
        Set(r, "AccentFg", light ? Colors.White : Color.FromRgb(0x10, 0x10, 0x10));
        Set(r, "KnobOff", light ? Color.FromRgb(0x5C, 0x5C, 0x5C) : Color.FromRgb(0xCF, 0xCF, 0xCF));
        Set(r, "ThumbOuter", light ? Colors.White : Color.FromRgb(0x45, 0x45, 0x45));
        Set(r, "InputBg", light ? Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF));
        // Fond de la fenêtre Paramètres : transparent sur Mica, sinon couleur pleine.
        Set(r, "WinBg", translucent ? Colors.Transparent : light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20));
        Set(r, "PreviewScreen", light ? Color.FromRgb(0xDC, 0xE6, 0xF2) : Color.FromRgb(0x2B, 0x33, 0x3E));
        Set(r, "PreviewTaskbar", light ? Color.FromRgb(0xA9, 0xB1, 0xBA) : Color.FromRgb(0x4A, 0x4F, 0x56));
        Set(r, "PreviewBand", Color.FromArgb(0xF0, 0x0A, 0x0A, 0x0C));
    }

    /// <summary>Mica (fenêtre Paramètres) : fond système, thème des applications.</summary>
    public static bool ApplyMica(IntPtr hwnd, bool light) => ApplyWindowEffects(hwnd, light, backdrop: 2, round: false);

    /// <summary>Coins arrondis, mode sombre de la bordure et fond acrylique (Windows 11 22H2+).</summary>
    /// <param name="backdrop">2 = Mica, 3 = acrylique (DWMSBT_*).</param>
    public static bool ApplyWindowEffects(IntPtr hwnd, bool light, int backdrop = 3, bool round = true)
    {
        try
        {
            int dark = light ? 0 : 1;
            DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
            if (round)
            {
                int corner = 2;                  // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corner, sizeof(int));
            }
            if (!SupportsBackdrop) return false;
            var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);
            return DwmSetWindowAttribute(hwnd, 38 /* DWMWA_SYSTEMBACKDROP_TYPE */, ref backdrop, sizeof(int)) == 0;
        }
        catch { return false; }
    }

    /// <summary>Icône de l'application (ressource intégrée), à la taille la plus proche.</summary>
    public static System.Windows.Media.ImageSource? AppIcon(int size)
    {
        try
        {
            using var s = typeof(Theme).Assembly.GetManifestResourceStream("EdgeBand.ico");
            if (s == null) return null;
            var dec = new System.Windows.Media.Imaging.IconBitmapDecoder(s,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            System.Windows.Media.Imaging.BitmapFrame best = dec.Frames[0];
            foreach (var f in dec.Frames)
                if (Math.Abs(f.PixelWidth - size) < Math.Abs(best.PixelWidth - size)) best = f;
            return best;
        }
        catch { return null; }
    }

    public static string Version
    {
        get
        {
            var v = typeof(Theme).Assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                is [System.Reflection.AssemblyInformationalVersionAttribute a, ..] ? a.InformationalVersion : "2.0.0";
            int plus = v.IndexOf('+');
            return plus > 0 ? v[..plus] : v;
        }
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static void Set(ResourceDictionary r, string key, Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        r[key] = brush;
    }

    private static int? ReadDword(string key, string name)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(key);
            return k?.GetValue(name) is int v ? v : null;
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
}

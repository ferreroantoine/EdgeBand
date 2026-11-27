using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace EdgeBand;

/// <summary>
/// Icône de la zone de notification (glyphe monochrome qui suit le thème de la barre des tâches).
/// Clic gauche : panneau rapide. Clic droit : menu complet.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private static readonly int[] PresetWidths = { 200, 240, 300, 360, 420, 480 };

    private readonly App _app;
    private readonly Config _cfg;
    private readonly BandWindow _band;
    private readonly WF.NotifyIcon _icon;
    private readonly WF.ContextMenuStrip _menu;
    private Icon? _iconImage;
    private FlyoutWindow? _flyout;
    private DateTime _flyoutClosedAt;

    public TrayIcon(App app, Config cfg, BandWindow band)
    {
        _app = app; _cfg = cfg; _band = band;
        _menu = new WF.ContextMenuStrip();
        _menu.Opening += (_, _) => BuildMenu();
        BuildMenu();

        _icon = new WF.NotifyIcon
        {
            Text = "EdgeBand",
            ContextMenuStrip = _menu,
        };
        RefreshIcon();
        _icon.Visible = true;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Left) ToggleFlyout();
        };

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    // ---------- Panneau rapide ----------

    private void ToggleFlyout()
    {
        if (_flyout != null) { _flyout.CloseNow(); return; }
        // Le clic sur l'icône a déjà fermé le panneau (perte de focus) : ne pas le rouvrir aussitôt.
        if ((DateTime.UtcNow - _flyoutClosedAt).TotalMilliseconds < 350) return;

        Native.GetCursorPos(out var anchor);
        _flyout = new FlyoutWindow(_app, _cfg, _band);
        _flyout.Closed += (_, _) => { _flyout = null; _flyoutClosedAt = DateTime.UtcNow; };
        _flyout.ShowNear(anchor);
    }

    /// <summary>Ouvre le panneau ancré sur la barre des tâches principale (lancement depuis le menu Démarrer…).</summary>
    public void ShowFlyoutNearTray()
    {
        if (_flyout != null) { _flyout.Activate(); return; }
        var anchor = new Native.POINT(0, 0);
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && GetWindowRect(tray, out var r))
            anchor = new Native.POINT(r.Right - 4, r.Bottom - 4);
        else
            Native.GetCursorPos(out anchor);
        _flyout = new FlyoutWindow(_app, _cfg, _band);
        _flyout.Closed += (_, _) => { _flyout = null; _flyoutClosedAt = DateTime.UtcNow; };
        _flyout.ShowNear(anchor);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string? title);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Native.RECT rect);

    // ---------- Menu clic droit ----------

    private void BuildMenu()
    {
        _menu.Items.Clear();

        var settings = new WF.ToolStripMenuItem("Réglages rapides…") { Font = new Font(_menu.Font, FontStyle.Bold) };
        settings.Click += (_, _) => _band.Dispatcher.BeginInvoke(ToggleFlyout);
        _menu.Items.Add(settings);
        _menu.Items.Add(new WF.ToolStripSeparator());

        var enabled = new WF.ToolStripMenuItem("Bande active") { Checked = _cfg.Enabled };
        enabled.Click += (_, _) => { _band.SetEnabled(!_cfg.Enabled); _cfg.Save(); };
        _menu.Items.Add(enabled);

        var content = new WF.ToolStripMenuItem("Afficher le tableau de bord (CPU / GPU / RAM)") { Checked = _cfg.ShowDashboard };
        content.Click += (_, _) => { _band.SetDashboardVisible(!_cfg.ShowDashboard); _cfg.Save(); };
        _menu.Items.Add(content);

        var mouse = new WF.ToolStripMenuItem("Bloquer la souris (traverse vers l'écran voisin)") { Checked = _cfg.BlockMouse };
        mouse.Click += (_, _) => { _band.SetBlockMouse(!_cfg.BlockMouse); _cfg.Save(); };
        _menu.Items.Add(mouse);

        // --- Largeur ---
        var widthMenu = new WF.ToolStripMenuItem($"Largeur : {_cfg.Width} px");
        foreach (int w in PresetWidths)
        {
            int width = w;
            var item = new WF.ToolStripMenuItem($"{w} px") { Checked = _cfg.Width == w };
            item.Click += (_, _) => { _band.ApplyWidth(width); _cfg.Save(); };
            widthMenu.DropDownItems.Add(item);
        }
        widthMenu.DropDownItems.Add(new WF.ToolStripSeparator());
        var custom = new WF.ToolStripMenuItem("Personnalisée…");
        custom.Click += (_, _) =>
        {
            int? w = WidthDialog.Ask(_cfg.Width, Config.MinWidth, _band.MaxBandWidth);
            if (w.HasValue) { _band.ApplyWidth(w.Value); _cfg.Save(); }
        };
        widthMenu.DropDownItems.Add(custom);
        _menu.Items.Add(widthMenu);

        // --- Écran ---
        var screenMenu = new WF.ToolStripMenuItem("Écran");
        var all = Monitors.GetAll();
        bool isAuto = _cfg.Monitor.Equals("auto", StringComparison.OrdinalIgnoreCase);
        var autoItem = new WF.ToolStripMenuItem("Automatique (écran 2560×1440)") { Checked = isAuto };
        autoItem.Click += (_, _) => SetMonitor("auto");
        screenMenu.DropDownItems.Add(autoItem);
        screenMenu.DropDownItems.Add(new WF.ToolStripSeparator());
        foreach (var m in all)
        {
            string id = Monitors.StableId(m, all);
            bool current = _band.CurrentMonitor?.DeviceName == m.DeviceName;
            var item = new WF.ToolStripMenuItem(m.Label)
            {
                Checked = !isAuto && current,
                Font = current ? new Font(_menu.Font, FontStyle.Bold) : _menu.Font,
            };
            item.Click += (_, _) => SetMonitor(id);
            screenMenu.DropDownItems.Add(item);
        }
        _menu.Items.Add(screenMenu);

        _menu.Items.Add(new WF.ToolStripSeparator());

        bool autostart = false;
        try { autostart = Autostart.IsEnabled; } catch { }
        var startup = new WF.ToolStripMenuItem("Démarrer avec Windows") { Checked = autostart };
        startup.Click += (_, _) =>
        {
            try { Autostart.Set(!autostart); }
            catch (Exception ex) { WF.MessageBox.Show("Impossible de modifier le démarrage automatique :\n" + ex.Message, "EdgeBand"); }
        };
        _menu.Items.Add(startup);

        var openCfg = new WF.ToolStripMenuItem("Ouvrir le fichier de configuration");
        openCfg.Click += (_, _) => OpenConfigFile(_cfg);
        _menu.Items.Add(openCfg);

        var reload = new WF.ToolStripMenuItem("Recharger la configuration");
        reload.Click += (_, _) => ReloadConfig();
        _menu.Items.Add(reload);

        _menu.Items.Add(new WF.ToolStripSeparator());

        var quit = new WF.ToolStripMenuItem("Quitter (restaure la zone de travail)");
        quit.Click += (_, _) => _app.Quit();
        _menu.Items.Add(quit);
    }

    public static void OpenConfigFile(Config cfg)
    {
        cfg.Save();
        try { Process.Start(new ProcessStartInfo(cfg.FilePath) { UseShellExecute = true })?.Dispose(); }
        catch { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{cfg.FilePath}\""))?.Dispose(); }
    }

    private void SetMonitor(string spec)
    {
        _band.ApplyMonitor(spec);
        _cfg.Save();
    }

    private void ReloadConfig()
    {
        var fresh = Config.Load(_cfg.FilePath);
        bool monitorChanged = !fresh.Monitor.Equals(_cfg.Monitor, StringComparison.OrdinalIgnoreCase);
        _cfg.Width = fresh.Width;
        _cfg.RefreshMs = fresh.RefreshMs;
        _cfg.Monitor = fresh.Monitor;
        _cfg.Enabled = fresh.Enabled;
        if (monitorChanged) _band.ApplyMonitor(fresh.Monitor); else _band.Dock();
        if (fresh.ShowDashboard != _cfg.ShowDashboard) _band.SetDashboardVisible(fresh.ShowDashboard);
        _band.SetBlockMouse(fresh.BlockMouse);
    }

    // ---------- Icône ----------

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color)
            _band.Dispatcher.BeginInvoke(RefreshIcon);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => _band.Dispatcher.BeginInvoke(RefreshIcon);

    private void RefreshIcon()
    {
        var old = _iconImage;
        _iconImage = CreateGlyphIcon(Theme.SystemIsLight);
        _icon.Icon = _iconImage;
        old?.Dispose();
    }

    /// <summary>
    /// Glyphe monochrome (blanc sur barre sombre, noir sur barre claire) : un écran dont le bord
    /// gauche est plein. Dessiné au pixel près à la taille réelle de l'icône (DPI).
    /// </summary>
    private static Icon CreateGlyphIcon(bool lightTaskbar)
    {
        int s = Math.Max(16, WF.SystemInformation.SmallIconSize.Width);
        double k = s / 16.0;
        int R(double v) => (int)Math.Round(v * k);
        var color = lightTaskbar ? Color.FromArgb(255, 28, 28, 28) : Color.White;

        using var bmp = new Bitmap(s, s);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(color);
            int stroke = Math.Max(1, R(1.15));

            // Cadre de l'écran
            int left = 0, top = R(2), right = s, bottom = R(12);
            g.FillRectangle(brush, left, top, right - left, stroke);                   // haut
            g.FillRectangle(brush, left, bottom - stroke, right - left, stroke);       // bas
            g.FillRectangle(brush, left, top, stroke, bottom - top);                   // gauche
            g.FillRectangle(brush, right - stroke, top, stroke, bottom - top);         // droite

            // Bande condamnée : remplie
            int bandW = Math.Max(2, R(5));
            g.FillRectangle(brush, left, top, bandW, bottom - top);

            // Pied
            int footW = Math.Max(2, R(3)), baseW = Math.Max(4, R(8));
            g.FillRectangle(brush, (s - footW) / 2, bottom, footW, Math.Max(1, R(1.5)));
            g.FillRectangle(brush, (s - baseW) / 2, Math.Min(s - stroke, bottom + Math.Max(1, R(1.5))), baseW, stroke);
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        return icon;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _flyout?.CloseNow();
        _icon.Visible = false;
        _icon.Dispose();
        _menu.Dispose();
        _iconImage?.Dispose();
    }
}

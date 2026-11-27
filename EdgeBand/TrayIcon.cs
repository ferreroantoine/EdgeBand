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
/// Clic gauche : panneau rapide. Clic droit : menu.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly BandManager _m;
    private readonly WF.NotifyIcon _icon;
    private readonly WF.ContextMenuStrip _menu;
    private Icon? _iconImage;
    private FlyoutWindow? _flyout;
    private DateTime _flyoutClosedAt;

    public TrayIcon(App app, BandManager m)
    {
        _app = app; _m = m;
        _menu = new WF.ContextMenuStrip();
        _menu.Opening += (_, _) => BuildMenu();
        BuildMenu();

        _icon = new WF.NotifyIcon { Text = "EdgeBand", ContextMenuStrip = _menu };
        RefreshIcon();
        _icon.Visible = true;
        _icon.MouseUp += (_, e) => { if (e.Button == WF.MouseButtons.Left) ToggleFlyout(); };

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
        ShowFlyout(anchor);
    }

    /// <summary>Ouvre le panneau ancré sur la barre des tâches principale.</summary>
    public void ShowFlyoutNearTray()
    {
        if (_flyout != null) { _flyout.Activate(); return; }
        var anchor = new Native.POINT(0, 0);
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && Native.GetWindowRect(tray, out var r)) anchor = new Native.POINT(r.Right - 4, r.Bottom - 4);
        else Native.GetCursorPos(out anchor);
        ShowFlyout(anchor);
    }

    private void ShowFlyout(Native.POINT anchor)
    {
        _flyout = new FlyoutWindow(_app, _m);
        _flyout.Closed += (_, _) => { _flyout = null; _flyoutClosedAt = DateTime.UtcNow; };
        _flyout.ShowNear(anchor);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string? title);

    // ---------- Menu clic droit ----------

    private void BuildMenu()
    {
        _menu.Items.Clear();
        var c = _m.Config;

        var quick = new WF.ToolStripMenuItem("Réglages rapides") { Font = new Font(_menu.Font, FontStyle.Bold) };
        quick.Click += (_, _) => _app.Dispatcher.BeginInvoke(ToggleFlyout);
        _menu.Items.Add(quick);
        var settings = new WF.ToolStripMenuItem("Paramètres…");
        settings.Click += (_, _) => _app.Dispatcher.BeginInvoke(_app.OpenSettings);
        _menu.Items.Add(settings);
        _menu.Items.Add(new WF.ToolStripSeparator());

        var enabled = new WF.ToolStripMenuItem("Bandes actives") { Checked = c.Enabled };
        enabled.Click += (_, _) => _m.SetEnabled(!c.Enabled);
        _menu.Items.Add(enabled);

        var edges = new WF.ToolStripMenuItem("Bords");
        foreach (var e in EdgeExt.All)
        {
            Edge edge = e;
            var bc = c.Bands[e];
            var item = new WF.ToolStripMenuItem($"{e.Label()} ({bc.Size} px)") { Checked = bc.Enabled };
            item.Click += (_, _) => _m.SetEdgeEnabled(edge, !c.Bands[edge].Enabled);
            edges.DropDownItems.Add(item);
        }
        _menu.Items.Add(edges);

        var cover = new WF.ToolStripMenuItem("Recouvrir la barre des tâches") { Checked = c.CoverTaskbar };
        cover.Click += (_, _) => _m.SetCoverTaskbar(!c.CoverTaskbar);
        _menu.Items.Add(cover);

        var mouse = new WF.ToolStripMenuItem("Bloquer la souris") { Checked = c.BlockMouse };
        mouse.Click += (_, _) => _m.SetBlockMouse(!c.BlockMouse);
        _menu.Items.Add(mouse);

        var screenMenu = new WF.ToolStripMenuItem("Écran");
        var all = Monitors.GetAll();
        bool isAuto = c.Monitor.Equals("auto", StringComparison.OrdinalIgnoreCase);
        var autoItem = new WF.ToolStripMenuItem("Automatique (écran 2560×1440)") { Checked = isAuto };
        autoItem.Click += (_, _) => _m.SetMonitor("auto");
        screenMenu.DropDownItems.Add(autoItem);
        screenMenu.DropDownItems.Add(new WF.ToolStripSeparator());
        foreach (var mon in all)
        {
            string id = Monitors.StableId(mon, all);
            bool current = _m.CurrentMonitor?.DeviceName == mon.DeviceName;
            var item = new WF.ToolStripMenuItem(mon.Label)
            {
                Checked = !isAuto && current,
                Font = current ? new Font(_menu.Font, FontStyle.Bold) : _menu.Font,
            };
            item.Click += (_, _) => _m.SetMonitor(id);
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

    // ---------- Icône ----------

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Color)
            _app.Dispatcher.BeginInvoke(RefreshIcon);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => _app.Dispatcher.BeginInvoke(RefreshIcon);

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
            int left = 0, top = R(2), right = s, bottom = R(12);
            g.FillRectangle(brush, left, top, right - left, stroke);
            g.FillRectangle(brush, left, bottom - stroke, right - left, stroke);
            g.FillRectangle(brush, left, top, stroke, bottom - top);
            g.FillRectangle(brush, right - stroke, top, stroke, bottom - top);
            g.FillRectangle(brush, left, top, Math.Max(2, R(5)), bottom - top);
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

using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace EdgeBand;

/// <summary>Réglage d'une bande (bord) : activation, épaisseur au curseur ou au pixel près, tableau de bord.</summary>
internal sealed class EdgeEditor
{
    public Border Element { get; }
    public Edge Edge { get; }

    private readonly BandManager _m;
    private readonly bool _compact;
    private readonly CheckBox? _switch;
    private readonly CheckBox? _dash;
    private readonly Slider _slider;
    private readonly TextBox _box;
    private readonly FrameworkElement _body;
    private readonly TextBlock _sub;
    private readonly DispatcherTimer _timer;
    private bool _loading;

    public static string GlyphOf(Edge e) => e switch
    {
        Edge.Left => "",
        Edge.Top => "",
        Edge.Right => "",
        _ => "",
    };

    public EdgeEditor(FrameworkElement res, BandManager m, Edge edge, bool compact)
    {
        _m = m; Edge = edge; _compact = compact;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) };
        _timer.Tick += (_, _) => { _timer.Stop(); _m.SetSize(Edge, (int)_slider!.Value); };

        var card = new Border { Style = (Style)res.FindResource("Card"), Padding = new Thickness(14, 10, 14, compact ? 4 : 10) };
        var stack = new StackPanel();
        card.Child = stack;

        // En-tête : icône, nom, (valeur), (interrupteur)
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Style = (Style)res.FindResource("Glyph"), Text = GlyphOf(edge) });
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = compact ? $"Bande {edge.Label().ToLowerInvariant()}" : edge.Label() });
        _sub = new TextBlock { Style = (Style)res.FindResource("Dim") };
        titles.Children.Add(_sub);
        Grid.SetColumn(titles, 1);
        head.Children.Add(titles);

        _box = new TextBox { Style = (Style)res.FindResource("NumberBox") };
        var boxHost = new Border
        {
            CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Padding = new Thickness(6, 2, 6, 2),
            VerticalAlignment = VerticalAlignment.Center,
        };
        boxHost.SetResourceReference(Border.BackgroundProperty, "InputBg");
        boxHost.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        var boxLine = new StackPanel { Orientation = Orientation.Horizontal };
        boxLine.Children.Add(_box);
        boxLine.Children.Add(new TextBlock { Text = " px", Style = (Style)res.FindResource("Dim"), VerticalAlignment = VerticalAlignment.Center });
        boxHost.Child = boxLine;

        _slider = new Slider
        {
            Style = (Style)res.FindResource("Fluent"),
            Minimum = Config.MinSize, TickFrequency = 1, IsSnapToTickEnabled = true,
            SmallChange = 1, LargeChange = 10, Margin = new Thickness(0, 4, 0, 0),
        };

        if (compact)
        {
            Grid.SetColumn(boxHost, 2);
            head.Children.Add(boxHost);
            stack.Children.Add(head);
            stack.Children.Add(_slider);
            _body = _slider;
        }
        else
        {
            _switch = new CheckBox { Style = (Style)res.FindResource("Switch"), Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(_switch, 2);
            head.Children.Add(_switch);
            stack.Children.Add(head);

            var body = new StackPanel { Margin = new Thickness(28, 8, 0, 0) };
            var sizeRow = new Grid();
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sizeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sizeRow.Children.Add(_slider);
            boxHost.Margin = new Thickness(12, 0, 0, 0);
            Grid.SetColumn(boxHost, 1);
            sizeRow.Children.Add(boxHost);
            body.Children.Add(sizeRow);

            var dashRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            dashRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dashRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dashRow.Children.Add(new TextBlock { Text = "Afficher le tableau de bord CPU / GPU / RAM", FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
            _dash = new CheckBox { Style = (Style)res.FindResource("Switch") };
            Grid.SetColumn(_dash, 1);
            dashRow.Children.Add(_dash);
            body.Children.Add(dashRow);

            stack.Children.Add(body);
            _body = body;

            _switch.Click += (_, _) => _m.SetEdgeEnabled(Edge, _switch.IsChecked == true);
            _dash.Click += (_, _) => _m.SetDashboard(Edge, _dash.IsChecked == true);
        }

        _slider.ValueChanged += (_, e) =>
        {
            if (_loading) return;
            _box.Text = ((int)e.NewValue).ToString(CultureInfo.InvariantCulture);
            _timer.Stop();
            _timer.Start();                      // application en direct, légèrement temporisée
        };
        _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        _box.PreviewKeyDown += (_, e) =>
        {
            // Flèches haut / bas : ±1 px (Maj : ±10).
            if (e.Key is not (Key.Up or Key.Down)) return;
            int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
            int cur = int.TryParse(_box.Text, out int v) ? v : _m.Config.Bands[Edge].Size;
            Apply(cur + (e.Key == Key.Up ? step : -step));
            _box.SelectAll();
            e.Handled = true;
        };
        _box.LostKeyboardFocus += (_, _) => Commit();
        _box.GotKeyboardFocus += (_, _) => _box.SelectAll();

        Element = card;
        Refresh();
    }

    /// <summary>Le curseur est en cours d'utilisation : ne pas l'écraser pendant un rafraîchissement.</summary>
    public bool IsEditing => _timer.IsEnabled || _box.IsKeyboardFocusWithin || Mouse.LeftButton == MouseButtonState.Pressed && _slider.IsMouseOver;

    public void FlushPending()
    {
        if (!_timer.IsEnabled) return;
        _timer.Stop();
        _m.SetSize(Edge, (int)_slider.Value);
    }

    public void Refresh()
    {
        if (IsEditing) return;
        _loading = true;
        var bc = _m.Config.Bands[Edge];
        int max = Math.Max(Config.MinSize + 1, _m.MaxSize(Edge));
        _slider.Maximum = max;
        _slider.Value = Math.Clamp(bc.Size, Config.MinSize, max);
        _box.Text = bc.Size.ToString(CultureInfo.InvariantCulture);
        _sub.Text = Edge.IsVertical() ? "Largeur de la bande" : "Hauteur de la bande";
        if (_switch != null)
        {
            _switch.IsChecked = bc.Enabled;
            _body.Visibility = bc.Enabled ? Visibility.Visible : Visibility.Collapsed;
            _sub.Text = bc.Enabled
                ? $"{(Edge.IsVertical() ? "Verticale" : "Horizontale")} · {bc.Size} px{(bc.Dashboard ? " · tableau de bord" : "")}"
                : "Désactivée";
        }
        if (_dash != null) _dash.IsChecked = bc.Dashboard;
        _loading = false;
    }

    private void Commit()
    {
        if (int.TryParse(_box.Text.Trim(), out int v)) Apply(v);
        else _box.Text = _m.Config.Bands[Edge].Size.ToString(CultureInfo.InvariantCulture);
    }

    private void Apply(int size)
    {
        size = Math.Clamp(size, Config.MinSize, Math.Max(Config.MinSize, _m.MaxSize(Edge)));
        _loading = true;
        _box.Text = size.ToString(CultureInfo.InvariantCulture);
        _slider.Value = Math.Clamp(size, _slider.Minimum, _slider.Maximum);
        _loading = false;
        _timer.Stop();
        _m.SetSize(Edge, size);
    }
}

internal static class UiHelpers
{
    /// <summary>Pastilles « Automatique / 1 · H32S17 / 2 · … » pour choisir l'écran.</summary>
    public static void BuildMonitorPills(Panel panel, FrameworkElement res, BandManager m, string group)
    {
        panel.Children.Clear();
        var all = Monitors.GetAll();
        bool auto = m.Config.Monitor.Equals("auto", StringComparison.OrdinalIgnoreCase);
        var style = (Style)res.FindResource("Pill");

        RadioButton Pill(string text, string tip, bool on, string id)
        {
            var rb = new RadioButton { Content = text, ToolTip = tip, GroupName = group, IsChecked = on, Style = style };
            rb.Checked += (_, _) => { if (!m.Config.Monitor.Equals(id, StringComparison.OrdinalIgnoreCase)) m.SetMonitor(id); };
            return rb;
        }

        panel.Children.Add(Pill("Automatique", "Écran 2560×1440 (le plus grand s'il y en a plusieurs)", auto, "auto"));
        foreach (var mon in all)
        {
            string id = Monitors.StableId(mon, all);
            string name = string.IsNullOrWhiteSpace(mon.FriendlyName) ? mon.DeviceName : mon.FriendlyName;
            bool current = !auto && m.CurrentMonitor?.DeviceName == mon.DeviceName;
            panel.Children.Add(Pill($"{mon.Number} · {name}", mon.Label, current, id));
        }
    }

    public static string Status(BandManager m)
    {
        if (!m.Config.Enabled) return "En pause : zone de travail normale";
        var mon = m.CurrentMonitor;
        if (mon == null) return "Écran introuvable";
        string where = string.IsNullOrWhiteSpace(mon.FriendlyName) ? mon.DeviceName : mon.FriendlyName;
        var parts = m.CurrentPlans.Select(p => $"{p.Edge.Label().ToLowerInvariant()} {m.Config.Bands[p.Edge].Size}").ToList();
        return parts.Count == 0 ? $"Aucune bande · {where}" : $"{string.Join(", ", parts)} px · {where}";
    }
}

/// <summary>Aperçu de l'écran cible : barre des tâches et bandes, à l'échelle.</summary>
internal sealed class ScreenPreview : FrameworkElement
{
    private readonly BandManager _m;

    public ScreenPreview(BandManager m)
    {
        _m = m;
        Height = 190;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var mon = _m.CurrentMonitor;
        double mw = mon?.Bounds.Width ?? 2560, mh = mon?.Bounds.Height ?? 1440;
        double availW = ActualWidth, availH = ActualHeight - 14;
        if (availW <= 0 || availH <= 0) return;

        double scale = Math.Min(availW / mw, availH / mh);
        double w = mw * scale, h = mh * scale;
        double ox = (availW - w) / 2, oy = 0;

        Brush B(string key, Color fallback) => TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);
        var screen = B("PreviewScreen", Colors.SteelBlue);
        var taskbar = B("PreviewTaskbar", Colors.Gray);
        var band = B("PreviewBand", Colors.Black);
        var accent = B("Accent", Colors.DodgerBlue);
        var stroke = B("Stroke", Colors.Gray);
        var fg = B("Fg", Colors.White);

        // Cadre + pied
        dc.DrawRoundedRectangle(screen, new Pen(stroke, 1), new Rect(ox - 3, oy - 3, w + 6, h + 6), 5, 5);
        dc.DrawRectangle(stroke, null, new Rect(ox + w / 2 - 10, oy + h + 3, 20, 6));
        dc.DrawRoundedRectangle(stroke, null, new Rect(ox + w / 2 - 34, oy + h + 9, 68, 3), 1.5, 1.5);

        if (mon == null) return;
        Rect Map(Native.RECT r) => new(ox + (r.Left - mon.Bounds.Left) * scale, oy + (r.Top - mon.Bounds.Top) * scale,
                                       Math.Max(1, r.Width * scale), Math.Max(1, r.Height * scale));

        foreach (var tb in _m.CurrentTaskbars) dc.DrawRectangle(taskbar, null, Map(tb.Rect));

        var typeface = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var p in _m.CurrentPlans)
        {
            var r = Map(p.Window);
            dc.DrawRectangle(band, new Pen(accent, 1.5), r);
            string label = $"{_m.Config.Bands[p.Edge].Size} px";
            var ft = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 11, fg, dpi);
            if (ft.Width + 6 <= r.Width && ft.Height + 4 <= r.Height)
                dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2, r.Y + (r.Height - ft.Height) / 2));
            else if (p.Edge.IsVertical() && ft.Width + 6 <= r.Height && ft.Height + 2 <= r.Width)
            {
                dc.PushTransform(new RotateTransform(-90, r.X + r.Width / 2, r.Y + r.Height / 2));
                dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2, r.Y + (r.Height - ft.Height) / 2));
                dc.Pop();
            }
        }
    }
}

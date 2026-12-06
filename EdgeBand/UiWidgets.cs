using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EdgeBand;

/// <summary>
/// Liste des widgets d'une bande dans les Paramètres : ordre (↑ / ↓), retrait (✕) et
/// bouton « Ajouter un widget » avec le catalogue.
/// </summary>
internal sealed class WidgetListEditor
{
    public FrameworkElement Element { get; }

    private readonly FrameworkElement _res;
    private readonly BandManager _m;
    private readonly Edge _edge;
    private readonly StackPanel _list = new();
    private readonly Button _add;
    private readonly Popup _popup;
    private readonly StackPanel _menu = new() { Margin = new Thickness(4) };
    private string _shown = "\0";

    public WidgetListEditor(FrameworkElement res, BandManager m, Edge edge)
    {
        _res = res; _m = m; _edge = edge;

        var root = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock { Text = "Widgets", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        _add = new Button { Style = (Style)res.FindResource("Standard") };
        var addContent = new StackPanel { Orientation = Orientation.Horizontal };
        addContent.Children.Add(new TextBlock { FontFamily = (FontFamily)res.FindResource("Icons"), FontSize = 12, Text = "", VerticalAlignment = VerticalAlignment.Center });
        addContent.Children.Add(new TextBlock { Text = "Ajouter un widget", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        _add.Content = addContent;
        Grid.SetColumn(_add, 1);
        head.Children.Add(_add);
        root.Children.Add(head);

        _list.Margin = new Thickness(0, 6, 0, 0);
        root.Children.Add(_list);

        // Menu du catalogue : une Popup (le ContextMenu WPF par défaut ne suit pas le thème Windows 11).
        bool light = Theme.AppsAreLight;
        var menuBorder = new Border
        {
            Child = _menu, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(light ? Color.FromRgb(0xF9, 0xF9, 0xF9) : Color.FromRgb(0x2C, 0x2C, 0x2C)),
            BorderBrush = new SolidColorBrush(light ? Color.FromArgb(0x24, 0, 0, 0) : Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)),
            MinWidth = 320, Margin = new Thickness(0, 0, 8, 8),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 4, Opacity = 0.3 },
        };
        _popup = new Popup
        {
            Child = menuBorder, PlacementTarget = _add, Placement = PlacementMode.Bottom,
            StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade,
        };
        root.Children.Add(_popup);          // dans l'arbre : les ressources du thème s'appliquent
        _add.Click += (_, _) => { BuildMenu(); _popup.IsOpen = true; };

        Element = root;
        Refresh();
    }

    private List<string> Current => _m.Config.Bands[_edge].Widgets;

    public void Refresh()
    {
        string key = string.Join(",", Current);
        if (key == _shown) return;          // évite de reconstruire pendant un clic
        _shown = key;

        _list.Children.Clear();
        var ids = Current.ToList();
        if (ids.Count == 0)
        {
            _list.Children.Add(new TextBlock
            {
                Style = (Style)_res.FindResource("Dim"), Margin = new Thickness(2, 2, 0, 2), TextWrapping = TextWrapping.Wrap,
                Text = "Aucun widget : la bande reste noire.",
            });
        }
        for (int i = 0; i < ids.Count; i++)
        {
            var info = WidgetCatalog.Find(ids[i]);
            if (info != null) _list.Children.Add(Row(info, i, ids.Count));
        }
        _add.IsEnabled = ids.Count < WidgetCatalog.All.Count;
    }

    private FrameworkElement Row(WidgetInfo info, int index, int count)
    {
        var row = new Border
        {
            CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 4, 4, 4), Margin = new Thickness(0, 0, 0, 3),
            BorderThickness = new Thickness(1),
        };
        row.SetResourceReference(Border.BackgroundProperty, "InputBg");
        row.SetResourceReference(Border.BorderBrushProperty, "Stroke");

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new TextBlock { Style = (Style)_res.FindResource("Glyph"), FontSize = 14, Text = info.Glyph });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(new TextBlock { Text = info.Name, FontSize = 13 });
        names.Children.Add(new TextBlock { Text = info.Description, Style = (Style)_res.FindResource("Dim"), TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetColumn(names, 1);
        g.Children.Add(names);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(IconButton("", "Monter", index > 0, () => Move(index, -1)));
        buttons.Children.Add(IconButton("", "Descendre", index < count - 1, () => Move(index, +1)));
        buttons.Children.Add(IconButton("", "Retirer", true, () => Remove(index)));
        Grid.SetColumn(buttons, 2);
        g.Children.Add(buttons);
        row.Child = g;
        return row;
    }

    private Button IconButton(string glyph, string tip, bool enabled, Action click)
    {
        var b = new Button
        {
            Style = (Style)_res.FindResource("Subtle"), ToolTip = tip, IsEnabled = enabled,
            Content = new TextBlock { FontFamily = (FontFamily)_res.FindResource("Icons"), FontSize = 12, Text = glyph },
            Opacity = enabled ? 1 : 0.3,
        };
        b.Click += (_, _) => click();
        return b;
    }

    private void BuildMenu()
    {
        _menu.Children.Clear();
        foreach (var info in WidgetCatalog.All.Where(w => !Current.Contains(w.Id)))
        {
            var item = new Button { Style = (Style)_res.FindResource("Subtle"), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new TextBlock { Style = (Style)_res.FindResource("Glyph"), FontSize = 14, Text = info.Glyph });
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = info.Name, FontSize = 13 });
            t.Children.Add(new TextBlock { Text = info.Description, Style = (Style)_res.FindResource("Dim") });
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            item.Content = g;
            item.Click += (_, _) => { _popup.IsOpen = false; Apply(Current.Append(info.Id)); };
            _menu.Children.Add(item);
        }
    }

    private void Move(int index, int delta)
    {
        var l = Current.ToList();
        int j = index + delta;
        if (j < 0 || j >= l.Count) return;
        (l[index], l[j]) = (l[j], l[index]);
        Apply(l);
    }

    private void Remove(int index)
    {
        var l = Current.ToList();
        if (index < l.Count) l.RemoveAt(index);
        Apply(l);
    }

    private void Apply(IEnumerable<string> ids)
    {
        _m.SetWidgets(_edge, ids.ToList());
        Refresh();
    }
}

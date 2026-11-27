using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace EdgeBand;

/// <summary>Petite boîte de saisie de la largeur.</summary>
public static class WidthDialog
{
    public static int? Ask(int current, int min, int max)
    {
        var win = new Window
        {
            Title = "EdgeBand — largeur de la bande",
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Topmost = true,
        };

        var box = new TextBox { Text = current.ToString(), Width = 120, Margin = new Thickness(0, 6, 0, 0) };
        var error = new TextBlock { Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0, 6, 0, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Annuler", IsCancel = true, Width = 80 };

        int? result = null;
        ok.Click += (_, _) =>
        {
            if (int.TryParse(box.Text.Trim(), out int v) && v >= min && v <= max)
            {
                result = v;
                win.DialogResult = true;
            }
            else error.Text = $"Entrez un nombre entre {min} et {max}.";
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = $"Largeur en pixels physiques ({min}–{max}) :" });
        panel.Children.Add(box);
        panel.Children.Add(error);
        panel.Children.Add(buttons);
        win.Content = panel;

        win.Loaded += (_, _) => { win.Activate(); box.Focus(); box.SelectAll(); Keyboard.Focus(box); };
        win.ShowDialog();
        return result;
    }
}

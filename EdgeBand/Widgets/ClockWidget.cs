using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace EdgeBand;

/// <summary>Horloge : grande heure, secondes en option, jour et date en toutes lettres.</summary>
public sealed class ClockWidget : Widget
{
    private readonly TextBlock _time;
    private readonly TextBlock? _seconds;
    private readonly TextBlock _date;
    private readonly bool _showSeconds;

    public ClockWidget(WidgetContext ctx) : base(ctx)
    {
        _showSeconds = ctx.Settings.ClockSeconds;
        if (Vertical)
        {
            var p = new StackPanel { Margin = new Thickness(11, 0, 0, 0) };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            _time = W.Text("--:--", 52, W.Value, W.DisplayFont, FontWeights.Light);
            _time.TextTrimming = TextTrimming.None;
            line.Children.Add(_time);
            if (_showSeconds)
            {
                _seconds = W.Text("--", 20, W.Label, W.DisplayFont);
                _seconds.VerticalAlignment = VerticalAlignment.Bottom;
                _seconds.Margin = new Thickness(6, 0, 0, 11);
                line.Children.Add(_seconds);
            }
            p.Children.Add(line);
            _date = W.Text("", 14, W.Label, W.TextFont);
            _date.Margin = new Thickness(2, -4, 0, 0);
            p.Children.Add(_date);
            Child = new Viewbox { Child = p, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        }
        else
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _time = W.Text("--:--", 20, W.Value, W.DisplayFont, FontWeights.SemiBold);
            _time.VerticalAlignment = VerticalAlignment.Center;
            p.Children.Add(_time);
            if (_showSeconds)
            {
                _seconds = W.Text("--", 13, W.Label, W.DisplayFont);
                _seconds.VerticalAlignment = VerticalAlignment.Center;
                _seconds.Margin = new Thickness(4, 3, 0, 0);
                p.Children.Add(_seconds);
            }
            _date = W.Text("", 13, W.Label);
            _date.VerticalAlignment = VerticalAlignment.Center;
            _date.Margin = new Thickness(12, 2, 0, 0);
            p.Children.Add(_date);
            Child = p;
        }
        foreach (var t in new[] { _time, _seconds })
            if (t != null) Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
    }

    protected override void OnStart()
    {
        Update();
        // Recalé sur le changement de seconde pour que l'heure ne « traîne » pas.
        var timer = Every(TimeSpan.FromSeconds(1), Update);
        timer.Interval = TimeSpan.FromMilliseconds(1000 - DateTime.Now.Millisecond + 15);
        timer.Tick += (_, _) => timer.Interval = TimeSpan.FromMilliseconds(Math.Max(200, 1000 - DateTime.Now.Millisecond + 15));
    }

    private void Update()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString("HH:mm", W.Fr);
        if (_seconds != null) _seconds.Text = now.ToString("ss", W.Fr);
        string date = Vertical ? now.ToString("dddd d MMMM", W.Fr) : now.ToString("ddd d MMM", W.Fr);
        _date.Text = char.ToUpper(date[0], W.Fr) + date[1..];
    }
}

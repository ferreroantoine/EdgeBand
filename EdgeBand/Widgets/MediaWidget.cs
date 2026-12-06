using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace EdgeBand;

public sealed class MediaSnapshot
{
    public bool HasSession;
    public string Title = "", Artist = "", App = "";
    public bool Playing;
    public TimeSpan Position, Duration;
    public ImageSource? Cover;
}

/// <summary>
/// Lecture en cours via les contrôles média de Windows (la même source que le panneau de volume) :
/// Spotify, navigateurs, lecteurs vidéo…
/// </summary>
public sealed class MediaSource : IDataSource<MediaSnapshot>
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string _coverKey = "";
    private ImageSource? _cover;

    public void Open()
    {
        _manager = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().GetAwaiter().GetResult();
    }

    public MediaSnapshot? Read()
    {
        var snap = new MediaSnapshot();
        var session = _manager?.GetCurrentSession();
        if (session == null) { _coverKey = ""; _cover = null; return snap; }

        var props = session.TryGetMediaPropertiesAsync().AsTask().GetAwaiter().GetResult();
        if (props == null || string.IsNullOrWhiteSpace(props.Title)) return snap;

        snap.HasSession = true;
        snap.Title = props.Title;
        snap.Artist = !string.IsNullOrWhiteSpace(props.Artist) ? props.Artist : props.AlbumArtist ?? "";
        snap.App = AppName(session.SourceAppUserModelId);

        var info = session.GetPlaybackInfo();
        snap.Playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        var tl = session.GetTimelineProperties();
        if (tl != null && tl.EndTime > TimeSpan.Zero)
        {
            snap.Duration = tl.EndTime - tl.StartTime;
            var pos = tl.Position - tl.StartTime;
            // La position n'est mise à jour par l'appli que de temps en temps : on extrapole.
            if (snap.Playing && tl.LastUpdatedTime > DateTimeOffset.MinValue)
            {
                var since = DateTimeOffset.Now - tl.LastUpdatedTime;
                if (since > TimeSpan.Zero && since < TimeSpan.FromHours(6)) pos += since;
            }
            snap.Position = pos < TimeSpan.Zero ? TimeSpan.Zero : pos > snap.Duration ? snap.Duration : pos;
        }

        // Pochette : relue seulement quand le morceau change.
        string key = snap.App + "|" + snap.Title + "|" + snap.Artist;
        if (key != _coverKey)
        {
            _coverKey = key;
            _cover = LoadCover(props.Thumbnail);
        }
        snap.Cover = _cover;
        return snap;
    }

    private static ImageSource? LoadCover(Windows.Storage.Streams.IRandomAccessStreamReference? thumb)
    {
        if (thumb == null) return null;
        try
        {
            using var winStream = thumb.OpenReadAsync().AsTask().GetAwaiter().GetResult();
            using var stream = winStream.AsStreamForRead();
            var mem = new MemoryStream();
            stream.CopyTo(mem);
            mem.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 160;
            bmp.StreamSource = mem;
            bmp.EndInit();
            bmp.Freeze();                 // utilisable depuis le thread UI
            return bmp;
        }
        catch (Exception ex) { Log.Write("Pochette : " + ex.Message); return null; }
    }

    /// <summary>« Spotify.exe », « SpotifyAB.SpotifyMusic_…!Spotify », « MSEdge » → nom lisible.</summary>
    private static string AppName(string? aumid)
    {
        if (string.IsNullOrWhiteSpace(aumid)) return "";
        string s = aumid;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        string l = aumid.ToLowerInvariant();
        if (l.Contains("brave")) return "Brave";
        if (l.Contains("opera")) return "Opera";
        if (l.Contains("spotify")) return "Spotify";
        if (l.Contains("msedge")) return "Edge";
        if (l.Contains("chrome")) return "Chrome";
        if (l.Contains("firefox")) return "Firefox";
        if (l.Contains("vlc")) return "VLC";
        if (l.Contains("zunemusic") || l.Contains("zunevideo") || l == "music.ui") return "Lecteur multimédia";
        if (l.Contains("deezer")) return "Deezer";
        // « Appli.W6ICIV3VR54SHUZ… » : nom suivi d'un suffixe aléatoire.
        int dot = s.IndexOf('.');
        if (dot > 0) s = s[..dot];
        return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;
    }

    public void Dispose() => _manager = null;
}

/// <summary>Lecture en cours : pochette, titre, artiste, application et progression.</summary>
public sealed class MediaWidget : Widget
{
    private static readonly DataHub<MediaSnapshot> Hub = new("Média", () => new MediaSource(), 1000);

    private readonly TextBlock? _app;
    private readonly Border _coverBox;
    private readonly ImageBrush _coverBrush = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _coverGlyph;
    private readonly TextBlock _title, _artist;
    private readonly TextBlock? _time;
    private readonly ScaleTransform _progress;
    private readonly FrameworkElement _progressHost;

    public MediaWidget(WidgetContext ctx) : base(ctx)
    {
        var accent = W.Solid(W.MediaAccent);
        double cover = Vertical ? 64 : 30;
        _coverGlyph = new TextBlock
        {
            Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = cover * 0.4, Foreground = W.Dim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _coverBox = new Border
        {
            Width = cover, Height = cover, CornerRadius = new CornerRadius(Vertical ? 6 : 4),
            Background = W.Panel, Child = _coverGlyph, VerticalAlignment = VerticalAlignment.Center,
        };
        _title = W.Text("Rien en lecture", Vertical ? 14 : 13, W.Dim, W.TextFont, FontWeights.SemiBold);
        _artist = W.Text("", Vertical ? 12.5 : 13, W.Label);

        if (Vertical)
        {
            var p = new StackPanel();
            p.Children.Add(W.Header("LECTURE EN COURS", accent, out _app));
            _app.Text = "—";
            var row = new Grid { Margin = new Thickness(11, 2, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(_coverBox);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            _title.TextWrapping = TextWrapping.Wrap;
            _title.MaxHeight = 40;           // deux lignes au plus
            texts.Children.Add(_title);
            _artist.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(_artist);
            Grid.SetColumn(texts, 1);
            row.Children.Add(texts);
            p.Children.Add(row);

            var bottom = new Grid { Margin = new Thickness(11, 10, 0, 0) };
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _progressHost = W.MakeBar(accent, out _progress, double.NaN);
            _progressHost.VerticalAlignment = VerticalAlignment.Center;
            bottom.Children.Add(_progressHost);
            _time = W.Text("", 11.5, W.Label);
            _time.Margin = new Thickness(10, 0, 0, 0);
            Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
            Grid.SetColumn(_time, 1);
            bottom.Children.Add(_time);
            p.Children.Add(bottom);
            Child = p;
        }
        else
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(_coverBox);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), MaxWidth = 300 };
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(_title);
            _artist.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(_artist);
            texts.Children.Add(line);
            _progressHost = W.MakeBar(accent, out _progress, 160, 2);
            _progressHost.HorizontalAlignment = HorizontalAlignment.Left;
            texts.Children.Add(_progressHost);
            p.Children.Add(texts);
            Child = p;
        }
    }

    protected override void OnStart() => Listen(Hub, Apply);

    private void Apply(MediaSnapshot s)
    {
        if (!s.HasSession)
        {
            if (_app != null) _app.Text = "—";
            _title.Text = "Rien en lecture";
            _title.Foreground = W.Dim;
            _artist.Text = "";
            _coverBox.Background = W.Panel;
            _coverBox.Child = _coverGlyph;
            _progressHost.Visibility = Visibility.Hidden;
            if (_time != null) _time.Text = "";
            return;
        }

        if (_app != null) _app.Text = (s.Playing ? "▶  " : "❚❚  ") + (s.App.Length > 0 ? s.App : "Lecture");
        _title.Text = s.Title;
        _title.Foreground = s.Playing ? W.Value : W.Label;
        _artist.Text = Vertical || s.Artist.Length == 0 ? s.Artist : "· " + s.Artist;

        if (s.Cover != null)
        {
            if (_coverBrush.ImageSource != s.Cover) _coverBrush.ImageSource = s.Cover;
            _coverBox.Background = _coverBrush;
            _coverBox.Child = null;
        }
        else
        {
            _coverBox.Background = W.Panel;
            _coverBox.Child = _coverGlyph;
        }

        bool timed = s.Duration > TimeSpan.Zero;
        _progressHost.Visibility = timed ? Visibility.Visible : Visibility.Hidden;
        if (timed) _progress.ScaleX = Math.Clamp(s.Position / s.Duration, 0, 1);
        if (_time != null) _time.Text = timed ? $"{Fmt(s.Position)} / {Fmt(s.Duration)}" : "";
    }

    private static string Fmt(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", W.Fr) : t.ToString(@"m\:ss", W.Fr);
}

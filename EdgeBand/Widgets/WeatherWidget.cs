using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace EdgeBand;

public sealed class WeatherSnapshot
{
    public string? Error;
    public string Place = "";
    public double Temp, Feels, Wind, Min, Max;
    public int Humidity, Code;
    public bool IsDay = true;
    public readonly List<(DateTime Time, double Temp, int Code, bool IsDay)> Hours = new();
}

/// <summary>
/// Météo Open-Meteo (gratuit, sans clé). La ville est convertie une fois en coordonnées
/// (enregistrées dans la config), puis les prévisions sont relues toutes les 15 minutes.
/// Seul le nom de la ville, puis ses coordonnées, sont envoyés à Open-Meteo.
/// </summary>
public sealed class WeatherSource : IDataSource<WeatherSnapshot>
{
    /// <summary>Réglages en cours (mis à jour par le widget à sa création).</summary>
    internal static WidgetContext? Context;

    private static readonly HttpClient Http = CreateClient();
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(15);

    private WeatherSnapshot? _last;
    private DateTime _lastFetch = DateTime.MinValue;
    private string _lastKey = "";

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("EdgeBand/" + Theme.Version);
        return c;
    }

    public void Open() { }

    public WeatherSnapshot? Read()
    {
        var ctx = Context;
        if (ctx == null) return null;
        var st = ctx.Settings;
        string city = (st.WeatherCity ?? "").Trim();
        if (city.Length == 0) return new WeatherSnapshot { Error = "Choisis une ville dans les Paramètres" };

        try
        {
            if (st.WeatherLatitude is null || st.WeatherLongitude is null)
            {
                if (!Geocode(city, out double lat, out double lon, out string place))
                    return _last = new WeatherSnapshot { Error = $"Ville « {city} » introuvable" };
                st.WeatherLatitude = lat;
                st.WeatherLongitude = lon;
                st.WeatherPlace = place;
                ctx.SaveSettings();
            }

            string key = FormattableString.Invariant($"{st.WeatherLatitude:0.####},{st.WeatherLongitude:0.####}");
            if (_last != null && _last.Error == null && key == _lastKey && DateTime.UtcNow - _lastFetch < Every)
                return _last;

            var snap = Forecast(st.WeatherLatitude!.Value, st.WeatherLongitude!.Value);
            snap.Place = st.WeatherPlace ?? city;
            _last = snap;
            _lastKey = key;
            _lastFetch = DateTime.UtcNow;
            return snap;
        }
        catch (Exception ex)
        {
            Log.Write("Météo : " + ex.Message);
            // Hors ligne : on garde la dernière prévision connue, sinon un message.
            return _last is { Error: null } ? _last : new WeatherSnapshot { Error = "Météo indisponible (connexion ?)" };
        }
    }

    private static bool Geocode(string city, out double lat, out double lon, out string place)
    {
        lat = lon = 0; place = city;
        string url = "https://geocoding-api.open-meteo.com/v1/search?count=1&language=fr&format=json&name=" + Uri.EscapeDataString(city);
        using var doc = JsonDocument.Parse(Http.GetStringAsync(url).GetAwaiter().GetResult());
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0) return false;
        var r = results[0];
        lat = r.GetProperty("latitude").GetDouble();
        lon = r.GetProperty("longitude").GetDouble();
        place = r.TryGetProperty("name", out var n) ? n.GetString() ?? city : city;
        return true;
    }

    private static WeatherSnapshot Forecast(double lat, double lon)
    {
        string url = FormattableString.Invariant(
            $"https://api.open-meteo.com/v1/forecast?latitude={lat:0.####}&longitude={lon:0.####}") +
            "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m,is_day" +
            "&hourly=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min" +
            "&timezone=auto&forecast_days=2";
        using var doc = JsonDocument.Parse(Http.GetStringAsync(url).GetAwaiter().GetResult());
        var root = doc.RootElement;
        var cur = root.GetProperty("current");
        var s = new WeatherSnapshot
        {
            Temp = cur.GetProperty("temperature_2m").GetDouble(),
            Feels = cur.GetProperty("apparent_temperature").GetDouble(),
            Humidity = (int)Math.Round(cur.GetProperty("relative_humidity_2m").GetDouble()),
            Code = cur.GetProperty("weather_code").GetInt32(),
            Wind = cur.GetProperty("wind_speed_10m").GetDouble(),
            IsDay = cur.GetProperty("is_day").GetInt32() == 1,
        };
        var daily = root.GetProperty("daily");
        s.Max = daily.GetProperty("temperature_2m_max")[0].GetDouble();
        s.Min = daily.GetProperty("temperature_2m_min")[0].GetDouble();

        // Prochaines heures (heure locale du lieu, fournie par timezone=auto).
        var hourly = root.GetProperty("hourly");
        var times = hourly.GetProperty("time");
        var temps = hourly.GetProperty("temperature_2m");
        var codes = hourly.GetProperty("weather_code");
        var days = hourly.GetProperty("is_day");
        var now = DateTime.Parse(cur.GetProperty("time").GetString()!, CultureInfo.InvariantCulture);
        for (int i = 0; i < times.GetArrayLength() && s.Hours.Count < 5; i++)
        {
            var t = DateTime.Parse(times[i].GetString()!, CultureInfo.InvariantCulture);
            if (t <= now) continue;
            if (temps[i].ValueKind != JsonValueKind.Number || codes[i].ValueKind != JsonValueKind.Number) continue;
            s.Hours.Add((t, temps[i].GetDouble(), codes[i].GetInt32(), days[i].GetInt32() == 1));
        }
        return s;
    }

    public void Dispose() { }

    // ---------- Codes météo WMO ----------

    public static string Icon(int code, bool day) => code switch
    {
        0 => day ? "☀" : "\U0001F319",
        1 or 2 => day ? "⛅" : "☁",
        3 => "☁",
        45 or 48 => "\U0001F32B",
        >= 51 and <= 57 => "\U0001F326",
        >= 61 and <= 67 or >= 80 and <= 82 => "\U0001F327",
        >= 71 and <= 77 or 85 or 86 => "\U0001F328",
        >= 95 => "⛈",
        _ => "☁",
    };

    public static string Label(int code) => code switch
    {
        0 => "Ciel dégagé",
        1 => "Plutôt dégagé",
        2 => "Partiellement nuageux",
        3 => "Couvert",
        45 or 48 => "Brouillard",
        >= 51 and <= 55 => "Bruine",
        56 or 57 => "Bruine verglaçante",
        >= 61 and <= 65 => "Pluie",
        66 or 67 => "Pluie verglaçante",
        >= 71 and <= 75 => "Neige",
        77 => "Grains de neige",
        >= 80 and <= 82 => "Averses",
        85 or 86 => "Averses de neige",
        95 => "Orage",
        96 or 99 => "Orage avec grêle",
        _ => "—",
    };
}

/// <summary>Météo : icône, température, ressenti, min / max, vent, humidité et prochaines heures.</summary>
public sealed class WeatherWidget : Widget
{
    private static readonly DataHub<WeatherSnapshot> Hub = new("Météo", () => new WeatherSource(), 60_000);

    private readonly TextBlock? _place;
    private readonly TextBlock _icon, _temp, _desc;
    private readonly TextBlock? _range;
    private readonly IMetric? _feels, _wind, _humidity;
    private readonly UniformGrid? _hours;

    public WeatherWidget(WidgetContext ctx) : base(ctx)
    {
        WeatherSource.Context = ctx;
        var accent = W.Solid(W.WeatherAccent);
        _icon = new TextBlock { FontFamily = W.SymbolFont, Foreground = accent, VerticalAlignment = VerticalAlignment.Center, Text = "☁" };
        _temp = W.Text("--°", 20, W.Value, W.DisplayFont, FontWeights.SemiBold);
        _temp.TextTrimming = TextTrimming.None;
        _temp.VerticalAlignment = VerticalAlignment.Center;
        _desc = W.Text("…", 13, W.Label);
        _desc.VerticalAlignment = VerticalAlignment.Center;

        if (Vertical)
        {
            var p = new StackPanel();
            p.Children.Add(W.Header("MÉTÉO", accent, out _place));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(11, 0, 0, 0) };
            _icon.FontSize = 34;
            _icon.Margin = new Thickness(0, 0, 12, 0);
            row.Children.Add(_icon);
            _temp.FontSize = 36;
            _temp.FontWeight = FontWeights.Light;
            row.Children.Add(_temp);
            var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            side.Children.Add(_desc);
            _range = W.Text("", 12.5, W.Label);
            side.Children.Add(_range);
            row.Children.Add(side);
            p.Children.Add(row);
            _feels = W.Add(p, new MetricRow("Ressenti"));
            _wind = W.Add(p, new MetricRow("Vent"));
            _humidity = W.Add(p, new MetricRow("Humidité"));
            _hours = new UniformGrid { Rows = 1, Margin = new Thickness(11, 10, 0, 0) };
            p.Children.Add(_hours);
            ((FrameworkElement)_feels.Element).Margin = new Thickness(11, 8, 0, 3);
            Child = p;
        }
        else
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _icon.FontSize = 18;
            _icon.Margin = new Thickness(0, 0, 8, 0);
            p.Children.Add(_icon);
            _temp.FontSize = 15;
            p.Children.Add(_temp);
            _desc.Margin = new Thickness(10, 1, 0, 0);
            _desc.MaxWidth = 260;
            p.Children.Add(_desc);
            Child = p;
        }
    }

    protected override void OnStart() => Listen(Hub, Apply);

    private void Apply(WeatherSnapshot s)
    {
        if (s.Error != null)
        {
            if (_place != null) _place.Text = "—";
            _icon.Text = "☁";
            _icon.Foreground = W.Dim;
            _temp.Text = "--°";
            _temp.Foreground = W.Dim;
            _desc.Text = s.Error;
            if (_range != null) _range.Text = "";
            _feels?.Set(null); _wind?.Set(null); _humidity?.Set(null);
            _hours?.Children.Clear();
            return;
        }

        if (_place != null) _place.Text = s.Place;
        _icon.Text = WeatherSource.Icon(s.Code, s.IsDay);
        _icon.Foreground = W.Solid(W.WeatherAccent);
        _temp.Text = Deg(s.Temp);
        _temp.Foreground = W.Value;
        _desc.Text = Vertical ? WeatherSource.Label(s.Code) : $"{WeatherSource.Label(s.Code)} · {Deg(s.Min)} / {Deg(s.Max)}";
        if (_range != null) _range.Text = $"{Deg(s.Min)} / {Deg(s.Max)}";
        _feels?.Set(Deg(s.Feels));
        _wind?.Set(s.Wind.ToString("0", W.Fr) + " km/h");
        _humidity?.Set(s.Humidity.ToString(W.Fr) + " %");

        if (_hours != null)
        {
            _hours.Children.Clear();
            foreach (var h in s.Hours)
            {
                var cell = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                cell.Children.Add(new TextBlock { Text = h.Time.ToString("H'h'", W.Fr), FontSize = 11, Foreground = W.Label, FontFamily = W.TextFont, HorizontalAlignment = HorizontalAlignment.Center });
                cell.Children.Add(new TextBlock { Text = WeatherSource.Icon(h.Code, h.IsDay), FontSize = 16, Foreground = W.Solid(W.WeatherAccent), FontFamily = W.SymbolFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) });
                cell.Children.Add(new TextBlock { Text = Deg(h.Temp), FontSize = 12, Foreground = W.Value, FontFamily = W.TextFont, HorizontalAlignment = HorizontalAlignment.Center });
                _hours.Children.Add(cell);
            }
        }
    }

    private static string Deg(double t) => Math.Round(t).ToString("0", W.Fr) + "°";
}

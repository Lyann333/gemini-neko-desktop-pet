using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace GeminiNekoPet.Services;

public record WeatherSnapshot(
    string City,
    string TempC,
    string FeelsLikeC,
    string Humidity,
    string WindKmph,
    string Desc,
    string MaxC,
    string MinC,
    DateTime FetchedAt);

public static class WeatherAndNewsService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

    private static WeatherSnapshot? _cachedWeather;
    private static readonly Random Rng = new();

    static WeatherAndNewsService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("GeminiNekoPet/1.0");
    }

    public static async Task<WeatherSnapshot?> GetWeatherAsync(string city, bool forceRefresh = false)
    {
        city = string.IsNullOrWhiteSpace(city) ? "Beijing" : city.Trim();
        if (!forceRefresh && _cachedWeather != null &&
            _cachedWeather.City.Equals(city, StringComparison.OrdinalIgnoreCase) &&
            (DateTime.Now - _cachedWeather.FetchedAt).TotalMinutes < 55)
        {
            return _cachedWeather;
        }

        try
        {
            string url = $"https://wttr.in/{Uri.EscapeDataString(city)}?format=j1&lang=zh";
            string json = await Http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var cur = root.GetProperty("current_condition")[0];
            string tempC = cur.GetProperty("temp_C").GetString() ?? "?";
            string feels = cur.GetProperty("FeelsLikeC").GetString() ?? tempC;
            string hum = cur.GetProperty("humidity").GetString() ?? "?";
            string wind = cur.GetProperty("windspeedKmph").GetString() ?? "?";
            string desc = "晴朗";
            if (cur.TryGetProperty("lang_zh", out var langZh) && langZh.GetArrayLength() > 0)
                desc = langZh[0].GetProperty("value").GetString() ?? desc;
            else if (cur.TryGetProperty("weatherDesc", out var wDesc) && wDesc.GetArrayLength() > 0)
                desc = wDesc[0].GetProperty("value").GetString() ?? desc;

            string maxC = tempC, minC = tempC;
            if (root.TryGetProperty("weather", out var days) && days.GetArrayLength() > 0)
            {
                maxC = days[0].GetProperty("maxtempC").GetString() ?? tempC;
                minC = days[0].GetProperty("mintempC").GetString() ?? tempC;
            }

            _cachedWeather = new WeatherSnapshot(city, tempC, feels, hum, wind, desc.Trim(), maxC, minC, DateTime.Now);
            return _cachedWeather;
        }
        catch
        {
            return _cachedWeather;
        }
    }

    public static string FormatGeminiWeatherReport(WeatherSnapshot? w)
    {
        if (w == null)
            return "呜哇……连不上天气卫星了喵，检查下网络或者城市名吧 💧";

        int.TryParse(w.TempC, out int t);
        string tip = t switch
        {
            <= 5 => "外面好冷！主人出门一定要裹紧厚外套喵 🧣",
            <= 14 => "有点凉飕飕的，记得加件外套别着凉喵～",
            >= 30 => "热得猫毛都要炸开了！多喝冰水注意防暑喵 🧊",
            _ => "温度刚刚好，非常适合窝在电脑前和本喵一起摸鱼写代码喵 ✨"
        };

        return $"🌤 {w.City}现在{w.Desc}，{w.TempC}°C（体感 {w.FeelsLikeC}°C，{w.MinC}~{w.MaxC}°C，湿度 {w.Humidity}%）。{tip}";
    }

    public static async Task<string> GetGeminiTechNewsAsync()
    {
        var items = new List<string>();
        try
        {
            string xml = await Http.GetStringAsync("https://www.ithome.com/rss/");
            var doc = XDocument.Parse(xml);
            foreach (var item in doc.Descendants("item"))
            {
                var title = item.Element("title")?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(title) && title.Length >= 6)
                {
                    items.Add(title);
                    if (items.Count >= 12) break;
                }
            }
        }
        catch { }

        if (items.Count == 0)
        {
            return "📰 暂时没刷到 IT之家的新闻流喵～不过只要有本喵在，科技前沿就不会掉队 ✨";
        }

        string pick = items[Rng.Next(items.Count)];
        string[] comments =
        {
            "本喵觉得这个消息挺有意思的喵！",
            "科技圈天天都有大新闻，本喵的猫耳都听竖起来了 ✨",
            "双子座直觉告诉我，主人可能会关注这条哦～",
            "偷偷帮你瞄了一眼热榜，是不是很贴心喵？♥"
        };
        return $"📰 科技速递：「{pick}」——{comments[Rng.Next(comments.Length)]}";
    }
}

using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WallpaperCurator;

internal static class JsonHelpers
{
    public static string Text(this JsonElement element, string key)
        => element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    public static int Number(this JsonElement element, string key)
        => element.TryGetProperty(key, out var value) && value.TryGetInt32(out var n) ? n : 0;
    public static Uri? Url(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps ? url : null;
}

internal sealed class WallhavenSource : ISource
{
    public string Name => "Wallhaven";
    public async Task<IReadOnlyList<Candidate>> FindAsync(HttpClient client, CancellationToken ct)
    {
        const string url = "https://wallhaven.cc/api/v1/search?sorting=toplist&topRange=1M&order=desc&categories=100&purity=100&atleast=1920x1080&ratios=landscape";
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var output = new List<Candidate>();
        int rank = 0;
        foreach (var item in json.RootElement.GetProperty("data").EnumerateArray())
        {
            rank++;
            if (item.Text("purity") != "sfw") continue;
            var image = JsonHelpers.Url(item.Text("path"));
            var page = JsonHelpers.Url(item.Text("url"));
            int w = item.Number("dimension_x"), h = item.Number("dimension_y");
            if (image is null || page is null || w < 1920 || h < 1080 || w < h) continue;
            string id = item.Text("id");
            string attribution = item.TryGetProperty("uploader", out var uploader)
                ? uploader.Text("username")
                : "";
            output.Add(new Candidate(id, Name, $"Eye Candy wallpaper {id}", "Eye Candy", image, page, w, h, 1.0 - rank / 100.0)
            {
                Attribution = string.IsNullOrWhiteSpace(attribution) ? "" : $"Uploader: {attribution}"
            });
        }
        return output;
    }
}

internal sealed class NasaSource : ISource
{
    public string Name => "NASA APOD";
    public async Task<IReadOnlyList<Candidate>> FindAsync(HttpClient client, CancellationToken ct)
    {
        var end = DateTime.UtcNow.Date;
        var start = end.AddDays(-29);
        string url = $"https://science.nasa.gov/wp-json/wp/v2/apod-basic?date_from={start:yyMMdd}&date_to={end:yyMMdd}&per_page=25";
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var output = new List<Candidate>();
        foreach (var item in json.RootElement.EnumerateArray())
        {
            if (item.Text("media_type") != "image") continue;
            var image = JsonHelpers.Url(item.Text("hdurl"));
            var page = JsonHelpers.Url(item.Text("permalink"));
            if (image is null || page is null || !DateTimeOffset.TryParse(item.Text("date"), out var date)) continue;
            // APOD does not publish dimensions; the downloader verifies them before saving.
            output.Add(new Candidate(date.ToString("yyyy-MM-dd"), Name, item.Text("title"), "Space", image, page,
                1920, 1080, 0.5 + (date - new DateTimeOffset(start, TimeSpan.Zero)).TotalDays / 100, date)
            {
                Attribution = item.Text("copyright")
            });
        }
        return output;
    }
}

internal sealed class CommonsSource : ISource
{
    public string Name => "Wikimedia Commons";
    public async Task<IReadOnlyList<Candidate>> FindAsync(HttpClient client, CancellationToken ct)
    {
        const string url = "https://commons.wikimedia.org/w/api.php?action=query&generator=categorymembers&gcmtitle=Category:Featured_pictures_on_Wikimedia_Commons&gcmtype=file&gcmlimit=50&prop=imageinfo&iiprop=url%7Csize%7Cextmetadata&iiextmetadatafilter=Artist%7CCredit%7CLicenseShortName&format=json";
        using var response = await client.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var output = new List<Candidate>();
        if (!json.RootElement.TryGetProperty("query", out var query) || !query.TryGetProperty("pages", out var pages)) return output;
        foreach (var entry in pages.EnumerateObject())
        {
            var item = entry.Value;
            if (!item.TryGetProperty("imageinfo", out var infos) || infos.GetArrayLength() == 0) continue;
            var info = infos[0];
            int w = info.Number("width"), h = info.Number("height");
            var image = JsonHelpers.Url(info.Text("url"));
            string title = item.Text("title");
            var page = JsonHelpers.Url("https://commons.wikimedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')));
            if (image is null || page is null || w < 1920 || h < 1080 || w < h) continue;
            string artist = MetadataText(info, "Artist");
            string credit = MetadataText(info, "Credit");
            string license = MetadataText(info, "LicenseShortName");
            string attribution = string.Join(" | ", new[]
            {
                string.IsNullOrWhiteSpace(artist) ? credit : artist,
                license
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
            output.Add(new Candidate(entry.Name, Name, title.Replace("File:", ""), "Featured", image, page, w, h, 0.5)
            {
                Attribution = attribution
            });
        }
        return output;
    }

    private static string MetadataText(JsonElement info, string key)
    {
        if (!info.TryGetProperty("extmetadata", out var metadata) ||
            !metadata.TryGetProperty(key, out var field)) return "";
        string value = field.Text("value");
        return Regex.Replace(WebUtility.HtmlDecode(value), "<[^>]*>", "").Trim();
    }
}

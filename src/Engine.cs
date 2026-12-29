using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WallpaperCurator;

internal sealed class Settings
{
    public List<string> Categories { get; set; } = ["Eye Candy"];
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WallpaperCurator");
    public static string HistoryPath => Path.Combine(Root, "history.json");
    public static string SettingsPath => Path.Combine(Root, "settings.json");
    public static string LogPath => Path.Combine(Root, "errors.log");
    public static void LogError(string context, Exception error)
    {
        Directory.CreateDirectory(Root);
        File.AppendAllText(LogPath, $"{DateTimeOffset.Now:O} {context}{Environment.NewLine}{error}{Environment.NewLine}");
    }
    public static T Load<T>(string path, T fallback)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback : fallback; }
        catch (JsonException) { return fallback; }
    }
    public static Settings LoadSettings()
    {
        var settings = Load(SettingsPath, new Settings());
        settings.Categories ??= ["Eye Candy"];
        bool legacyDefaults = settings.Categories.Count == 3 &&
            new[] { "General", "Space", "Featured" }.All(category =>
                settings.Categories.Contains(category, StringComparer.OrdinalIgnoreCase));
        settings.Categories = legacyDefaults
            ? ["Eye Candy"]
            : settings.Categories.Select(category =>
                    string.Equals(category, "General", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(category, "Eye Candy", StringComparison.OrdinalIgnoreCase) ? "Eye Candy" : category)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return settings;
    }
    public void Save()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

internal sealed class Engine : IDisposable
{
    private readonly HttpClient client = new() { Timeout = TimeSpan.FromMinutes(2) };
    public Engine() => client.DefaultRequestHeaders.UserAgent.ParseAdd("WallpaperCurator/1.0 (personal wallpaper app)");
    public static List<SavedImage> History() => Settings.Load(Settings.HistoryPath, new List<SavedImage>());
    public static bool SetWallpaper(string path) => File.Exists(path) && SystemParametersInfo(20, 0, path, 3);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, string path, uint flags);

    public async Task<SavedImage?> DownloadAsync(CancellationToken ct)
    {
        ISource[] sources = [new WallhavenSource(), new NasaSource(), new CommonsSource()];
        var candidates = new List<Candidate>();
        int failureCount = 0;
        void RecordFailure(string context, Exception error)
        {
            Settings.LogError(context, error);
            failureCount++;
        }
        foreach (var source in sources)
        {
            try { candidates.AddRange(await source.FindAsync(client, ct)); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { RecordFailure($"Source '{source.Name}' failed", ex); }
        }
        var settings = Settings.LoadSettings();
        var history = History();
        var used = history.Select(x => (x.Source, x.Id)).ToHashSet();
        var available = candidates.Where(c => settings.Categories.Contains(c.Category, StringComparer.OrdinalIgnoreCase))
            .Where(c => c.Width >= 1920 && c.Height >= 1080 && c.Width >= c.Height)
            .Where(c => !used.Contains((c.Source, c.Id))).GroupBy(c => (c.Source, c.Id)).Select(g => g.First()).ToList();
        if (available.Count == 0)
        {
            if (failureCount > 0)
                throw new InvalidOperationException($"Could not retrieve wallpaper candidates ({failureCount} failure(s)). See {Settings.LogPath} for details.");
            return null;
        }
        var recent = history.OrderByDescending(x => x.SavedAt).ToList();
        var categories = available.Select(x => x.Category).Distinct().ToList();
        var preferred = categories.OrderByDescending(cat =>
        {
            int index = recent.FindIndex(x => x.Category == cat);
            return index < 0 ? int.MaxValue : index;
        }).ThenBy(x => x).First();
        var rankedBySource = available.GroupBy(x => x.Source).ToDictionary(g => g.Key,
            g => g.OrderByDescending(x => x.Popularity).Select((x, index) => (x.Id, index))
                .ToDictionary(x => x.Id, x => x.index));
        double Score(Candidate c)
        {
            var ranks = rankedBySource[c.Source];
            double popularity = 1.0 - (double)ranks[c.Id] / Math.Max(1, ranks.Count);
            double resolution = Math.Min(1, c.Width * (double)c.Height / (3840 * 2160));
            double freshness = c.Published is null ? 0.25 : Math.Clamp(1 - (DateTimeOffset.UtcNow - c.Published.Value).TotalDays / 90, 0, 1);
            int repeats = recent.Take(7).Count(x => x.Source == c.Source);
            return 0.55 * popularity + 0.25 * resolution + 0.20 * freshness - 0.12 * repeats;
        }
        foreach (var item in available.OrderByDescending(c => c.Category == preferred).ThenByDescending(Score))
        {
            try
            {
                using var response = await client.GetAsync(item.ImageUrl, HttpCompletionOption.ResponseHeadersRead, ct);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is > 50_000_000) continue;
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream();
                var chunk = new byte[65536];
                int n;
                while ((n = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    if (buffer.Length + n > 50_000_000) throw new InvalidDataException("Image too large");
                    buffer.Write(chunk, 0, n);
                }
                buffer.Position = 0;
                using var image = Image.FromStream(buffer, false, true);
                if (image.Width < 1920 || image.Height < 1080 || image.Width < image.Height) continue;
                var extension = image.RawFormat.Guid == ImageFormat.Jpeg.Guid ? "jpg" :
                    image.RawFormat.Guid == ImageFormat.Png.Guid ? "png" : null;
                if (extension is null) continue;
                var name = Regex.Replace(item.Title, "[^a-zA-Z0-9_-]+", "-").Trim('-');
                if (name.Length > 65) name = name[..65].Trim('-');
                if (name.Length == 0) name = "wallpaper";
                var directory = Path.Combine(Settings.Root, "Images");
                Directory.CreateDirectory(directory);
                var file = Path.Combine(directory, $"{DateTime.Now:yyyy-MM-dd}_{name}_{item.Source.Replace(' ', '-')}_{item.Id}.{extension}");
                File.WriteAllBytes(file, buffer.ToArray());
                var saved = new SavedImage(item.Id, item.Source, item.Title, item.Category, file,
                    item.PageUrl.ToString(), DateTimeOffset.Now) { Attribution = item.Attribution };
                history.Add(saved);
                File.WriteAllText(Settings.HistoryPath, JsonSerializer.Serialize(history, new JsonSerializerOptions { WriteIndented = true }));
                return saved;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { RecordFailure($"Candidate '{item.Id}' from {item.Source} failed", ex); }
        }
        if (failureCount > 0)
            throw new InvalidOperationException($"Could not download or save a wallpaper after {failureCount} failure(s). See {Settings.LogPath} for details.");
        return null;
    }
    public void Dispose() => client.Dispose();
}

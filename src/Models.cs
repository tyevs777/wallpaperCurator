namespace WallpaperCurator;

internal record Candidate(string Id, string Source, string Title, string Category, Uri ImageUrl,
    Uri PageUrl, int Width, int Height, double Popularity, DateTimeOffset? Published = null)
{
    public string Attribution { get; init; } = "";
}

internal record SavedImage(string Id, string Source, string Title, string Category,
    string FilePath, string PageUrl, DateTimeOffset SavedAt)
{
    public string Attribution { get; init; } = "";
}

internal interface ISource
{
    string Name { get; }
    Task<IReadOnlyList<Candidate>> FindAsync(HttpClient client, CancellationToken ct);
}

using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResearchSystem.Search;

/// <summary>
/// Free search over English Wikipedia (no API key). Returns article intros as content.
/// </summary>
public sealed partial class WikipediaSearchProvider(HttpClient http) : ISearchProvider
{
    private const int MaxContentChars = 1500;

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "and", "the", "of", "for", "in", "on", "to", "with", "how", "what", "why",
        "best", "latest", "top", "practices", "guide", "overview", "developments", "trends",
        "impact", "role", "using", "vs", "versus", "about", "is", "are",
    };

    public string Name => "Wikipedia";

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int maxResults, CancellationToken ct)
    {
        var results = await QueryAsync(query, maxResults, ct);

        // Wikipedia full-text search requires most words to match, so long LLM-generated
        // queries often return nothing. Retry with just the key terms.
        if (results.Count == 0)
        {
            var simplified = Simplify(query);
            if (simplified.Length > 0 && !simplified.Equals(query, StringComparison.OrdinalIgnoreCase))
            {
                results = await QueryAsync(simplified, maxResults, ct);
            }
        }

        return results;
    }

    private async Task<List<SearchResult>> QueryAsync(string query, int maxResults, CancellationToken ct)
    {
        var url = "https://en.wikipedia.org/w/api.php?action=query&format=json&formatversion=2"
                  + "&generator=search&gsrsearch=" + Uri.EscapeDataString(query)
                  + $"&gsrlimit={maxResults}"
                  + "&prop=extracts%7Cinfo&exintro=1&explaintext=1&exlimit=max&inprop=url";

        using var doc = JsonDocument.Parse(await http.GetStringAsync(url, ct));
        if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages))
        {
            return [];
        }

        return pages.EnumerateArray()
            .OrderBy(p => p.TryGetProperty("index", out var i) ? i.GetInt32() : int.MaxValue)
            .Select(p => new SearchResult(
                Title: GetString(p, "title"),
                Url: GetString(p, "fullurl"),
                Content: Truncate(GetString(p, "extract"), MaxContentChars),
                Provider: Name))
            .Where(r => r.Content.Length > 0)
            .ToList();
    }

    private static string Simplify(string query)
    {
        var words = WordRegex().Matches(query)
            .Select(m => m.Value)
            .Where(w => !StopWords.Contains(w) && !YearRegex().IsMatch(w))
            .Take(4);
        return string.Join(' ', words);
    }

    private static string GetString(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.GetString() ?? "" : "";

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    [GeneratedRegex(@"[\p{L}\p{N}\-]+")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"^(19|20)\d{2}$")]
    private static partial Regex YearRegex();
}

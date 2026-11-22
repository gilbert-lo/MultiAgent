namespace ResearchSystem.Search;

/// <summary>
/// Tries the primary provider (Tavily); if it fails or returns nothing, uses the secondary (Wikipedia).
/// </summary>
public sealed class FallbackSearchProvider(ISearchProvider primary, ISearchProvider secondary) : ISearchProvider
{
    public string Name => $"{primary.Name} (fallback: {secondary.Name})";

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int maxResults, CancellationToken ct)
    {
        try
        {
            var results = await primary.SearchAsync(query, maxResults, ct);
            if (results.Count > 0)
            {
                return results;
            }

            ConsoleLog.Warn($"{primary.Name} returned no results for \"{query}\" — falling back to {secondary.Name}.");
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            ConsoleLog.Warn($"{primary.Name} failed for \"{query}\" ({ex.Message}) — falling back to {secondary.Name}.");
        }

        return await secondary.SearchAsync(query, maxResults, ct);
    }
}

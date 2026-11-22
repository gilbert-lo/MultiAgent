namespace ResearchSystem.Search;

public interface ISearchProvider
{
    string Name { get; }

    Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int maxResults, CancellationToken ct);
}

using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ResearchSystem.Search;

/// <summary>
/// Web search via Tavily (https://tavily.com), an API designed for LLM agents.
/// Requires TAVILY_API_KEY.
/// </summary>
public sealed class TavilySearchProvider(HttpClient http, string apiKey) : ISearchProvider
{
    public string Name => "Tavily";

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int maxResults, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.tavily.com/search")
        {
            Content = JsonContent.Create(new { query, max_results = maxResults, search_depth = "basic" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var body = await response.Content.ReadFromJsonAsync<TavilyResponse>(ct);
        return body?.Results?
            .Where(r => !string.IsNullOrWhiteSpace(r.Content))
            .Select(r => new SearchResult(r.Title ?? "", r.Url ?? "", r.Content!, Name))
            .ToList() ?? [];
    }

    private sealed record TavilyResponse(List<TavilyResult>? Results);

    private sealed record TavilyResult(string? Title, string? Url, string? Content);
}

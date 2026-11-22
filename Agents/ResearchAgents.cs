using System.Text.Json;
using Microsoft.Extensions.AI;
using ResearchSystem.Search;

namespace ResearchSystem.Agents;

/// <summary>
/// The five agents (graph nodes). Each method reads from / writes to the shared ResearchState,
/// except SearchAgentAsync, which runs in parallel and returns its own results (like a Send() worker).
/// </summary>
public sealed class ResearchAgents(IChatClient llm, ISearchProvider search)
{
    private static readonly ChatOptions Precise = new() { Temperature = 0f };
    private static readonly ChatOptions Creative = new() { Temperature = 0.7f };
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private const int ResultsPerQuery = 4;
    private const int MaxFindingsForWriter = 12;

    // ------------------------------------------------------------
    // Node: Supervisor — plans the research
    // ------------------------------------------------------------
    public async Task SupervisorAsync(ResearchState state, CancellationToken ct)
    {
        var response = await llm.GetResponseAsync<QueryPlan>(
            Messages(
                "You are a research supervisor. Given a topic, generate exactly 3 specific web search " +
                "queries that cover different angles of the topic (e.g. fundamentals, recent developments, " +
                "practical applications). Keep each query short (3-8 words), like a real search-engine query.",
                $"Research topic: {state.Topic}"),
            Precise,
            cancellationToken: ct);

        List<string> queries = response.TryGetResult(out var plan) && plan.Queries is { Count: > 0 }
            ? plan.Queries.Take(3).ToList()
            : [$"{state.Topic} overview", $"{state.Topic} latest developments", $"{state.Topic} practical applications"];

        state.SearchQueries = queries;
        state.Messages.Add(new("supervisor", $"Planned {queries.Count} research queries: {string.Join(" | ", queries)}"));
    }

    // ------------------------------------------------------------
    // Node: Search Agent — runs ONE query (many run in parallel)
    // Pure function: does not touch shared state, returns its findings.
    // ------------------------------------------------------------
    public async Task<List<Finding>> SearchAgentAsync(string query, CancellationToken ct)
    {
        var results = await search.SearchAsync(query, ResultsPerQuery, ct);
        if (results.Count == 0)
        {
            ConsoleLog.Warn($"No search results for \"{query}\".");
            return [];
        }

        var provider = results[0].Provider;
        var resultsText = JsonSerializer.Serialize(
            results.Select(r => new { r.Title, r.Url, r.Content }), Indented);

        var response = await llm.GetResponseAsync<FindingList>(
            Messages(
                "You are a web research agent. Extract 2-3 key findings relevant to the search query, " +
                "using ONLY the facts in the provided search results. Do not add outside knowledge. " +
                "Set sourceUrl to the URL of the result each finding came from.",
                $"Search query: {query}\n\nSearch results:\n{resultsText}"),
            Precise,
            cancellationToken: ct);

        if (!response.TryGetResult(out var list) || list.Findings is null)
        {
            ConsoleLog.Warn($"Could not parse findings for \"{query}\".");
            return [];
        }

        return list.Findings
            .Select(f => new Finding(f.Title, f.Detail, f.SourceUrl, query, provider))
            .ToList();
    }

    // ------------------------------------------------------------
    // Node: Analyst — synthesizes all findings
    // ------------------------------------------------------------
    public async Task AnalystAsync(ResearchState state, CancellationToken ct)
    {
        var findingsText = JsonSerializer.Serialize(state.Findings, Indented);

        var response = await llm.GetResponseAsync(
            Messages(
                "You are a research analyst. Synthesize the collected findings into a clear analysis. Identify:\n" +
                "1. Key themes across all findings\n" +
                "2. Any contradictions or gaps\n" +
                "3. The most important insights\n\n" +
                "Write 2-3 paragraphs. Base your analysis only on the findings provided.",
                $"Research topic: {state.Topic}\n\nCollected findings:\n{findingsText}"),
            Precise,
            ct);

        state.Analysis = response.Text;
        state.Messages.Add(new("analyst", response.Text));
    }

    // ------------------------------------------------------------
    // Node: Report Writer — produces (or revises) the report
    // ------------------------------------------------------------
    public async Task ReportWriterAsync(ResearchState state, CancellationToken ct)
    {
        var revisionNote = state.Iteration > 0 && state.QualityFeedback.Length > 0
            ? $"\n\nIMPORTANT — This is revision #{state.Iteration}. Address this reviewer feedback:\n{state.QualityFeedback}" +
              $"\n\nPrevious draft:\n{state.Report}"
            : "";

        var findingsText = JsonSerializer.Serialize(state.Findings.Take(MaxFindingsForWriter), Indented);

        var response = await llm.GetResponseAsync(
            Messages(
                "You are a report writer. Produce a well-structured research report in markdown with these sections:\n" +
                "1. Executive Summary (2-3 sentences)\n" +
                "2. Key Findings (bullet points, each citing its source as a markdown link)\n" +
                "3. Analysis (1-2 paragraphs)\n" +
                "4. Recommendations (3 specific, actionable items)\n" +
                "5. Sources (list of the URLs used)\n\n" +
                "Be specific and actionable. Only cite URLs that appear in the findings." +
                revisionNote,
                $"Topic: {state.Topic}\n\nAnalysis:\n{state.Analysis}\n\nFindings:\n{findingsText}"),
            Creative,
            ct);

        state.Report = response.Text;
        state.Messages.Add(new("report_writer", $"Report {(state.Iteration > 0 ? "revised" : "drafted")}."));
    }

    // ------------------------------------------------------------
    // Node: Quality Checker — scores the report
    // ------------------------------------------------------------
    public async Task<QualityReview> QualityCheckerAsync(ResearchState state, CancellationToken ct)
    {
        var response = await llm.GetResponseAsync<QualityReview>(
            Messages(
                "You are a quality reviewer. Score the report on:\n" +
                "- Completeness: Does it cover the topic well?\n" +
                "- Clarity: Is it well-written and easy to understand?\n" +
                "- Actionability: Are recommendations specific?\n" +
                "- Grounding: Are claims backed by cited sources?\n\n" +
                "Score from 0.0 to 1.0. Approve if score >= 0.7.",
                $"Topic: {state.Topic}\nIteration: {state.Iteration}\n\nReport:\n{state.Report}"),
            Precise,
            cancellationToken: ct);

        // If the reviewer output can't be parsed, accept the report rather than loop forever.
        var review = response.TryGetResult(out var r) ? r : new QualityReview(0.7, "Reviewer output unavailable.", true);

        state.QualityScore = review.Score;
        state.QualityFeedback = review.Feedback;
        state.Iteration++;
        return review;
    }

    private static List<ChatMessage> Messages(string system, string user) =>
    [
        new(ChatRole.System, system),
        new(ChatRole.User, user),
    ];
}

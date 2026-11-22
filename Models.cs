using System.ComponentModel;

namespace ResearchSystem;

// ============================================================
// Shared state ("blackboard") — equivalent of ResearchState(TypedDict)
// ============================================================

/// <summary>A single result returned by a search provider.</summary>
public sealed record SearchResult(string Title, string Url, string Content, string Provider);

/// <summary>A finding extracted from real search results by a search agent.</summary>
public sealed record Finding(string Title, string Detail, string SourceUrl, string SourceQuery, string Provider);

/// <summary>Activity-log entry (the Python version's `messages` list with add_messages).</summary>
public sealed record AgentMessage(string Agent, string Content);

public sealed class ResearchState
{
    public required string Topic { get; init; }
    public List<string> SearchQueries { get; set; } = [];

    // In Python this used `operator.add` so parallel workers could each append.
    // Here, workers return their own lists and the pipeline merges them after Task.WhenAll.
    public List<Finding> Findings { get; } = [];

    public string Analysis { get; set; } = "";
    public string Report { get; set; } = "";
    public double QualityScore { get; set; }
    public string QualityFeedback { get; set; } = "";
    public bool Approved { get; set; }
    public int Iteration { get; set; }
    public List<AgentMessage> Messages { get; } = [];
}

// ============================================================
// Structured-output schemas (equivalent of with_structured_output(...))
// The LLM is forced to return JSON matching these shapes, so no fragile json.loads.
// ============================================================

public sealed record QueryPlan(
    [property: Description("Exactly 3 specific web search queries covering different angles")]
    List<string> Queries);

public sealed record ExtractedFinding(
    [property: Description("Short headline for the finding")] string Title,
    [property: Description("1-3 sentences with the specific facts, taken only from the search results")] string Detail,
    [property: Description("URL of the search result this finding came from")] string SourceUrl);

public sealed record FindingList(List<ExtractedFinding> Findings);

public sealed record QualityReview(
    [property: Description("Quality score from 0.0 to 1.0")] double Score,
    [property: Description("Specific, actionable feedback for improvement")] string Feedback,
    [property: Description("Whether the report meets quality standards (score >= 0.7)")] bool Approved);

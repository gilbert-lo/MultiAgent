using ResearchSystem.Agents;

namespace ResearchSystem;

/// <summary>
/// The "graph". Same flow as create_research_system() in the Python version:
///
///   START → supervisor → [search_agent × N in parallel] → analyst
///         → report_writer ⇄ quality_checker → END
/// </summary>
public sealed class ResearchPipeline(ResearchAgents agents, double approvalThreshold = 0.7, int maxDrafts = 2)
{
    public async Task<ResearchState> RunAsync(string topic, CancellationToken ct)
    {
        var state = new ResearchState { Topic = topic };

        // 1. Supervisor plans the queries
        await agents.SupervisorAsync(state, ct);
        ConsoleLog.Step("supervisor", "completed");
        foreach (var q in state.SearchQueries)
        {
            ConsoleLog.Info($"    • {q}");
        }

        // 2. Fan-out: one search agent per query, all in parallel (= Send API)
        var tasks = state.SearchQueries.Select(async query =>
        {
            var findings = await agents.SearchAgentAsync(query, ct);
            var provider = findings.FirstOrDefault()?.Provider ?? "-";
            ConsoleLog.Step("search_agent", $"\"{query}\" → {findings.Count} findings ({provider})");
            return findings;
        });
        var perQuery = await Task.WhenAll(tasks);

        // 3. Fan-in: merge every worker's list (= operator.add reducer)
        state.Findings.AddRange(perQuery.SelectMany(f => f));
        if (state.Findings.Count == 0)
        {
            throw new InvalidOperationException("No findings were collected — check your network connection or search provider.");
        }

        // 4. Analyst
        await agents.AnalystAsync(state, ct);
        ConsoleLog.Step("analyst", $"completed ({state.Analysis.Length} chars)");

        // 5-6. Writer ⇄ quality checker loop (= conditional edge / quality_gate)
        while (true)
        {
            await agents.ReportWriterAsync(state, ct);
            ConsoleLog.Step("report_writer", $"{(state.Iteration > 0 ? "revised" : "drafted")} ({state.Report.Length} chars)");

            var review = await agents.QualityCheckerAsync(state, ct);
            var passed = review.Score >= approvalThreshold;
            var maxReached = state.Iteration >= maxDrafts;
            state.Approved = passed;

            var verdict = passed ? "APPROVED" : maxReached ? "ACCEPTED (max drafts reached)" : "REVISION NEEDED";
            state.Messages.Add(new("quality_checker", $"Score {review.Score:0.0} — {verdict}: {review.Feedback}"));
            ConsoleLog.Step("quality_checker", $"score {review.Score:0.0} — {verdict}");

            if (passed || maxReached)
            {
                break; // → END
            }
            // otherwise → back to report_writer
        }

        return state;
    }
}

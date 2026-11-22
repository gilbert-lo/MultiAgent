# Multi-Agent Research System (.NET)

A multi-agent research pipeline in C#, built on `Microsoft.Extensions.AI` + OpenAI,
with **real search** (Tavily, falling back to Wikipedia).

```
START → supervisor → [search_agent × 3, in parallel] → analyst
      → report_writer ⇄ quality_checker → END
```

## Setup

1. Install the .NET 9 SDK (or newer).
2. Copy `.env.example` to `.env` and set `OPENAI_API_KEY`.
3. Optional: set `TAVILY_API_KEY` for real web search. Without it, Wikipedia is used.

## Run

```powershell
dotnet run                                   # prompts for a topic (Enter = default)
dotnet run -- "Retrieval-augmented generation"
```

The report is printed and saved as `report_<timestamp>.md`.

## Files

| File | Role |
|---|---|
| `Models.cs` | Shared state + structured-output schemas |
| `Agents/ResearchAgents.cs` | The 5 agents: supervisor, search agent, analyst, report writer, quality checker |
| `ResearchPipeline.cs` | Flow control: fan-out, fan-in, revision loop |
| `Search/*.cs` | Tavily, Wikipedia, fallback wrapper |
| `ConsoleLog.cs` | Console output helpers |
| `Program.cs` | Config, wiring, console output |

## Design notes

- Search agents summarize **real search results** and cite source URLs, instead of generating findings from model memory.
- Structured output (`GetResponseAsync<T>`) is used for agent responses, so there's no fragile JSON parsing.
- Parallel search workers return their own result lists, merged after `Task.WhenAll`.
- The quality gate and the activity log use the same rule, so they never disagree.

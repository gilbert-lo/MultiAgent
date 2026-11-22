using DotNetEnv;
using Microsoft.Extensions.AI;
using OpenAI;
using ResearchSystem;
using ResearchSystem.Agents;
using ResearchSystem.Search;

// ------------------------------------------------------------
// Configuration (.env file or real environment variables; real env vars win)
// ------------------------------------------------------------
Env.NoClobber().TraversePath().Load();

var openAiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
if (string.IsNullOrWhiteSpace(openAiKey))
{
    ConsoleLog.Error("OPENAI_API_KEY is not set. Copy .env.example to .env and add your key.");
    return 1;
}

var model = Environment.GetEnvironmentVariable("OPENAI_MODEL") is { Length: > 0 } m ? m : "gpt-4o-mini";
var tavilyKey = Environment.GetEnvironmentVariable("TAVILY_API_KEY");

// ------------------------------------------------------------
// Wiring: LLM client, search providers, agents, pipeline
// ------------------------------------------------------------
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("ResearchSystem/1.0 (.NET multi-agent demo)");

ISearchProvider wikipedia = new WikipediaSearchProvider(http);
ISearchProvider search = string.IsNullOrWhiteSpace(tavilyKey)
    ? wikipedia
    : new FallbackSearchProvider(new TavilySearchProvider(http, tavilyKey), wikipedia);

IChatClient llm = new OpenAIClient(openAiKey).GetChatClient(model).AsIChatClient();

var pipeline = new ResearchPipeline(new ResearchAgents(llm, search));

// ------------------------------------------------------------
// Topic: command-line args, or prompt (Enter = default)
// ------------------------------------------------------------
const string DefaultTopic = "Best practices for building multi-agent AI systems";
string topic;
if (args.Length > 0)
{
    topic = string.Join(' ', args);
}
else
{
    Console.Write($"Research topic [{DefaultTopic}]: ");
    var input = Console.ReadLine();
    topic = string.IsNullOrWhiteSpace(input) ? DefaultTopic : input.Trim();
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

Console.WriteLine();
Console.WriteLine("Multi-Agent Research System (.NET)");
Console.WriteLine(new string('=', 60));
Console.WriteLine($"Topic : {topic}");
Console.WriteLine($"Model : {model}");
Console.WriteLine($"Search: {search.Name}");
Console.WriteLine();

// ------------------------------------------------------------
// Run
// ------------------------------------------------------------
ResearchState result;
try
{
    result = await pipeline.RunAsync(topic, cts.Token);
}
catch (OperationCanceledException) when (cts.IsCancellationRequested)
{
    ConsoleLog.Warn("Cancelled.");
    return 2;
}
catch (Exception ex)
{
    ConsoleLog.Error(ex.Message);
    return 1;
}

Console.WriteLine();
Console.WriteLine("Agent Activity Log:");
Console.WriteLine(new string('-', 40));
foreach (var msg in result.Messages)
{
    var text = msg.Content.ReplaceLineEndings(" ");
    Console.WriteLine($"  [{msg.Agent.ToUpperInvariant()}] {(text.Length > 120 ? text[..120] + "..." : text)}");
}

Console.WriteLine();
Console.WriteLine($"Total findings collected: {result.Findings.Count}");
Console.WriteLine($"Quality score: {result.QualityScore:0.0}");
Console.WriteLine($"Drafts: {result.Iteration}");
Console.WriteLine();
Console.WriteLine(new string('=', 60));
Console.WriteLine("FINAL RESEARCH REPORT");
Console.WriteLine(new string('=', 60));
Console.WriteLine(result.Report);

var fileName = $"report_{DateTime.Now:yyyyMMdd_HHmmss}.md";
await File.WriteAllTextAsync(fileName, $"# {topic}\n\n{result.Report}\n");
Console.WriteLine();
ConsoleLog.Info($"Report saved to {Path.GetFullPath(fileName)}");

return 0;

namespace ResearchSystem;

public static class ConsoleLog
{
    private static readonly Lock Gate = new();

    public static void Step(string node, string detail = "") =>
        Write(ConsoleColor.Cyan, $"[{node}] ", detail);

    public static void Info(string text) => Write(ConsoleColor.Gray, "", text);

    public static void Warn(string text) => Write(ConsoleColor.Yellow, "[warn] ", text);

    public static void Error(string text) => Write(ConsoleColor.Red, "[error] ", text);

    private static void Write(ConsoleColor color, string prefix, string text)
    {
        // Search agents log from parallel tasks, so serialize console writes.
        lock (Gate)
        {
            var old = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.Write(prefix);
            Console.ForegroundColor = old;
            Console.WriteLine(text);
        }
    }
}

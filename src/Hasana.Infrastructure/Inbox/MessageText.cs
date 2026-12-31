namespace Hasana.Infrastructure.Inbox;

/// <summary>The words of a message: its <paramref name="Sentence" />, and the start of the <paramref name="Words" /> somebody wrote, empty for none.</summary>
internal readonly record struct MessageText(string Sentence, string Words)
{
    /// <summary>What tells how many more notices about the task the message stands for; null for none.</summary>
    public string? More { get; init; }

    /// <summary>What tells how many rows of the Inbox are New; null for none.</summary>
    public string? News { get; init; }

    /// <summary>The lines that follow the sentence, none of them empty.</summary>
    public IEnumerable<string> Below => new[] { More, News, Words }.OfType<string>().Where(line => line.Length > 0);
}

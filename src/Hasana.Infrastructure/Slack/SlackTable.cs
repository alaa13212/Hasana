namespace Hasana.Infrastructure.Slack;

/// <summary>A table in a message, whose cells are plain text; the first row is its heading.</summary>
internal sealed record SlackTable(IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>The most rows Slack takes in one message, the heading included.</summary>
    public const int MAX_ROWS = 100;

    /// <summary>The most characters Slack takes in the cells of one message.</summary>
    public const int MAX_CHARACTERS = 10_000;
}

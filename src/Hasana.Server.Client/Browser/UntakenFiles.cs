namespace Hasana.Server.Client.Browser;

/// <summary>Files the server did not take, and the most bytes it takes of one.</summary>
public sealed record UntakenFiles(IReadOnlyList<SentFile> Files, long SizeLimit)
{
    /// <summary>No files.</summary>
    public static UntakenFiles NONE { get; } = new([], 0);
}

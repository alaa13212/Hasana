namespace Hasana.Server.Client.Browser;

/// <summary>A file the person pasted, dropped or chose for a text, which the browser keeps under <paramref name="Key" /> until it is sent.</summary>
public sealed record OfferedFile(string Key, string Name, long Size)
{
    /// <summary>The address of the script that keeps the file; null for the one the editor keeps its files in.</summary>
    public string? Script { get; init; }
}

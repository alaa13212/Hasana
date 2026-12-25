namespace Hasana.Infrastructure.RichText;

/// <summary>What a text says after a save of it.</summary>
/// <param name="Version">Which writing of the text this is.</param>
internal sealed record StandingText(string Text, int Version)
{
    /// <summary>Whether the save changed the text.</summary>
    public bool DidChange { get; init; }

    /// <summary>Whether the save was taken before and the text was written again after it.</summary>
    public bool IsNewer { get; init; }
}

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item a typed name may mean, with how well its name matches.</summary>
internal sealed record RankedMention
{
    public required MentionCandidate Item { get; init; }

    public required MentionMatch Match { get; init; }
}

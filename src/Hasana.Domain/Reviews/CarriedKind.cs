namespace Hasana.Domain.Reviews;

/// <summary>What a kind of deliverable carries, and the host its links must be on; empty for any host.</summary>
public readonly record struct CarriedKind(DeliverableCarries Carries, string LinkHost)
{
    /// <summary>Why a file, or the link to <paramref name="url" />, may not be handed over as this kind; null when it may.</summary>
    /// <param name="url">The address of the link; null for a file.</param>
    public KindDenial? CheckHandedOver(string? url) => Carries switch
    {
        DeliverableCarries.Link => url is null ? KindDenial.MissingLink : CheckLink(url),
        DeliverableCarries.File => url is null ? null : KindDenial.LinkNotCarried,
        _ => KindDenial.MissingPullRequest,
    };

    /// <summary>Whether <paramref name="work" /> may be handed over as this kind: it holds what the kind carries. Null, for a Deliverable that has nothing to offer, may not.</summary>
    public bool Takes(OfferedWork? work) => work is { } offered && Carries switch
    {
        DeliverableCarries.Link => CheckLink(offered.Link) is null,
        DeliverableCarries.File => offered.HasFiles,
        DeliverableCarries.PullRequest => offered.IsPullRequest,
        _ => false,
    };

    /// <summary>Why <paramref name="link" /> is no link of this kind; null when it is.</summary>
    public KindDenial? CheckLink(string link) => DeliverableLink.Check(link, LinkHost) switch
    {
        LinkCheck.NotAWebAddress => KindDenial.NotAWebAddress,
        LinkCheck.OtherHost => KindDenial.OtherHost,
        _ => null,
    };
}

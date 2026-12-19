using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Reviews;

/// <summary>A team's named kind of deliverable, such as Figma file or GitHub pull request, offered by the team and the teams below it.</summary>
[Index(nameof(TeamId))]
public sealed class DeliverableKind
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_HOST_LENGTH = 253;

    public long Id { get; set; }

    public long TeamId { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>What a deliverable of this kind carries; fixed once the kind exists.</summary>
    public DeliverableCarries Carries { get; set; }

    /// <summary>The host a link must be on, with its subdomains; empty for any host.</summary>
    [StringLength(MAX_HOST_LENGTH)] public string LinkHost { get; set; } = string.Empty;

    public DeliverableIcon Icon { get; set; }

    /// <summary>Whether a request offers it; turning it off keeps the deliverables already of this kind showing it.</summary>
    public bool IsOffered { get; set; } = true;

    /// <summary>Whether every team starts with it, so it may be renamed or turned off but never added.</summary>
    public bool IsBuiltIn { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>Why a deliverable of this kind may not carry <paramref name="link" /> and <paramref name="pullRequestUrl" />; null when it may.</summary>
    public KindDenial? Check(string link, string pullRequestUrl)
    {
        bool hasLink = !string.IsNullOrWhiteSpace(link);
        bool hasPullRequest = !string.IsNullOrWhiteSpace(pullRequestUrl);
        return Carries switch
        {
            DeliverableCarries.Link => hasPullRequest ? KindDenial.CarriesOther : hasLink ? DenialOfLink(link) : KindDenial.MissingLink,
            DeliverableCarries.PullRequest => hasLink ? KindDenial.CarriesOther : hasPullRequest ? null : KindDenial.MissingPullRequest,
            _ => hasLink || hasPullRequest ? KindDenial.CarriesOther : null,
        };
    }

    /// <summary>The kinds every new team starts with: Link, offered, and GitHub pull request, off.</summary>
    public static IReadOnlyList<DeliverableKind> BuiltInFor(Team team) =>
    [
        new() { Team = team, Name = "Link", Carries = DeliverableCarries.Link, Icon = DeliverableIcon.Link, IsOffered = true, IsBuiltIn = true },
        new() { Team = team, Name = "GitHub pull request", Carries = DeliverableCarries.PullRequest, Icon = DeliverableIcon.PullRequest, IsOffered = false, IsBuiltIn = true },
    ];

    private KindDenial? DenialOfLink(string link) => DeliverableLink.Check(link, LinkHost) switch
    {
        LinkCheck.NotAWebAddress => KindDenial.NotAWebAddress,
        LinkCheck.OtherHost => KindDenial.OtherHost,
        _ => null,
    };
}

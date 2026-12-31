using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Teams;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Reviews;

/// <summary>A team's named kind of deliverable, such as Figma file or GitHub pull request, offered by the team and the teams below it.</summary>
public sealed class DeliverableKind : ITeamPolicyRow
{
    public const int MAX_NAME_LENGTH = Deliverable.MAX_NAME_LENGTH;

    public const int MAX_HOST_LENGTH = 253;

    public long Id { get; set; }

    public long TeamId { get; set; }

    /// <summary>The team's own name; empty for a built-in kind that keeps Hasana's.</summary>
    [StringLength(MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>What a deliverable of this kind carries; fixed once the kind exists.</summary>
    public DeliverableCarries Carries { get; set; }

    /// <summary>The host a link must be on, with its subdomains; empty for any host.</summary>
    [StringLength(MAX_HOST_LENGTH)] public string LinkHost { get; set; } = string.Empty;

    public DeliverableIcon Icon { get; set; }

    /// <summary>Whether a review request and an Expected deliverable offer it; turning it off keeps the deliverables and Expected deliverables already of this kind showing it.</summary>
    public bool IsOffered { get; set; } = true;

    /// <summary>Whether every team starts with it.</summary>
    public bool IsBuiltIn { get; set; }

    /// <summary>Whether the team saved it itself; a built-in kind it never saved gives way to the one a team above saved.</summary>
    public bool IsSetByTeam { get; set; }

    /// <summary>Whether its team follows the team above again; it then shows only on the deliverables already of this kind, and a Review type that preselects it preselects the kind that counts instead.</summary>
    public bool IsReplaced { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>Whether a deliverable of this kind mirrors a GitHub pull request.</summary>
    public bool IsMirrored => Carries.IsMirrored();

    /// <summary>Why a deliverable with no kind may not carry <paramref name="value" />; null when it may.</summary>
    public static KindDenial? CheckPlain(CarriedValue value)
    {
        if (value.HasLink)
            return KindDenial.LinkNotCarried;

        return value.HasPullRequest ? KindDenial.PullRequestNotCarried : null;
    }

    /// <summary>Why a new deliverable of this kind may not carry <paramref name="value" />; null when it may.</summary>
    public KindDenial? Check(CarriedValue value) => Carries switch
    {
        DeliverableCarries.Link => CheckLinkKind(value),
        DeliverableCarries.PullRequest => CheckPullRequestKind(value),
        _ => CheckPlain(value),
    };

    /// <summary>Why a deliverable already of this kind may not change its link to <paramref name="link" />; null when it may.</summary>
    public KindDenial? CheckLink(string link) => Carries == DeliverableCarries.Link ? CheckLinkKind(new CarriedValue(link, string.Empty)) : CheckPlain(new CarriedValue(link, string.Empty));

    /// <summary>The kinds every new team starts with, named by Hasana until the team renames them: Link, offered, and GitHub pull request, off.</summary>
    public static IReadOnlyList<DeliverableKind> BuiltInFor(Team team) =>
    [
        new() { Team = team, Carries = DeliverableCarries.Link, Icon = DeliverableIcon.Link, IsOffered = true, IsBuiltIn = true },
        new() { Team = team, Carries = DeliverableCarries.PullRequest, Icon = DeliverableIcon.PullRequest, IsOffered = false, IsBuiltIn = true },
    ];

    /// <summary>Replaces this built-in kind, which needs its team loaded, and gives the one that takes its place, as if the team had never saved it.</summary>
    public DeliverableKind Replace()
    {
        IsReplaced = true;
        return BuiltInFor(Team).Single(kind => kind.Carries == Carries);
    }

    private KindDenial? CheckLinkKind(CarriedValue value)
    {
        if (value.HasPullRequest)
            return KindDenial.PullRequestNotCarried;

        return value.HasLink ? DenialOfLink(value.Link) : KindDenial.MissingLink;
    }

    private static KindDenial? CheckPullRequestKind(CarriedValue value)
    {
        if (value.HasLink)
            return KindDenial.LinkNotCarried;

        return value.HasPullRequest ? null : KindDenial.MissingPullRequest;
    }

    private KindDenial? DenialOfLink(string link) => DeliverableLink.Check(link, LinkHost) switch
    {
        LinkCheck.NotAWebAddress => KindDenial.NotAWebAddress,
        LinkCheck.OtherHost => KindDenial.OtherHost,
        _ => null,
    };
}

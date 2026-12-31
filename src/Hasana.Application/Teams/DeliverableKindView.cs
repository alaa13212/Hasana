using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Teams;

/// <summary>A deliverable kind as Team policies and the review request show it, with the team that owns it.</summary>
public sealed record DeliverableKindView(
    long Id,
    long TeamId,
    string TeamName,
    string Name,
    DeliverableCarries Carries,
    string LinkHost,
    DeliverableIcon Icon,
    bool IsOffered,
    bool IsBuiltIn)
{
    /// <summary>The id of the reading team's own built-in kind that gives way to this one until the team saves it; null for none.</summary>
    public long? OwnId { get; init; }

    /// <summary>Whether its team saved it itself; a built-in one then follows no team above.</summary>
    public bool IsSetByTeam { get; init; }

    /// <summary>Whether GitHub decides the deliverables of this kind.</summary>
    [JsonIgnore]
    public bool IsMirrored => Carries.IsMirrored();

    /// <summary>The view of <paramref name="kind" />, which needs its team loaded.</summary>
    public static DeliverableKindView From(DeliverableKind kind) =>
        new(kind.Id, kind.TeamId, kind.Team.Name, kind.Name, kind.Carries, kind.LinkHost, kind.Icon, kind.IsOffered, kind.IsBuiltIn) { IsSetByTeam = kind.IsSetByTeam };

    /// <summary>The views of <paramref name="counting" />, the kinds that count for a team, each with its team loaded, where <paramref name="own" /> are the ones the team has itself.</summary>
    public static IReadOnlyList<DeliverableKindView> ListOf(IReadOnlyList<DeliverableKind> counting, IReadOnlyList<DeliverableKind> own) =>
        counting.Select(kind => From(kind) with
        {
            OwnId = kind.IsBuiltIn && !own.Contains(kind) ? own.FirstOrDefault(other => other.IsBuiltIn && other.Carries == kind.Carries)?.Id : null,
        }).ToList();

    /// <summary>The kind <paramref name="form" /> adds to its own team, under <paramref name="id" /> until the server gives it one.</summary>
    public static DeliverableKindView From(DeliverableKindForm form, long id) =>
        new DeliverableKindView(id, form.TeamId, string.Empty, string.Empty, form.Carries, string.Empty, form.Icon, form.IsOffered, false).With(form);

    /// <summary>Whether saving a form for the kind with <paramref name="kindId" /> changes what this one shows.</summary>
    public bool IsChangedAs(long? kindId) => kindId is not null && (Id == kindId || OwnId == kindId);

    /// <summary>The kind as <paramref name="form" /> changes it, the form's team's own from then on.</summary>
    public DeliverableKindView With(DeliverableKindForm form) => this with { Id = form.Id ?? Id, TeamId = form.TeamId, OwnId = null, IsSetByTeam = true, Name = form.Name.Trim(), LinkHost = form.LinkHost.Trim(), Icon = form.Icon, IsOffered = form.IsOffered };
}

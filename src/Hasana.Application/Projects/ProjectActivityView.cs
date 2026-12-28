using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>One entry of a project's activity history, with who made the change.</summary>
/// <param name="FromVisibility">The value before a Visibility change, as <paramref name="FromOwner" /> is before an owner change.</param>
/// <param name="RevisionId">The id to ask <see cref="IProjectOverviewService.GetDescriptionChangesAsync" /> by, for a description change.</param>
public sealed record ProjectActivityView(ActorSummary Actor, DateTimeOffset At, ProjectActivityKind Kind, ItemVisibility? FromVisibility, ItemVisibility? ToVisibility, long? RevisionId = null, PersonSummary? FromOwner = null, PersonSummary? ToOwner = null) : IActivityEntry
{
    public long Id { get; init; }

    /// <summary>The Status cadence before a cadence change.</summary>
    public StatusCadence? FromCadence { get; init; }

    /// <summary>The Status cadence after a cadence change.</summary>
    public StatusCadence? ToCadence { get; init; }

    /// <summary>The person whose role changed.</summary>
    public PersonSummary? RolePerson { get; init; }

    /// <summary>The role's label before, the name of the Key resource taken off, the title of the Status update deleted, or the name of the Form that sends elsewhere.</summary>
    public string? FromLabelOrName { get; init; }

    /// <summary>The role's label after, the name of the Key resource added or restored, the title of the Status update posted, what a Recorded decision decided, the name of the Milestone, Form or Rule, or that of the team whose Intake a Form came to send to, null for nobody.</summary>
    public string? ToLabelOrName { get; init; }

    /// <summary>The Shift mode before a Shift mode change.</summary>
    public ShiftMode? FromShiftMode { get; init; }

    /// <summary>The Shift mode after a Shift mode change.</summary>
    public ShiftMode? ToShiftMode { get; init; }

    /// <summary>The date before a start date or Target finish move; null for none.</summary>
    public DateOnly? FromDate { get; init; }

    /// <summary>The date after a start date or Target finish move; null for none.</summary>
    public DateOnly? ToDate { get; init; }

    /// <summary>The view of an entry, whose people and Rule are loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static ProjectActivityView From(ProjectActivity entry, ProjectActivityReadout readout) =>
        new(ActorSummary.OfEntry(entry, readout.IsRuleKnown), entry.At, entry.Kind, entry.FromVisibility, entry.ToVisibility, readout.RevisionId,
            entry.FromOwner is null ? null : PersonSummary.From(entry.FromOwner), entry.ToOwner is null ? null : PersonSummary.From(entry.ToOwner))
        {
            Id = entry.Id,
            RolePerson = entry.RolePerson is null ? null : PersonSummary.From(entry.RolePerson),
            FromCadence = entry.FromCadence,
            ToCadence = entry.ToCadence,
            FromLabelOrName = entry.FromLabelOrName,
            ToLabelOrName = entry.ToLabelOrName,
            FromShiftMode = entry.FromShiftMode,
            ToShiftMode = entry.ToShiftMode,
            FromDate = entry.FromDate,
            ToDate = entry.ToDate,
        };
}

using Hasana.Application.People;
using Hasana.Application.RichText;
using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Goals;

/// <summary>A goal's page: what the goal is, whether the caller may change it, and its latest activity.</summary>
/// <param name="TeamId">The id of the goal's team; null for an Organisation goal, as is <paramref name="TeamName" />.</param>
public sealed record GoalDetail(
    long Id,
    string Name,
    long? TeamId,
    string? TeamName,
    PersonSummary? Owner,
    GoalPeriod Period,
    bool IsOverdue,
    bool CanEdit,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<GoalActivityView> LatestActivity,
    bool HasMoreActivity,
    GoalCalendar Calendar) : IDescribedItem
{
    /// <summary>Which writing of the description it is.</summary>
    public int DescriptionVersion { get; init; }

    /// <summary>Whether the caller may delete the goal.</summary>
    public bool CanDelete { get; init; }

    /// <summary>Who may read the goal.</summary>
    public ItemVisibility Visibility { get; init; }

    /// <summary>The result of a closed goal, or what the last Status update with an open status says of an open one; null for none.</summary>
    public GoalStatus? Status { get; init; }

    /// <summary>Whether the goal is closed, and its measure, value, connections and weights stand still.</summary>
    public bool IsClosed { get; init; }

    /// <summary>How often the goal owes a Status update while it is open.</summary>
    public StatusCadence StatusCadence { get; init; }

    /// <summary>The goal's Goal members, by name.</summary>
    public IReadOnlyList<PersonSummary> Members { get; init; } = [];

    /// <summary>Whether the caller may make a goal under this one.</summary>
    public bool CanAddSubgoals { get; init; }

    /// <summary>The page once <paramref name="edit" /> is made to the goal.</summary>
    public GoalDetail With(GoalEditBase edit) => edit switch
    {
        GoalEditBase.ToName named => this with { Name = named.Name },
        GoalEditBase.ToOwner named => this with { Owner = named.Owner },
        GoalEditBase.ToPeriod moved => this with { Period = moved.Period, IsOverdue = !IsClosed && moved.Period.IsPastOn(moved.Today) },
        GoalEditBase.ToStatus said => GoalStatusUpdate.IsOpen(said.Status) ? this with { Status = said.Status } : Closed(said.Status),
        GoalEditBase.ToOpen => Closed(null),
        GoalEditBase.ToCadence owed => this with { StatusCadence = owed.Cadence },
        GoalEditBase.ToVisibility made => this with { Visibility = made.Visibility },
        _ => this,
    };

    /// <summary>The page once the goal is closed with <paramref name="result" />, or reopened for null.</summary>
    public GoalDetail Closed(GoalStatus? result) => this with
    {
        Status = result,
        IsClosed = result is not null,
        IsOverdue = result is null && Period.IsPastOn(Calendar.Today),
        CanAddSubgoals = CanAddSubgoals && result is null,
    };

    /// <summary>The page once <paramref name="person" /> is a Goal member.</summary>
    public GoalDetail WithMember(PersonSummary person) => this with { Members = [.. Members.Where(member => member.Id != person.Id), person] };

    /// <summary>The page once the person with <paramref name="personId" /> is no Goal member.</summary>
    public GoalDetail WithoutMember(long personId) => this with { Members = Members.Where(member => member.Id != personId).ToList() };

    /// <summary>The page of <paramref name="goal" />, whose team, owner and members with their people are loaded, with what <paramref name="readout" /> holds.</summary>
    public static GoalDetail From(Goal goal, GoalReadout readout) =>
        new(goal.Id, goal.Name, goal.TeamId, goal.Team?.Name, goal.Owner is null ? null : PersonSummary.From(goal.Owner), goal.Period, !goal.IsClosed && goal.Period.IsPastOn(readout.Calendar.Today),
            readout.CanEdit, readout.Description, readout.DescriptionHtml, readout.LatestActivity, readout.HasMoreActivity, readout.Calendar)
        {
            DescriptionVersion = goal.DescriptionVersion,
            CanDelete = readout.CanDelete,
            CanAddSubgoals = readout.CanAddSubgoals,
            Visibility = goal.Visibility,
            Status = readout.Status,
            IsClosed = goal.IsClosed,
            StatusCadence = goal.StatusCadence,
            Members = PersonSummary.ByName(goal.Members.Select(member => member.Person)),
        };
}

/// <summary>What a goal's page adds to the goal: whether the caller may change it and delete it, its description as shown to them, its latest activity, what picking a period needs and its status.</summary>
public sealed record GoalReadout(
    bool CanEdit,
    bool CanDelete,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<GoalActivityView> LatestActivity,
    bool HasMoreActivity,
    GoalCalendar Calendar,
    GoalStatus? Status)
{
    /// <summary>Whether the caller may make a goal under it.</summary>
    public bool CanAddSubgoals { get; init; }
}

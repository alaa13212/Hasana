using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A change a person makes to a project in place, which every view of the project can show before the server has it.</summary>
/// <param name="ProjectId">The id of the project changed.</param>
public abstract record ProjectEditBase(long ProjectId)
{
    /// <summary>The start date, the Target finish or both are set on <paramref name="Today" />; one left out stays.</summary>
    public sealed record ToDates(long ProjectId, DateUpdate? Start, DateUpdate? TargetFinish, DateOnly Today) : ProjectEditBase(ProjectId)
    {
        /// <summary>The start date once the change is made to <paramref name="start" />.</summary>
        public DateOnly? StartFrom(DateOnly? start) => Start is null ? start : Start.Date;

        /// <summary>The Target finish once the change is made to <paramref name="targetFinish" />.</summary>
        public DateOnly? TargetFinishFrom(DateOnly? targetFinish) => TargetFinish is null ? targetFinish : TargetFinish.Date;
    }

    /// <summary>The project is renamed to <paramref name="Name" />.</summary>
    public sealed record ToName(long ProjectId, string Name) : ProjectEditBase(ProjectId);

    /// <summary>Another Project owner is named; null for nobody.</summary>
    public sealed record ToOwner(long ProjectId, PersonSummary? Owner) : ProjectEditBase(ProjectId);

    /// <summary>A Status update says how the project is going.</summary>
    public sealed record ToStatus(long ProjectId, StatusUpdateValue Status) : ProjectEditBase(ProjectId);

    /// <summary>Another team owns the project.</summary>
    public sealed record ToTeam(long ProjectId, long TeamId, string TeamName) : ProjectEditBase(ProjectId)
    {
        /// <summary>What the person answered about those who lose their Project role or required review; null when nobody was listed.</summary>
        public StandingLossAnswer? Losses { get; init; }
    }
}

namespace Hasana.Application.ActivityGrids;

/// <summary>The project, team or portfolio an Activity grid is on, by its id, or the organisation, which has none.</summary>
public readonly record struct ActivityGridSubject(ActivityGridSubjectKind Kind, long Id)
{
    /// <summary>The whole organisation.</summary>
    public static ActivityGridSubject Organisation { get; } = new(ActivityGridSubjectKind.Organisation, 0);
}

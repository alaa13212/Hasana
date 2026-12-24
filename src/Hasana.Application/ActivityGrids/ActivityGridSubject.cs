namespace Hasana.Application.ActivityGrids;

/// <summary>The project, team or portfolio an Activity grid is on, by its id.</summary>
public readonly record struct ActivityGridSubject(ActivityGridSubjectKind Kind, long Id);

namespace Hasana.Application.Projects;

/// <summary>Which of a project's settings the caller may change.</summary>
/// <param name="CanEdit">Whether the caller works on the owning team's projects, which lets them change the custom fields, tags and visibility.</param>
/// <param name="CanDelete">Whether the caller may delete the project.</param>
public sealed record ProjectRights(bool CanEdit, bool CanDelete);

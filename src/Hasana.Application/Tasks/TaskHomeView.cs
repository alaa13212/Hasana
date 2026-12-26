using Hasana.Application.Sections;

namespace Hasana.Application.Tasks;

/// <summary>A project a task lives in and the section it sits in there, null for none.</summary>
/// <param name="CanEdit">Whether the caller works on the project's team's projects.</param>
/// <param name="IsInherited">Whether a subtask lives there only because a task above it does; it then sits in no section there.</param>
public sealed record TaskHomeView(long ProjectId, string ProjectName, long? SectionId, string? SectionName, bool CanEdit, bool IsInherited = false)
{
    /// <summary>The project's named sections in order, without their tasks; none for a caller who may not move the task between them.</summary>
    public IReadOnlyList<SectionView> Sections { get; init; } = [];

    /// <summary>The view of <paramref name="home" />, which the caller may edit when <paramref name="canEdit" />; an inherited home sits in no section.</summary>
    public static TaskHomeView From(TaskHomePlace home, bool canEdit) =>
        home.IsInherited
            ? new TaskHomeView(home.ProjectId, home.ProjectName, null, null, canEdit, true)
            : new TaskHomeView(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName, canEdit);

    /// <summary>This home with the project's named sections.</summary>
    public TaskHomeView WithSections(IEnumerable<SectionHeading> sections) => this with { Sections = sections.Select(section => SectionView.From(section, [])).ToList() };
}

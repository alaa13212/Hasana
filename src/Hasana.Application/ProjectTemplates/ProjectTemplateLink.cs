namespace Hasana.Application.ProjectTemplates;

/// <summary>Where a project template's page lives.</summary>
public static class ProjectTemplateLink
{
    /// <summary>The path of a project template's page.</summary>
    public static string PathOf(long templateId) => $"/project-templates/{templateId}";
}

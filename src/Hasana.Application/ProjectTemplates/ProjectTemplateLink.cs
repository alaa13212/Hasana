namespace Hasana.Application.ProjectTemplates;

/// <summary>Where a project template's page lives.</summary>
public static class ProjectTemplateLink
{
    /// <summary>The part of a path that leads to the Rules of a project template.</summary>
    public const string RULES_SEGMENT = "rules";

    /// <summary>The part of a path that leads to the Forms of a project template.</summary>
    public const string FORMS_SEGMENT = "forms";

    /// <summary>The part of a path that leads to the Task templates of a project template.</summary>
    public const string TASK_TEMPLATES_SEGMENT = "task-templates";

    /// <summary>The path of a project template's page.</summary>
    public static string PathOf(long templateId) => $"/project-templates/{templateId}";

    /// <summary>The path where a new Rule of a project template is made.</summary>
    public static string NewRulePathOf(long templateId) => $"{PathOf(templateId)}/{RULES_SEGMENT}/new";

    /// <summary>The path of a Rule of a project template.</summary>
    public static string RulePathOf(long templateId, long partId) => $"{PathOf(templateId)}/{RULES_SEGMENT}/{partId}";

    /// <summary>The path of a Form of a project template.</summary>
    public static string FormPathOf(long templateId, long partId) => $"{PathOf(templateId)}/{FORMS_SEGMENT}/{partId}";

    /// <summary>The path of a Task template of a project template.</summary>
    public static string TaskTemplatePathOf(long templateId, long taskTemplateId) => $"{PathOf(templateId)}/{TASK_TEMPLATES_SEGMENT}/{taskTemplateId}";
}

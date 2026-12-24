using Hasana.Application.Tasks;

namespace Hasana.Application.TaskTemplates;

/// <summary>What a Task template's page shows of one of its tasks besides what the template itself holds.</summary>
public sealed record TemplateTaskReadout(
    string Description,
    string DescriptionHtml,
    bool IsPersonGone,
    IReadOnlyList<TaskFieldView> Fields,
    IReadOnlyList<TagSummary> Tags,
    IReadOnlyList<TemplateProject> Projects);

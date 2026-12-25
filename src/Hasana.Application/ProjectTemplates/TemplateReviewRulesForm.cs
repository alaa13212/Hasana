using Hasana.Application.Projects;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What setting the review rules of a project template asks: the template and each rule as it should stand.</summary>
public sealed class TemplateReviewRulesForm
{
    public long TemplateId { get; set; }

    /// <summary>The rules, for no project yet.</summary>
    public ReviewRulesForm Rules { get; set; } = new();
}

using Hasana.Application.Rules;
using Hasana.Application.Validation;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What saving a Rule of a project template asks: the template and the Rule, which names the project that will be made as its own.</summary>
public sealed class TemplateRuleForm : ICompositeForm
{
    public long TemplateId { get; set; }

    public RuleForm Rule { get; set; } = new();

    IEnumerable<object> ICompositeForm.Parts => RefusalRules.FormsOf(Rule);
}

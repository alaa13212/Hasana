using Hasana.Application.Filtering;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>The project template with <paramref name="templateId" />, as what a Rule belongs to.</summary>
internal sealed class TemplateRuleHome(long templateId, IProjectTemplatePartService parts, ITaskFilterService filters) : IRuleHome
{
    public bool IsTemplate => true;

    public RuleHolder Holder => RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID);

    public string ListPath => ProjectTemplateLink.PathOf(templateId);

    public Task<ProjectRules> ReadRulesAsync(CancellationToken cancellationToken) => parts.GetRulesAsync(templateId, cancellationToken);

    public Task<RuleChoices> ReadChoicesAsync(long? ruleId, CancellationToken cancellationToken) => parts.GetRuleChoicesAsync(templateId, ruleId, cancellationToken);

    public async Task<FilterChoices> ReadConditionChoicesAsync(RuleChoices offered, CancellationToken cancellationToken) => (await filters.GetChoicesAsync(projectId: null, cancellationToken)) with
    {
        Projects = [],
        Sections = offered.Sections.Select(FilterChoice.From).ToList(),
        Tags = offered.Tags,
        Forms = offered.Forms,
        Fields = offered.Fields.Select(field => new FilterCustomField(field.Name, field.Kind, field.Options.Select(option => option.Name).ToList())).ToList(),
    };

    public Task<SavedRule> SaveAsync(RuleForm form) => parts.SaveRuleAsync(new TemplateRuleForm { TemplateId = templateId, Rule = form }, CancellationToken.None);

    public Task SetOnAsync(long ruleId, bool isOn) => parts.SwitchPartAsync(new TemplatePartSwitchForm { PartId = ruleId, IsOn = isOn }, CancellationToken.None);
}

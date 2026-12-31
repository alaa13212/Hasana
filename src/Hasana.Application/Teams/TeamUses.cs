using Hasana.Application.Rules;

namespace Hasana.Application.Teams;

/// <summary>What names a team from elsewhere: Rules, and the Task templates and Forms that assign tasks to it or have it approve what is expected.</summary>
/// <param name="TemplatesAndForms">The Task templates and Forms the caller may read, by what they belong to.</param>
/// <param name="HiddenCount">How many Task templates and Forms the caller may not read.</param>
public sealed record TeamUses(RulesAndFormsInUse Rules, IReadOnlyList<TeamRuleInTemplate> TemplateRules, IReadOnlyList<TeamUse> TemplatesAndForms, int HiddenCount)
{
    /// <summary>How many Rules of project templates the caller may not read.</summary>
    public int HiddenTemplateRuleCount { get; init; }

    /// <summary>What <paramref name="readout" /> found.</summary>
    public static TeamUses From(TeamUsesReadout readout) => new(
        readout.Rules,
        readout.TemplateRules,
        readout.TemplatesAndForms.OrderBy(use => use.HolderName, StringComparer.CurrentCultureIgnoreCase).ThenBy(use => use.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
        readout.TemplatesAndFormsCount - readout.TemplatesAndForms.Count)
    {
        HiddenTemplateRuleCount = readout.TemplateRuleCount - readout.TemplateRules.Count,
    };
}

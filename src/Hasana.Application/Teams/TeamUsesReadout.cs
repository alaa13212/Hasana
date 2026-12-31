using Hasana.Application.Rules;

namespace Hasana.Application.Teams;

/// <summary>What <see cref="TeamUses" /> are made of: the Rules, the Rules of project templates and the Task templates and Forms the caller may read.</summary>
public readonly record struct TeamUsesReadout(RulesAndFormsInUse Rules, IReadOnlyList<TeamRuleInTemplate> TemplateRules, IReadOnlyList<TeamUse> TemplatesAndForms)
{
    /// <summary>How many Rules of project templates name the team, those the caller may not read included.</summary>
    public required int TemplateRuleCount { get; init; }

    /// <summary>How many Task templates and Forms assign to the team or have it approve what is expected, those the caller may not read included.</summary>
    public required int TemplatesAndFormsCount { get; init; }
}

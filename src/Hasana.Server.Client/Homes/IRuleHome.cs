using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Homes;

/// <summary>What a Rule that is read or changed belongs to: a project, an Intake, the My Tasks of whoever is signed in, or a project template, whose Rules never run.</summary>
public interface IRuleHome
{
    /// <summary>Whether it is a project template.</summary>
    bool IsTemplate { get; }

    /// <summary>The project, Intake or person itself; for a template the project that will be made from it.</summary>
    RuleHolder Holder { get; }

    /// <summary>The path of the page that lists its Rules.</summary>
    string ListPath { get; }

    /// <summary>Its Rules in their order.</summary>
    Task<ProjectRules> ReadRulesAsync(CancellationToken cancellationToken);

    /// <summary>Everything the Rule with <paramref name="ruleId" /> can name; null for a new one.</summary>
    Task<RuleChoices> ReadChoicesAsync(long? ruleId, CancellationToken cancellationToken);

    /// <summary>What the conditions of a Rule that can name <paramref name="offered" /> can ask.</summary>
    Task<FilterChoices> ReadConditionChoicesAsync(RuleChoices offered, CancellationToken cancellationToken);

    /// <summary>Makes a Rule or replaces what one holds.</summary>
    Task<SavedRule> SaveAsync(RuleForm form);

    /// <summary>Switches the Rule with <paramref name="ruleId" /> on or off.</summary>
    Task SetOnAsync(long ruleId, bool isOn);
}

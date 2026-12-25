using Hasana.Domain.Rules;

namespace Hasana.Application.Teams;

/// <summary>A Rule of a team's Intake as one entry of the policy change list keeps it.</summary>
/// <param name="IsEdited">Whether what the Rule does was saved again.</param>
public sealed record IntakeRuleRecord(string Name, bool IsOn, bool IsEdited)
{
    /// <summary>The record of <paramref name="rule" /> as it is now.</summary>
    public static IntakeRuleRecord From(Rule rule) => new(rule.Name, rule.IsOn, IsEdited: false);

    /// <summary>The record stored as <paramref name="values" />.</summary>
    public static IntakeRuleRecord From(IReadOnlyList<string> values) => new(values[0], bool.Parse(values[1]), bool.Parse(values[2]));

    /// <summary>The values the change list stores, one string per part.</summary>
    public string[] ToValues() => [Name, IsOn.ToString(), IsEdited.ToString()];
}

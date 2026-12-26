using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>What a Rule is made in, with the sections of a project or a person in their order.</summary>
public readonly record struct RulePlace(RuleHolder Holder, IReadOnlyList<RuleSection> Sections)
{
    /// <summary>The question a ready Rule asks the Requester, in the language of whoever makes it.</summary>
    public string Question { get; init; } = string.Empty;
}

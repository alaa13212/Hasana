using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>The project a Rule is made in, with its sections in their order.</summary>
public readonly record struct RulePlace(long ProjectId, IReadOnlyList<RuleSection> Sections);

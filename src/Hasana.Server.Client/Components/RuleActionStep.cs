using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>An action to show, the one at <paramref name="Index" /> of <paramref name="Part" />, counting from 0.</summary>
public readonly record struct RuleActionStep<TAction, TBranch>(RuleOutline<TAction, TBranch> Part, TAction Action, int Index) where TBranch : class, IRuleBranch<TAction, TBranch>
{
    /// <summary>Its place in the whole Rule, counting from 0.</summary>
    public int Place => Part.ActionsBefore + Index;
}

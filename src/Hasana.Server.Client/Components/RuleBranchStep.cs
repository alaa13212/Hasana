using Hasana.Application.Rules;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The heading of a Branch to show, with the button that folds what it holds.</summary>
public readonly record struct RuleBranchStep<TAction, TBranch>(RuleOutline<TAction, TBranch> Branch, RenderFragment Fold) where TBranch : class, IRuleBranch<TAction, TBranch>;

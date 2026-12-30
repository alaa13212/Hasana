using Hasana.Application.Extensions;
using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>A Rule, or one of its Branches, with where all in it stands in the whole Rule read from the top.</summary>
public sealed class RuleOutline<TAction, TBranch> where TBranch : class, IRuleBranch<TAction, TBranch>
{
    /// <summary>The Branch; null for the Rule itself.</summary>
    public TBranch? Branch { get; private init; }

    /// <summary>What the Rule or the Branch does.</summary>
    public required IRuleSteps<TAction, TBranch> Steps { get; init; }

    /// <summary>Which Branch of the whole Rule it is, counting from 1; 0 for the Rule itself.</summary>
    public int Position { get; private init; }

    /// <summary>What kind of Branch it is; meaningless for the Rule itself.</summary>
    public RuleBranchKind Kind { get; private init; }

    /// <summary>Its number in its set after those of the Branches it is in, such as 2.1; empty for the Rule itself.</summary>
    public string Number { get; private init; } = string.Empty;

    /// <summary>How deep it is; 0 for the Rule itself.</summary>
    public int Level { get; private init; }

    /// <summary>How many actions of the whole Rule stand before its first.</summary>
    public int ActionsBefore { get; private init; }

    /// <summary>The Branches right within it.</summary>
    public IReadOnlyList<RuleOutline<TAction, TBranch>> Branches { get; private set; } = [];

    /// <summary>What tells the Branch from the others wherever it is moved; empty for the Rule itself.</summary>
    public Guid Key => Branch?.Id ?? Guid.Empty;

    /// <summary>The whole Rule <paramref name="rule" />.</summary>
    public static RuleOutline<TAction, TBranch> Of(IRuleSteps<TAction, TBranch> rule)
    {
        RuleOutline<TAction, TBranch> root = new() { Steps = rule };
        root.ReadBranches(0, rule.Actions.Count);
        return root;
    }

    /// <summary>It and every Branch in it, read from the top.</summary>
    public IEnumerable<RuleOutline<TAction, TBranch>> WithAllInside() => Branches.SelectMany(branch => branch.WithAllInside()).Prepend(this);

    /// <summary>The Branches that <paramref name="branch" /> of this Rule is within, itself left out.</summary>
    public IEnumerable<RuleOutline<TAction, TBranch>> Around(RuleOutline<TAction, TBranch> branch) => WithAllInside().Where(part => part.Level > 0 && branch.Number.StartsWith(part.Number + ".", StringComparison.Ordinal));

    /// <summary>Reads the Branches right within, before which come <paramref name="branchesBefore" /> Branches and <paramref name="actionsBefore" /> actions.</summary>
    private void ReadBranches(int branchesBefore, int actionsBefore)
    {
        List<RuleOutline<TAction, TBranch>> branches = [];
        foreach ((int index, TBranch branch) in Steps.Branches.Index())
        {
            RuleOutline<TAction, TBranch> read = new()
            {
                Branch = branch,
                Steps = branch,
                Position = branchesBefore + 1,
                Kind = RuleStepsExtensions.KindAt(index, branch.IsOtherwise),
                Number = Level == 0 ? $"{index + 1}" : $"{Number}.{index + 1}",
                Level = Level + 1,
                ActionsBefore = actionsBefore,
            };
            read.ReadBranches(branchesBefore + 1, actionsBefore + branch.Actions.Count);
            branches.Add(read);
            branchesBefore += 1 + branch.BranchesInside().Count();
            actionsBefore += branch.ActionsInside().Count();
        }

        Branches = branches;
    }
}

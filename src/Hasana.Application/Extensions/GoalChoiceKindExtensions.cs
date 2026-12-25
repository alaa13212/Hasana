using Hasana.Application.Goals;
using Hasana.Domain.Goals;

namespace Hasana.Application.Extensions;

public static class GoalChoiceKindExtensions
{
    /// <summary>What kind of item a choice of <paramref name="kind" /> connects.</summary>
    public static GoalItemKind ToItemKind(this GoalChoiceKind kind) => kind switch
    {
        GoalChoiceKind.Goal => GoalItemKind.Goal,
        GoalChoiceKind.Portfolio => GoalItemKind.Portfolio,
        _ => GoalItemKind.Project,
    };
}

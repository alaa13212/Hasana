using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>How the Expected deliverables in one state look: the state that names their group, the element id of the group's list, and the class and icon of the circle before each, null for none.</summary>
public sealed record ExpectedStateLook(ExpectedState Group, string ListId, string? MarkClass, IconName? Icon)
{
    /// <summary>The states that name a group, in the order the groups stand.</summary>
    public static IReadOnlyList<ExpectedState> Groups { get; } = [ExpectedState.Missing, ExpectedState.InReview, ExpectedState.Delivered, ExpectedState.NotNeeded];

    /// <summary>The look of <paramref name="state" />.</summary>
    public static ExpectedStateLook Of(ExpectedState state) => state switch
    {
        ExpectedState.Missing => new ExpectedStateLook(state, "expected-list", null, null),
        ExpectedState.SentBack => new ExpectedStateLook(ExpectedState.Missing, "expected-list", "is-sent-back", IconName.Pencil),
        ExpectedState.InReview => new ExpectedStateLook(state, "expected-in-review", "is-in-review", IconName.Clock),
        ExpectedState.Delivered => new ExpectedStateLook(state, "expected-delivered", "is-delivered", IconName.Check),
        ExpectedState.NotNeeded => new ExpectedStateLook(state, "expected-not-needed", "is-not-needed", IconName.Minus),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };
}

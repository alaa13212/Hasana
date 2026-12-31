using Hasana.Domain.Reviews;

namespace Hasana.Server.Client.Components;

/// <summary>How the Expected deliverables in one state look: the element id of their group's list, and the class and icon of the circle before each, null for none.</summary>
public sealed record ExpectedStateLook(string ListId, string? MarkClass, IconName? Icon)
{
    /// <summary>The look of <paramref name="state" />.</summary>
    public static ExpectedStateLook Of(ExpectedState state) => state switch
    {
        ExpectedState.Missing => new ExpectedStateLook("expected-list", null, null),
        ExpectedState.Delivered => new ExpectedStateLook("expected-delivered", "is-delivered", IconName.Check),
        ExpectedState.NotNeeded => new ExpectedStateLook("expected-not-needed", "is-not-needed", IconName.Minus),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };
}

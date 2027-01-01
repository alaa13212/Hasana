using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Tests;

public sealed class ActivityKindTests
{
    [Fact]
    public void Every_activity_kind_declares_its_visibility_target()
    {
        foreach (ActivityKind kind in Enum.GetValues<ActivityKind>())
        {
            ActivityTarget target = kind.Target();
            Assert.True(Enum.IsDefined(target), $"{kind} mapped to undefined target {target}.");
        }
    }

    [Fact]
    public void An_unmapped_activity_kind_throws_at_runtime() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ((ActivityKind)999).Target());
}

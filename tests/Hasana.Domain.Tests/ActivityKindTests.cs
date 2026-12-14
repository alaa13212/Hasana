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

    [Theory]
    [InlineData(ActivityKind.SubtaskAdded)]
    [InlineData(ActivityKind.SubtaskMoved)]
    [InlineData(ActivityKind.SubtaskSectioned)]
    public void Subtask_activity_kinds_name_the_task_itself(ActivityKind kind) =>
        Assert.Equal(ActivityTarget.Task, kind.Target());

    [Fact]
    public void An_unmapped_activity_kind_throws_at_runtime() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ((ActivityKind)999).Target());
}

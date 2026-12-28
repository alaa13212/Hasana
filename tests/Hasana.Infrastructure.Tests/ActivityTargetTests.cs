using Hasana.Domain.Activity;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tests;

public sealed class ActivityTargetTests
{
    [Fact]
    public void Every_item_that_an_entry_names_is_either_checked_or_said_to_need_no_check() =>
        Assert.Equal(Enum.GetValues<ActivityTarget>().Order(), ActivityQueryExtensions.CHECKED_TARGETS.Concat(ActivityQueryExtensions.UNCHECKED_TARGETS).Order());
}

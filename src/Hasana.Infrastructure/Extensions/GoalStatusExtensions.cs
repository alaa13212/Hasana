using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Extensions;

internal static class GoalStatusExtensions
{
    private const int MAX_STATUS_LENGTH = 20;

    /// <summary>Stores a goal's status as its name.</summary>
    public static void HasGoalStatus<TStatus>(this PropertyBuilder<TStatus> status) => status.HasConversion<string>().HasMaxLength(MAX_STATUS_LENGTH);
}

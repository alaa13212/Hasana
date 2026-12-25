using Hasana.Application.Filtering;
using Hasana.Domain.Extensions;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers that change what a condition names.</summary>
internal static class FilterConditionExtensions
{
    /// <summary>Has <paramref name="condition" /> name, for each id it names, the one <paramref name="rename" /> gives.</summary>
    public static void RenameIds(this FilterCondition condition, Func<long, long> rename) =>
        condition.Values = condition.NamedIds().Select(id => rename(id).ToInvariantString()).ToList();
}

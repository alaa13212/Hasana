using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class DeliverableKindQueryExtensions
{
    /// <summary>The kinds that count for their teams, without the replaced ones.</summary>
    public static IQueryable<DeliverableKind> Current(this IQueryable<DeliverableKind> kinds) => kinds.Where(kind => !kind.IsReplaced);
}

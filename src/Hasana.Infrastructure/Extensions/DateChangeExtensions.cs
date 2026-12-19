using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Extensions;

internal static class DateChangeExtensions
{
    /// <summary>Who <paramref name="change" /> concerns.</summary>
    public static DueDateNotice ToNotice(this DateChange change) => new(change.ActorId, change.ShouldTellRequester, change.DidPassRequested);
}

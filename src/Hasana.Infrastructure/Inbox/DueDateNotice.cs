using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Who a change of a Due date concerns, and how the date moved.</summary>
internal readonly record struct DueDateNotice(bool ShouldTellRequester, bool DidPassRequested, DateMove Due)
{
    public static DueDateNotice From(IDueDateConcern change) => new(change.ShouldTellRequester, change.DidPassRequested, change.Due);
}

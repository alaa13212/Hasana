using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>A way notices leave Hasana for their recipients besides the Inbox; every registered channel is handed the notices of a change, one for each person and task, with what else the change told that person of the task behind it, and every reminder. None is handed what an Appreciation tells, which stays in the Inbox whatever its recipient chose.</summary>
public interface INoticeChannel
{
    /// <summary>Takes on <paramref name="notices" />, adding only what is to be saved with the change that produced them; nothing leaves Hasana before that is saved.</summary>
    Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken);

    /// <summary>Keeps <paramref name="behind" />, what a later part of the same change tells, behind the items in the Inbox they stand behind, for those the channel is yet to send.</summary>
    Task KeepBehindAsync(IReadOnlyList<InboxItem> behind, CancellationToken cancellationToken);
}

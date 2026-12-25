namespace Hasana.Application.Inbox;

/// <summary>A way notices leave Hasana for their recipients besides the Inbox; every registered channel is handed the notices of a change, one for each person and task, with what else the change told that person of the task behind it, and every reminder.</summary>
public interface INoticeChannel
{
    /// <summary>Takes on <paramref name="notices" />, adding only what is to be saved with the change that produced them; nothing leaves Hasana before that is saved.</summary>
    Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken);
}

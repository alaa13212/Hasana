using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

/// <summary>Sends to the Push devices that are not quiet, while push is on for the organisation.</summary>
internal sealed class PushOutlet(HasanaDbContext db, IPushSender sender, TimeProvider clock) : INoticeOutlet
{
    public NoticeChannel Channel => NoticeChannel.Push;

    public int MaxAtOnce => 8;

    public IQueryable<NoticeDelivery> Free(IQueryable<NoticeDelivery> deliveries) => deliveries;

    public FormattableString Hold(long receiverId) => $"SELECT 1 FROM push_devices WHERE id = {receiverId} FOR NO KEY UPDATE";

    public async Task<INoticeReceiver?> FindAsync(long receiverId, CancellationToken cancellationToken)
    {
        PushDevice? device = await db.PushDevices.AsNoTracking()
            .SingleOrDefaultAsync(target => target.Id == receiverId && db.Organisations.Any(organisation => organisation.IsPushOn), cancellationToken);
        return device is null || device.IsQuiet(clock.GetUtcNow()) ? null : new Receiver(db, sender, device);
    }

    public Task NoteSendingAsync(long receiverId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task PauseAsync(long receiverId, DateTimeOffset until, CancellationToken cancellationToken) =>
        db.NoticeDeliveries.Where(waiting => waiting.Channel == NoticeChannel.Push && waiting.ReceiverId == receiverId && waiting.DueAt < until)
            .ExecuteUpdateAsync(set => set.SetProperty(waiting => waiting.DueAt, until), cancellationToken);

    /// <summary>One Push device.</summary>
    private sealed class Receiver(HasanaDbContext db, IPushSender sender, PushDevice device) : INoticeReceiver
    {
        public bool CanNamePrivateWork => true;

        public async Task<SendingTrouble?> SendAsync(NoticeMessage message, CancellationToken cancellationToken)
        {
            PushOutcome outcome = await sender.SendAsync(device, PushMessage.From(message), cancellationToken);
            if (outcome.Result == PushResult.Gone)
                await ForgetAddressAsync(cancellationToken);

            return outcome.Result == PushResult.Trouble ? new SendingTrouble(outcome.Reason ?? string.Empty, outcome.RetryAfter) : null;
        }

        /// <summary>Drops the address its push service no longer knows, unless the device gave another meanwhile.</summary>
        private Task ForgetAddressAsync(CancellationToken cancellationToken) =>
            db.PushDevices.Where(gone => gone.Id == device.Id && gone.Address == device.Address).ExecuteUpdateAsync(set => set.SetProperty(gone => gone.Address, (string?)null), cancellationToken);
    }
}

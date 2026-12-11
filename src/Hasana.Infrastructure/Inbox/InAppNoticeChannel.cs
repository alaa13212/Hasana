using Hasana.Application.Inbox;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Delivers notices to the recipients' Inboxes.</summary>
internal sealed class InAppNoticeChannel(HasanaDbContext db) : INoticeChannel
{
    public Task DeliverAsync(Notice notice, IReadOnlyList<Person> recipients, CancellationToken cancellationToken)
    {
        foreach (Person recipient in recipients)
        {
            db.InboxItems.Add(new InboxItem
            {
                RecipientId = recipient.Id,
                Queue = notice.Kind.Queue(),
                Kind = notice.Kind,
                ActorId = notice.ActorId,
                TaskId = notice.TaskId,
                Comment = notice.Comment,
                TeamId = notice.TeamId,
                CreatedAt = notice.At,
            });
        }

        return Task.CompletedTask;
    }
}

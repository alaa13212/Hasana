using Hasana.Application.Inbox;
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
                Queue = InboxItem.QueueOf(notice.Kind, notice.StakeOf(recipient.Id)),
                Kind = notice.Kind,
                ActorId = notice.ActorId,
                IsByAgent = notice.IsByAgent,
                TaskId = notice.TaskId,
                AgentConnection = notice.AgentConnection,
                Comment = notice.Comment,
                TeamId = notice.TeamId,
                FileName = notice.FileName,
                RefusedItems = notice.RefusedItems,
                MappingRows = notice.MappingRows,
                AsanaProjectId = notice.AsanaProjectId,
                ProjectId = notice.ProjectId,
                PortfolioId = notice.PortfolioId,
                AccessRequestId = notice.AccessRequestId,
                CreatedAt = notice.At,
            });
        }

        return Task.CompletedTask;
    }
}

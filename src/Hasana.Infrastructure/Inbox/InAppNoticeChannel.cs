using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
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
                ActorKind = notice.ActorKind,
                TaskId = notice.TaskId,
                AgentConnection = notice.AgentConnection is { Id: 0 } connected ? connected : null,
                AgentConnectionId = notice.AgentConnection is { Id: not 0 } known ? known.Id : null,
                Comment = notice.Comment is { Id: 0 } written ? written : null,
                CommentId = notice.Comment is { Id: not 0 } saved ? saved.Id : null,
                TeamId = notice.TeamId,
                FileName = notice.FileName,
                RefusedItems = notice.RefusedItems,
                MappingRows = notice.MappingRows,
                AsanaProjectId = notice.AsanaProjectId,
                ProjectId = notice.ProjectId,
                PortfolioId = notice.PortfolioId,
                GoalId = notice.GoalId,
                AccessRequestId = notice.AccessRequestId,
                ReviewRounds = notice.ReviewRounds.Select(LinkOf).ToList(),
                DecisionRounds = notice.DecisionRounds.Select(LinkOf).ToList(),
                CreatedAt = notice.At,
            });
        }

        return Task.CompletedTask;
    }

    private static InboxItemReviewRound LinkOf(ReviewRound round) =>
        round.Id == 0 ? new InboxItemReviewRound { ReviewRound = round } : new InboxItemReviewRound { ReviewRoundId = round.Id };

    private static InboxItemDecisionRound LinkOf(DecisionRound round) =>
        round.Id == 0 ? new InboxItemDecisionRound { DecisionRound = round } : new InboxItemDecisionRound { DecisionRoundId = round.Id };
}

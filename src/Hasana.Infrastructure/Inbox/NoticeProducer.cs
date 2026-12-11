using Hasana.Application.Inbox;
using Hasana.Application.SignIn;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeProducer(HasanaDbContext db, IEnumerable<INoticeChannel> channels, ICurrentSession session, TimeProvider clock) : INoticeProducer
{
    private static readonly TeamRole[] ADDRESSED_ROLES = [TeamRole.Lead, TeamRole.Dispatcher];

    public async Task ProduceAssignedAsync(TaskItem task, long assigneeId, CancellationToken cancellationToken)
    {
        long actorId = session.RequirePersonId();
        if (assigneeId == actorId)
            return;

        Notice notice = new() { Kind = NoticeKind.Assigned, ActorId = actorId, TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync(notice, [assigneeId], cancellationToken);
    }

    public async Task ProduceMentionsAsync(Comment comment, CancellationToken cancellationToken)
    {
        long[] people = comment.Mentions.Where(mention => mention.Kind == MentionKind.Person).Select(mention => mention.TargetId).ToArray();
        long[] teams = comment.Mentions.Where(mention => mention.Kind == MentionKind.Team).Select(mention => mention.TargetId).ToArray();
        List<Addressed> addressed = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teams.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => new Addressed(membership.TeamId, membership.PersonId))
            .ToListAsync(cancellationToken);
        HashSet<long> told = people.ToHashSet();
        await DeliverAsync(Mention(comment, NoticeKind.MentionedYou), people, cancellationToken);
        foreach (long teamId in teams)
        {
            long[] leaders = addressed.Where(row => row.TeamId == teamId).Select(row => row.PersonId).Where(told.Add).ToArray();
            await DeliverAsync(Mention(comment, NoticeKind.MentionedYourTeam) with { TeamId = teamId }, leaders, cancellationToken);
        }
    }

    private static Notice Mention(Comment comment, NoticeKind kind) =>
        new() { Kind = kind, ActorId = comment.AuthorId, TaskId = comment.TaskId, At = comment.CreatedAt, Comment = comment };

    private async Task DeliverAsync(Notice notice, long[] personIds, CancellationToken cancellationToken)
    {
        long[] wanted = personIds.Where(id => id != notice.ActorId).Distinct().ToArray();
        if (wanted.Length == 0)
            return;

        List<Person> recipients = await db.People.AsNoTracking().Where(person => wanted.Contains(person.Id) && person.DeactivatedAt == null).ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return;

        foreach (INoticeChannel channel in channels)
            await channel.DeliverAsync(notice, recipients, cancellationToken);
    }

    private sealed record Addressed(long TeamId, long PersonId);
}

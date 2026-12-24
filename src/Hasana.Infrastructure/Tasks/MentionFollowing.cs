using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionFollowing(HasanaDbContext db, ITaskFollowing taskFollowing, IChangeActor actor) : IMentionFollowing
{
    public async Task FollowMentionedPeopleAsync(IReadOnlyCollection<MentioningTask> mentioning, CancellationToken cancellationToken)
    {
        long[] people = mentioning.SelectMany(task => task.Mentions).IdsOf(MentionKind.Person);
        if (people.Length == 0)
            return;

        HashSet<long> active = (await db.People.Where(person => people.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] taskIds = mentioning.Select(task => task.TaskId).ToArray();
        await db.TaskFollowers.Where(follower => taskIds.Contains(follower.TaskId) && people.Contains(follower.PersonId)).LoadAsync(cancellationToken);
        HashSet<(long, long)> passedOver = db.TaskFollowers.Local.Select(follower => (follower.TaskId, follower.PersonId)).ToHashSet();
        if (actor.PersonId is { } callerId && people.Contains(callerId))
            passedOver.UnionWith((await taskFollowing.FindNotAllowedAsync(taskIds, cancellationToken)).Select(taskId => (taskId, callerId)));

        foreach (MentioningTask task in mentioning)
        {
            foreach (long personId in task.Mentions.IdsOf(MentionKind.Person).Where(personId => active.Contains(personId) && passedOver.Add((task.TaskId, personId))))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.TaskId, PersonId = personId });
        }
    }
}

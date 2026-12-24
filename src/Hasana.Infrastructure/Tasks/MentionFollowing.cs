using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionFollowing(HasanaDbContext db) : IMentionFollowing
{
    public async Task FollowMentionedPeopleAsync(IReadOnlyCollection<MentioningTask> mentioning, CancellationToken cancellationToken)
    {
        long[] people = mentioning.SelectMany(task => task.Mentions).IdsOf(MentionKind.Person);
        if (people.Length == 0)
            return;

        HashSet<long> active = (await db.People.Where(person => people.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] taskIds = mentioning.Select(task => task.TaskId).ToArray();
        await db.TaskFollowers.Where(follower => taskIds.Contains(follower.TaskId) && people.Contains(follower.PersonId)).LoadAsync(cancellationToken);
        HashSet<(long, long)> following = db.TaskFollowers.Local.Select(follower => (follower.TaskId, follower.PersonId)).ToHashSet();
        foreach (MentioningTask task in mentioning)
        {
            foreach (long personId in task.Mentions.IdsOf(MentionKind.Person).Where(personId => active.Contains(personId) && following.Add((task.TaskId, personId))))
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.TaskId, PersonId = personId });
        }
    }
}

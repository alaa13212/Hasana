using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionFollowing(HasanaDbContext db) : IMentionFollowing
{
    public async Task FollowAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken)
    {
        long[] people = mentions.Where(mention => mention.Kind == MentionKind.Person).Select(mention => mention.Id).Distinct().ToArray();
        if (people.Length == 0)
            return;

        HashSet<long> following = (await db.TaskFollowers.Where(follower => follower.TaskId == taskId && people.Contains(follower.PersonId)).Select(follower => follower.PersonId).ToListAsync(cancellationToken)).ToHashSet();
        List<long> active = await db.People.Where(person => people.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken);
        foreach (long personId in active.Where(id => !following.Contains(id)))
            db.TaskFollowers.Add(new TaskFollower { TaskId = taskId, PersonId = personId });
    }
}

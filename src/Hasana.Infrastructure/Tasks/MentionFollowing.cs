using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class MentionFollowing(HasanaDbContext db) : IMentionFollowing
{
    public async Task FollowMentionedPeopleAsync(long taskId, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken)
    {
        long[] people = mentions.Where(mention => mention.Kind == MentionKind.Person).Select(mention => mention.Id).Distinct().ToArray();
        if (people.Length == 0)
            return;

        List<long> active = await db.People.Where(person => people.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToListAsync(cancellationToken);
        foreach (long personId in active)
        {
            if (await db.TaskFollowers.FindAsync([taskId, personId], cancellationToken) is null)
                db.TaskFollowers.Add(new TaskFollower { TaskId = taskId, PersonId = personId });
        }
    }
}

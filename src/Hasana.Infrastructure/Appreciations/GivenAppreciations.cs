using Hasana.Application.Appreciations;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Appreciations;

internal sealed class GivenAppreciations(HasanaDbContext db, IAppreciationNotices notices) : IGivenAppreciations
{
    public async Task<AppreciationsView> ReadViewAsync(TaskItem task, long readerId, CancellationToken cancellationToken)
    {
        List<GivenAppreciation> given = (await ReadAsync([task.Id], cancellationToken))[task.Id].ToList();
        bool isItemNew = given.Any(appreciation => appreciation.ThankedPersonId == readerId) && await notices.IsNewAsync(new ThankedPerson(task.Id, readerId), cancellationToken);
        return AppreciationsView.Of(given, new AppreciationReading(task, readerId, isItemNew));
    }

    public async Task<ILookup<long, GivenAppreciation>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        List<GivenAppreciation> given = taskIds.Count == 0
            ? []
            : await db.Appreciations.Where(appreciation => taskIds.Contains(appreciation.TaskId))
                .OrderBy(appreciation => appreciation.GivenAt)
                .ThenBy(appreciation => appreciation.PersonId)
                .Select(appreciation => new GivenAppreciation(appreciation.TaskId, appreciation.PersonId, appreciation.Person.Name, appreciation.Celebration, appreciation.ThankedPersonId,
                    appreciation.ThankedPerson == null ? null : appreciation.ThankedPerson.Name, appreciation.SeenAt != null))
                .ToListAsync(cancellationToken);
        return given.ToLookup(appreciation => appreciation.TaskId);
    }
}

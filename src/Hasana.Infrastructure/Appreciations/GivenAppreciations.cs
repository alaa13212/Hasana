using Hasana.Application.Appreciations;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Appreciations;

internal sealed class GivenAppreciations(HasanaDbContext db) : IGivenAppreciations
{
    public async Task<ILookup<long, GivenAppreciation>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        List<GivenAppreciation> given = taskIds.Count == 0
            ? []
            : await db.Appreciations.Where(appreciation => taskIds.Contains(appreciation.TaskId))
                .OrderBy(appreciation => appreciation.GivenAt)
                .ThenBy(appreciation => appreciation.PersonId)
                .Select(appreciation => new GivenAppreciation(appreciation.TaskId, appreciation.PersonId, appreciation.Person.Name, appreciation.Celebration, appreciation.ThankedPersonId,
                    appreciation.ThankedPerson == null ? null : appreciation.ThankedPerson.Name))
                .ToListAsync(cancellationToken);
        return given.ToLookup(appreciation => appreciation.TaskId);
    }
}

using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class ImportPeople(HasanaDbContext db, TimeProvider clock) : IImportPeople
{
    private const string UNLISTED_DOMAIN = "asana.invalid";

    private readonly Dictionary<string, long> _known = new();

    public async Task<IReadOnlyDictionary<string, long>> EnsureAsync(IReadOnlyCollection<AsanaPerson> people, CancellationToken cancellationToken)
    {
        List<AsanaPerson> missing = people.Where(person => !_known.ContainsKey(person.Gid)).DistinctBy(person => person.Gid).ToList();
        if (missing.Count > 0)
            await MakeAsync(missing, cancellationToken);

        return _known;
    }

    private async Task MakeAsync(List<AsanaPerson> missing, CancellationToken cancellationToken)
    {
        string[] gids = missing.Select(person => person.Gid).ToArray();
        Dictionary<string, AsanaUser> users = await db.AsanaUsers.AsNoTracking().Where(user => gids.Contains(user.Gid)).ToDictionaryAsync(user => user.Gid, cancellationToken);
        List<Arriving> arriving = missing.Select(person => new Arriving(person, users.GetValueOrDefault(person.Gid))).ToList();
        string[] wanted = arriving.Select(person => person.Email).ToArray();
        Dictionary<string, long> existing = await db.People.AsNoTracking().Where(person => wanted.Contains(person.Email)).ToDictionaryAsync(person => person.Email, person => person.Id, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        Dictionary<string, Person> made = arriving.Where(person => !existing.ContainsKey(person.Email)).DistinctBy(person => person.Email).ToDictionary(person => person.Email, person => person.ToNewPerson(now));
        db.People.AddRange(made.Values);
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
        foreach (Arriving person in arriving)
            _known[person.Asana.Gid] = existing.TryGetValue(person.Email, out long id) ? id : made[person.Email].Id;
    }

    private readonly record struct Arriving(AsanaPerson Asana, AsanaUser? User)
    {
        public string Email => User?.Email ?? $"asana-{Asana.Gid}@{UNLISTED_DOMAIN}";

        public Person ToNewPerson(DateTimeOffset now)
        {
            string name = (User?.Name ?? Asana.Name ?? string.Empty).AsPlainName(DisplayName.MAX_LENGTH);
            return new Person
            {
                Name = name.Length == 0 ? $"Asana {Asana.Gid}" : name,
                Email = Email,
                CreatedAt = now,
                DeactivatedAt = User is null || User.Arrival == PersonArrival.Deactivated ? now : null,
            };
        }
    }
}

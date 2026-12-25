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

    /// <summary>How many times a person created at the same moment by a sign-in is looked up again before the load gives up.</summary>
    private const int MAX_ATTEMPTS = 3;

    private readonly Dictionary<string, long> _known = new();

    public async Task<IReadOnlyDictionary<string, long>> EnsureAsync(IReadOnlyCollection<AsanaPerson> people, CancellationToken cancellationToken)
    {
        List<AsanaPerson> missing = MissingAmong(people);
        if (missing.Count > 0)
            await MakeAsync(missing, await ReadListedAsync(missing, cancellationToken), cancellationToken);

        return _known;
    }

    public async Task<IReadOnlyDictionary<string, long>> EnsureListedAsync(IReadOnlyCollection<AsanaPerson> people, CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaUser> listed = await ReadListedAsync(people, cancellationToken);
        List<AsanaPerson> missing = MissingAmong(people.Where(person => listed.ContainsKey(person.Gid)));
        if (missing.Count > 0)
            await MakeAsync(missing, listed, cancellationToken);

        return listed.Keys.ToDictionary(gid => gid, gid => _known[gid]);
    }

    public async Task<long?> FindAsync(AsanaPerson person, CancellationToken cancellationToken)
    {
        if (_known.TryGetValue(person.Gid, out long known))
            return known;

        AsanaUser? user = await db.AsanaUsers.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Gid == person.Gid, cancellationToken);
        if (user?.PersonId is { } joined)
            return joined;

        string email = new Arriving(person, user).Email;
        return await db.People.AsNoTracking().Where(candidate => candidate.Email == email).Select(candidate => (long?)candidate.Id).SingleOrDefaultAsync(cancellationToken);
    }

    private List<AsanaPerson> MissingAmong(IEnumerable<AsanaPerson> people) => people.Where(person => !_known.ContainsKey(person.Gid)).DistinctBy(person => person.Gid).ToList();

    /// <summary>The users of the crawl among <paramref name="people" />, by their Asana ids.</summary>
    private Task<Dictionary<string, AsanaUser>> ReadListedAsync(IEnumerable<AsanaPerson> people, CancellationToken cancellationToken)
    {
        string[] gids = people.Select(person => person.Gid).Distinct().ToArray();
        return db.AsanaUsers.AsNoTracking().Where(user => gids.Contains(user.Gid)).ToDictionaryAsync(user => user.Gid, cancellationToken);
    }

    /// <summary>
    ///     Finds or makes the person each of <paramref name="missing" /> is, taking what the crawl lists of them from <paramref name="users" />: the one the user joined before, or else the
    ///     one with their email, whom the user has then joined.
    /// </summary>
    private async Task MakeAsync(List<AsanaPerson> missing, IReadOnlyDictionary<string, AsanaUser> users, CancellationToken cancellationToken)
    {
        foreach (AsanaUser user in users.Values)
        {
            if (user.PersonId is { } joined)
                _known[user.Gid] = joined;
        }

        List<Arriving> arriving = MissingAmong(missing).Select(person => new Arriving(person, users.GetValueOrDefault(person.Gid))).ToList();
        string[] joining = arriving.Where(person => person.User?.Email is not null).Select(person => person.Asana.Gid).ToArray();
        string[] wanted = arriving.Select(person => person.Email).ToArray();
        Dictionary<string, long> ids = new();
        for (int attempt = 1; ids.Count < wanted.Distinct().Count(); attempt++)
        {
            Dictionary<string, long> existing = await db.People.AsNoTracking().Where(person => wanted.Contains(person.Email)).ToDictionaryAsync(person => person.Email, person => person.Id, cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            Dictionary<string, Person> made = arriving.Where(person => !existing.ContainsKey(person.Email)).DistinctBy(person => person.Email).ToDictionary(person => person.Email, person => person.ToNewPerson(now));
            db.People.AddRange(made.Values);
            foreach (AsanaUser user in await db.AsanaUsers.Where(user => joining.Contains(user.Gid)).ToListAsync(cancellationToken))
            {
                if (made.TryGetValue(user.Email!, out Person? person))
                    user.Person = person;
                else
                    user.PersonId = existing[user.Email!];
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.IsDuplicate() && attempt < MAX_ATTEMPTS)
            {
                db.ChangeTracker.Clear();
                continue;
            }

            db.ChangeTracker.Clear();
            ids = existing.Concat(made.Select(person => KeyValuePair.Create(person.Key, person.Value.Id))).ToDictionary(person => person.Key, person => person.Value);
        }

        foreach (Arriving person in arriving)
            _known[person.Asana.Gid] = ids[person.Email];
    }

    private readonly record struct Arriving(AsanaPerson Asana, AsanaUser? User)
    {
        public string Email => User?.Email ?? $"asana-{Asana.Gid}@{UNLISTED_DOMAIN}";

        public Person ToNewPerson(DateTimeOffset now)
        {
            string name = (User?.Name ?? Asana.Name).AsPlainName(DisplayName.MAX_LENGTH);
            return new Person
            {
                Name = name.Length == 0 ? Email.Split('@')[0].AsPlainName(DisplayName.MAX_LENGTH) : name,
                Email = Email,
                CreatedAt = now,
                DeactivatedAt = User is null || User.Arrival == PersonArrival.Deactivated ? now : null,
            };
        }
    }
}

using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingRows(HasanaDbContext db, IAttachmentStorage storage, IRawCrawl crawl, IPortfolioRows portfolios, IGoalRows goals, IMappingNotices notices, TimeProvider clock) : IMappingRows
{
    public async Task SyncAsync(long starterId, CancellationToken cancellationToken)
    {
        await AddProjectRowsAsync(cancellationToken);
        await SyncUserRowsAsync(cancellationToken);
        await portfolios.SyncAsync(cancellationToken);
        await goals.SyncAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await notices.SyncAsync(starterId, isActorTold: true, cancellationToken);
    }

    private async Task AddProjectRowsAsync(CancellationToken cancellationToken)
    {
        var records = await db.RawItems.Where(item => item.Kind == RawItemKind.Project && item.IsStored && item.Project!.Mapping == null && !item.Project.IsExcluded && !item.Project.IsUnavailable)
            .Select(item => new { ProjectId = item.ProjectId!.Value, item.StorageKey, HasPlan = item.Project!.Items.Any(other => other.IsStored && other.HasPlan) }).ToListAsync(cancellationToken);
        if (records.Count == 0)
            return;

        List<Team> teams = await db.Teams.AsNoTracking().Where(team => team.RetiredAt == null).ToListAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        List<ProjectMapping> rows = [];
        foreach (var record in records)
        {
            if (await ReadAsync(record.StorageKey, cancellationToken) is not JsonObject project)
                continue;

            string? teamName = project["team"]?["name"].AsText();
            rows.Add(new ProjectMapping
            {
                ProjectId = record.ProjectId,
                AsanaTeamName = teamName?.CutTo(AsanaImport.MAX_NAME_LENGTH),
                TeamId = TeamNameMatch.Best(teamName, teams)?.Id,
                Kind = record.HasPlan ? ProjectKind.Delivery : ProjectKind.Backlog,
                CreatedAt = now,
            });
        }

        db.ProjectMappings.AddRange(rows);
    }

    /// <summary>Adds a row for each user the crawl lists that has none, and has every row follow what the crawl says of its user; one the crawl's list of users leaves out counts as inactive.</summary>
    private async Task SyncUserRowsAsync(CancellationToken cancellationToken)
    {
        if (!await db.RawItems.AnyAsync(item => item.Kind == RawItemKind.Users && item.ProjectId == null, cancellationToken))
            return;

        JsonNode? users = await crawl.SharedItems.ReadLatestAsync(RawItemKind.Users, string.Empty, cancellationToken);
        JsonNode? memberships = await crawl.SharedItems.ReadLatestAsync(RawItemKind.WorkspaceMemberships, string.Empty, cancellationToken);
        Dictionary<string, JsonObject> listed = ByGid(users, user => user.GidOf());
        Dictionary<string, JsonObject> membershipOf = ByGid(memberships, membership => membership["user"].GidOf());
        Dictionary<string, AsanaUser> rows = await db.AsanaUsers.ToDictionaryAsync(user => user.Gid, cancellationToken);
        foreach (string gid in listed.Keys.Where(gid => !rows.ContainsKey(gid)).ToList())
            rows[gid] = db.AsanaUsers.Add(new AsanaUser { Gid = gid }).Entity;

        Dictionary<string, string?> emails = await ReadEmailsAsync(listed, rows.Values, cancellationToken);
        await JoinPeopleAsync(rows.Values, emails, cancellationToken);
        bool canSignIn = await db.SignInProviders.AnyAsync(cancellationToken);
        foreach ((string gid, AsanaUser row) in rows)
        {
            JsonObject? user = listed.GetValueOrDefault(gid);
            JsonObject? membership = membershipOf.GetValueOrDefault(gid);
            bool isGone = users is not null && user is null;
            if (user is not null)
                row.Name = user["name"].AsText()?.CutTo(AsanaImport.MAX_NAME_LENGTH) ?? string.Empty;

            row.Follow(new AsanaUserFacts(emails[gid], membership?["is_guest"].AsFlag(), isGone ? false : membership?["is_active"].AsFlag(), canSignIn));
        }
    }

    /// <summary>Has each of <paramref name="rows" /> that joins nobody join the person with its email among <paramref name="emails" />, if any.</summary>
    private async Task JoinPeopleAsync(IEnumerable<AsanaUser> rows, IReadOnlyDictionary<string, string?> emails, CancellationToken cancellationToken)
    {
        List<AsanaUser> joining = rows.Where(row => row.PersonId is null && emails[row.Gid] is not null).ToList();
        string[] wanted = joining.Select(row => emails[row.Gid]!).ToArray();
        Dictionary<string, long> people = await db.People.Where(person => wanted.Contains(person.Email)).ToDictionaryAsync(person => person.Email, person => person.Id, cancellationToken);
        foreach (AsanaUser row in joining)
        {
            if (people.TryGetValue(emails[row.Gid]!, out long personId))
                row.PersonId = personId;
        }
    }

    /// <summary>
    ///     The email each of <paramref name="rows" /> has after the crawl, by Asana id: the one <paramref name="listed" /> gives, or the stored one while it gives none or the person the row joins has the
    ///     stored one. An email stored on one row that the crawl gives to another user is that user's, and both take what the crawl gives. When the person the first row joins still has that email, both
    ///     rows also leave the person they join.
    /// </summary>
    private async Task<Dictionary<string, string?>> ReadEmailsAsync(Dictionary<string, JsonObject> listed, IReadOnlyCollection<AsanaUser> rows, CancellationToken cancellationToken)
    {
        Dictionary<string, string?> given = rows.ToDictionary(row => row.Gid, row => listed.GetValueOrDefault(row.Gid)?.EmailOf());
        ILookup<string?, string> holders = given.ToLookup(user => user.Value, user => user.Key);
        HashSet<string?> moved = rows.Where(row => row.Email is not null && holders[row.Email].Any(gid => gid != row.Gid)).Select(row => row.Email).ToHashSet();
        long[] joined = rows.Select(row => row.PersonId).OfType<long>().ToArray();
        Dictionary<long, string> emailOf = await db.People.Where(person => joined.Contains(person.Id)).ToDictionaryAsync(person => person.Id, person => person.Email, cancellationToken);
        string[] stored = rows.Where(row => row.PersonId is null).Select(row => row.Email).OfType<string>().ToArray();
        HashSet<string?> held = (await db.People.Where(person => stored.Contains(person.Email)).Select(person => (string?)person.Email).ToListAsync(cancellationToken)).ToHashSet();
        HashSet<string> keeping = rows.Where(row => row.PersonId is { } id ? emailOf[id] == row.Email : held.Contains(row.Email)).Select(row => row.Gid).ToHashSet();
        HashSet<string?> handedOver = rows.Where(row => keeping.Contains(row.Gid) && moved.Contains(row.Email)).Select(row => row.Email).ToHashSet();
        foreach (AsanaUser row in rows.Where(row => row.PersonId is { } id && (handedOver.Contains(emailOf[id]) || handedOver.Contains(given[row.Gid]))))
            row.PersonId = null;

        return rows.ToDictionary(row => row.Gid, row =>
        {
            string? email = given[row.Gid];
            if (row.Email is null || moved.Contains(row.Email) || moved.Contains(email))
                return email;

            return email is null || keeping.Contains(row.Gid) ? row.Email : email;
        });
    }

    /// <summary>The records of <paramref name="list" /> by the Asana id <paramref name="gidOf" /> reads from each, those with none left out.</summary>
    private static Dictionary<string, JsonObject> ByGid(JsonNode? list, Func<JsonObject, string?> gidOf) =>
        list.RecordsOf().Where(record => gidOf(record) is not null).DistinctBy(gidOf).ToDictionary(record => gidOf(record)!);

    private async Task<JsonNode?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        return content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
    }
}

using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingRows(HasanaDbContext db, IAttachmentStorage storage, IMappingSigners signers, INoticeProducer notices, TimeProvider clock) : IMappingRows
{
    public async Task AddAsync(long starterId, CancellationToken cancellationToken)
    {
        await AddProjectRowsAsync(starterId, cancellationToken);
        await AddUserRowsAsync(cancellationToken);
    }

    private async Task AddProjectRowsAsync(long starterId, CancellationToken cancellationToken)
    {
        var records = await db.RawItems.Where(item => item.Kind == RawItemKind.Project && item.IsStored && item.Project!.Mapping == null && !item.Project.IsExcluded && !item.Project.IsUnavailable)
            .Select(item => new { ProjectId = item.ProjectId!.Value, item.StorageKey }).ToListAsync(cancellationToken);
        if (records.Count == 0)
            return;

        List<Team> teams = await db.Teams.AsNoTracking().ToListAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        List<ProjectMapping> rows = [];
        foreach (var record in records)
        {
            if (await ReadAsync(record.StorageKey, cancellationToken) is not JsonObject project)
                continue;

            string? teamName = (project["team"]?["name"] as JsonValue)?.GetValue<string>();
            rows.Add(new ProjectMapping
            {
                ProjectId = record.ProjectId,
                AsanaTeamName = teamName?.CutTo(AsanaImport.MAX_NAME_LENGTH),
                TeamId = TeamNameMatch.Best(teamName, teams)?.Id,
                CreatedAt = now,
            });
        }

        db.ProjectMappings.AddRange(rows);
        await TellSignersAsync(new MappingRowsAdded(starterId, rows), cancellationToken);
    }

    private async Task TellSignersAsync(MappingRowsAdded added, CancellationToken cancellationToken)
    {
        long[] teamIds = added.Rows.Select(row => row.TeamId).OfType<long>().Distinct().ToArray();
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync(teamIds, cancellationToken);
        Dictionary<long, int> rowsBySigner = added.Rows.Where(row => row.TeamId is not null)
            .SelectMany(row => signersOf[row.TeamId!.Value].PersonIds)
            .GroupBy(personId => personId).ToDictionary(group => group.Key, group => group.Count());
        await notices.ProduceMappingAwaitsSignOffAsync(new MappingAwaiting(added.StarterId, rowsBySigner, ShouldIncludeActor: true), cancellationToken);
    }

    private async Task AddUserRowsAsync(CancellationToken cancellationToken)
    {
        JsonArray? users = await ReadStoredAsync(RawItemKind.Users, cancellationToken) as JsonArray;
        if (users is null)
            return;

        JsonArray memberships = await ReadStoredAsync(RawItemKind.WorkspaceMemberships, cancellationToken) as JsonArray ?? [];
        Dictionary<string, JsonObject> membershipOf = memberships.OfType<JsonObject>().Where(membership => GidOf(membership["user"]) is not null)
            .DistinctBy(membership => GidOf(membership["user"])).ToDictionary(membership => GidOf(membership["user"])!);
        HashSet<string> known = (await db.AsanaUsers.Select(user => user.Gid).ToListAsync(cancellationToken)).ToHashSet();
        bool canSignIn = await db.SignInProviders.AnyAsync(cancellationToken);
        foreach (JsonObject listed in users.OfType<JsonObject>().DistinctBy(GidOf))
        {
            if (GidOf(listed) is not { } gid || !known.Add(gid))
                continue;

            membershipOf.TryGetValue(gid, out JsonObject? membership);
            AsanaUserFacts facts = new(EmailOf(listed), IsGuest: FlagOf(membership, "is_guest") ?? false, IsActive: FlagOf(membership, "is_active") ?? true, canSignIn);
            db.AsanaUsers.Add(new AsanaUser
            {
                Gid = gid,
                Name = (listed["name"] as JsonValue)?.GetValue<string>().CutTo(AsanaImport.MAX_NAME_LENGTH) ?? string.Empty,
                Email = facts.Email,
                IsGuest = facts.IsGuest,
                IsActive = facts.IsActive,
                Arrival = AsanaUser.ArrivalOf(facts),
            });
        }
    }

    private static string? GidOf(JsonNode? record) => (record?["gid"] as JsonValue)?.GetValue<string>();

    private static string? EmailOf(JsonObject user)
    {
        string? email = (user["email"] as JsonValue)?.GetValue<string>();
        return string.IsNullOrWhiteSpace(email) || EmailAddress.Normalise(email).Length > EmailAddress.MAX_LENGTH ? null : EmailAddress.Normalise(email);
    }

    private static bool? FlagOf(JsonObject? record, string name) => (record?[name] as JsonValue)?.GetValue<bool>();

    /// <summary>The stored content of the workspace's one item of <paramref name="kind" />; null when none is stored.</summary>
    private async Task<JsonNode?> ReadStoredAsync(RawItemKind kind, CancellationToken cancellationToken)
    {
        string? key = await db.RawItems.Where(item => item.Kind == kind && item.ProjectId == null && item.IsStored).Select(item => item.StorageKey).FirstOrDefaultAsync(cancellationToken);
        return key is null ? null : await ReadAsync(key, cancellationToken);
    }

    private async Task<JsonNode?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        return content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken);
    }

    private readonly record struct MappingRowsAdded(long StarterId, IReadOnlyList<ProjectMapping> Rows);
}

using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class MappingRows(HasanaDbContext db, IAttachmentStorage storage, IPortfolioRows portfolios, IMappingNotices notices, TimeProvider clock) : IMappingRows
{
    public async Task AddAsync(long starterId, CancellationToken cancellationToken)
    {
        await AddProjectRowsAsync(cancellationToken);
        await AddUserRowsAsync(cancellationToken);
        await portfolios.SyncAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await notices.SyncAsync(starterId, isActorTold: true, cancellationToken);
    }

    private async Task AddProjectRowsAsync(CancellationToken cancellationToken)
    {
        var records = await db.RawItems.Where(item => item.Kind == RawItemKind.Project && item.IsStored && item.Project!.Mapping == null && !item.Project.IsExcluded && !item.Project.IsUnavailable)
            .Select(item => new { ProjectId = item.ProjectId!.Value, item.StorageKey, HasPlan = item.Project!.Items.Any(other => other.IsStored && other.HasPlan) }).ToListAsync(cancellationToken);
        if (records.Count == 0)
            return;

        List<Team> teams = await db.Teams.AsNoTracking().ToListAsync(cancellationToken);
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

    private async Task AddUserRowsAsync(CancellationToken cancellationToken)
    {
        JsonArray? users = await ReadStoredAsync(RawItemKind.Users, cancellationToken) as JsonArray;
        if (users is null)
            return;

        JsonArray memberships = await ReadStoredAsync(RawItemKind.WorkspaceMemberships, cancellationToken) as JsonArray ?? [];
        Dictionary<string, JsonObject> membershipOf = memberships.OfType<JsonObject>().Where(membership => membership["user"].GidOf() is not null)
            .DistinctBy(membership => membership["user"].GidOf()).ToDictionary(membership => membership["user"].GidOf()!);
        HashSet<string> known = (await db.AsanaUsers.Select(user => user.Gid).ToListAsync(cancellationToken)).ToHashSet();
        bool canSignIn = await db.SignInProviders.AnyAsync(cancellationToken);
        foreach (JsonObject listed in users.OfType<JsonObject>().DistinctBy(user => user.GidOf()))
        {
            if (listed.GidOf() is not { } gid || !known.Add(gid))
                continue;

            membershipOf.TryGetValue(gid, out JsonObject? membership);
            AsanaUserFacts facts = new(listed.EmailOf(), IsGuest: membership?["is_guest"].AsFlag() ?? false, IsActive: membership?["is_active"].AsFlag() ?? true, canSignIn);
            db.AsanaUsers.Add(new AsanaUser
            {
                Gid = gid,
                Name = listed["name"].AsText()?.CutTo(AsanaImport.MAX_NAME_LENGTH) ?? string.Empty,
                Email = facts.Email,
                IsGuest = facts.IsGuest,
                IsActive = facts.IsActive,
                Arrival = AsanaUser.ArrivalOf(facts),
            });
        }
    }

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
}

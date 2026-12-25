using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class GoalRows(HasanaDbContext db, IRawCrawl crawl, IAsanaTeams teams) : IGoalRows
{
    public async Task SyncAsync(CancellationToken cancellationToken)
    {
        Dictionary<string, AsanaGoal> knownGoals = await db.AsanaGoals.ToDictionaryAsync(goal => goal.Gid, cancellationToken);
        Dictionary<string, AsanaGoalTeam> knownTeams = await db.AsanaGoalTeams.ToDictionaryAsync(row => row.Gid, cancellationToken);
        IQueryable<RawItem> read = db.RawItems.AsNoTracking().Where(item => item.ProjectId == null && item.Kind == RawItemKind.GoalConnections && item.IsStored && !item.IsRefused);
        await db.AsanaGoalConnections.Where(connection => read.Any(list => list.Gid == connection.Goal.Gid)).ExecuteDeleteAsync(cancellationToken);
        HashSet<string> connected = (await read.Select(list => list.Gid).ToListAsync(cancellationToken)).ToHashSet();
        Dictionary<string, AsanaGoalTeam> goalTeams = new();
        foreach ((string gid, JsonObject record) in await crawl.ReadDefinitionsAsync(RawItemKind.Goals, cancellationToken))
        {
            if (!knownGoals.Remove(gid, out AsanaGoal? goal))
                goal = db.AsanaGoals.Add(new AsanaGoal { Gid = gid }).Entity;

            goal.Name = record["name"].AsName(AsanaImport.MAX_NAME_LENGTH) is { Length: > 0 } name ? name : gid;
            goal.GoalTeam = TeamOf(record);
            if (goal.GoalTeam is null)
                goal.GoalTeamId = null;

            if (!connected.Contains(gid))
                continue;

            JsonNode? listed = await crawl.SharedItems.ReadAsync(RawItemKind.GoalConnections, gid, cancellationToken);
            goal.Connections.AddRange(listed.RecordsOf().Select(connection => connection["supporting_resource"].GidOf()).OfType<string>().Distinct().Select(item => new AsanaGoalConnection { Gid = item }));
        }

        db.AsanaGoals.RemoveRange(knownGoals.Values);
        if (!await db.RawItems.AnyAsync(item => item.ProjectId == null && item.Kind == RawItemKind.Goals && item.IsRefused, cancellationToken))
            db.AsanaGoalTeams.RemoveRange(knownTeams.Values);

        AsanaGoalTeam? TeamOf(JsonObject record)
        {
            if ((record["is_workspace_level"].AsFlag() ?? false) || record["team"].GidOf() is not { } gid)
                return null;

            if (goalTeams.TryGetValue(gid, out AsanaGoalTeam? met))
                return met;

            if (!knownTeams.Remove(gid, out AsanaGoalTeam? row))
                row = db.AsanaGoalTeams.Add(new AsanaGoalTeam { Gid = gid }).Entity;

            row.Name = record["team"]!["name"].AsText().NullIfBlank()?.CutTo(AsanaImport.MAX_NAME_LENGTH) ?? gid;
            goalTeams[gid] = row;
            return row;
        }
    }

    public async Task<IReadOnlyList<GoalTeam>> ReadAsync(IQueryable<AsanaGoalTeam> rows, CancellationToken cancellationToken)
    {
        List<AsanaGoalTeam> read = await rows.AsNoTracking().ToListAsync(cancellationToken);
        IReadOnlyDictionary<string, long> became = await teams.ReadAsync(read.Where(row => row.TeamId is null).Select(row => row.Name).ToList(), cancellationToken);
        return read.Select(row => new GoalTeam(row, row.TeamId ?? (became.TryGetValue(row.Name, out long teamId) ? teamId : null))).ToList();
    }

    public async Task<IReadOnlyList<ChosenGoal>> ChooseAsync(ImportLoadForm form, IReadOnlyList<PortfolioTeam> portfolios, CancellationToken cancellationToken)
    {
        if (form.Kind == ImportLoadKind.Project)
            return [];

        IQueryable<AsanaGoal> chosen = db.AsanaGoals;
        if (form.Kind == ImportLoadKind.Trial)
        {
            List<string> projects = await db.AsanaProjects.Where(project => form.ProjectIds.Contains(project.Id)).Select(project => project.Gid).ToListAsync(cancellationToken);
            chosen = ConnectedTo([.. projects, .. portfolios.Where(row => !row.Portfolio.IsLeftOut).Select(row => row.Portfolio.Gid)]);
        }

        ILookup<long, string> nested = (await db.AsanaGoalConnections.AsNoTracking()
                .Where(connection => chosen.Any(goal => goal.Id == connection.GoalId) && chosen.Any(goal => goal.Gid == connection.Gid)).ToListAsync(cancellationToken))
            .ToLookup(connection => connection.GoalId, connection => connection.Gid);
        List<AsanaGoal> goals = await chosen.AsNoTracking().Include(goal => goal.GoalTeam).ToListAsync(cancellationToken);
        Dictionary<long, long?> teamOf = (await ReadAsync(db.AsanaGoalTeams, cancellationToken)).ToDictionary(row => row.Row.Id, row => row.TeamId);
        return goals.OrderBy(goal => goal.Name, StringComparer.Ordinal).ThenBy(goal => goal.Id).ToList().InnermostFirst(goal => goal.Gid, goal => nested[goal.Id]).Select(goal => new ChosenGoal(goal, goal.GoalTeamId is { } rowId ? teamOf[rowId] : null)).ToList();
    }

    /// <summary>The goals that the projects and portfolios with the Asana ids <paramref name="gids" /> are connected to, and every goal above those.</summary>
    private IQueryable<AsanaGoal> ConnectedTo(List<string> gids) => db.AsanaGoals.FromSql($"""
        WITH RECURSIVE chosen(id) AS (
            SELECT connection.goal_id
            FROM asana_goal_connections connection
            WHERE connection.gid = ANY({gids})
            UNION
            SELECT connection.goal_id
            FROM chosen
            JOIN asana_goals below ON below.id = chosen.id
            JOIN asana_goal_connections connection ON connection.gid = below.gid
        )
        SELECT goal.* FROM asana_goals goal WHERE goal.id IN (SELECT id FROM chosen)
        """);
}

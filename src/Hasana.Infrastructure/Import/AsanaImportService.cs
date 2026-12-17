using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaImportService(HasanaDbContext db, IAsanaClient asana, IOrganisationSecrets secrets, IRawCrawlItems items, IJobQueue jobs, ICurrentPerson currentPerson, TimeProvider clock) : IAsanaImportService
{
    /// <summary>How many items a crawl fetches before the time left is estimated.</summary>
    private const int ITEMS_BEFORE_ESTIMATE = 10;

    public async Task<AsanaImportView> GetAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await ViewAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AsanaWorkspace>> GetWorkspacesAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        AsanaImport import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
        return await ReadWorkspacesAsync(secrets.Decrypt(import.Token), cancellationToken);
    }

    public async Task<AsanaImportView> SaveTokenAsync(AsanaTokenForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string token = form.Token.Trim();
        string encrypted = secrets.Encrypt(token);
        IReadOnlyList<AsanaWorkspace> workspaces = await ReadWorkspacesAsync(token, cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken) ?? db.AsanaImports.Add(new AsanaImport()).Entity;
            if (import.WorkspaceGid is { } picked && workspaces.All(workspace => workspace.Gid != picked))
            {
                if (import.State == CrawlState.Running || await db.RawItems.AnyAsync(item => item.IsStored, cancellationToken))
                    throw new RefusedException(Refusal.AsanaWorkspaceUnseen);

                import.WorkspaceGid = null;
                import.WorkspaceName = null;
            }

            import.Token = encrypted;
            import.TokenEnding = token[^Math.Min(AsanaImport.TOKEN_ENDING_LENGTH, token.Length)..];
            import.TokenSavedById = admin.Id;
            import.TokenSavedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> ChooseWorkspaceAsync(AsanaWorkspaceChoice choice, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        AsanaImport read = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
        string token = secrets.Decrypt(read.Token);
        AsanaWorkspace workspace = (await ReadWorkspacesAsync(token, cancellationToken)).FirstOrDefault(candidate => candidate.Gid == choice.Gid)
                                   ?? throw new RefusedException(Refusal.AsanaWorkspaceUnseen);
        JsonArray projects = await AskAsync(() => asana.ReadListAsync(new AsanaRequest(token, AsanaPaths.Of(RawItemKind.Projects, workspace.Gid)), cancellationToken));
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await db.AsanaImports.SingleAsync(cancellationToken);
            if (import.State == CrawlState.Running)
                throw new RefusedException(Refusal.CrawlRunning);

            if (import.WorkspaceGid != workspace.Gid)
            {
                if (await db.RawItems.AnyAsync(item => item.IsStored, cancellationToken))
                    throw new RefusedException(Refusal.RawCrawlHeld);

                await items.RemoveAsync(db.RawItems, cancellationToken);
                db.AsanaProjects.RemoveRange(await db.AsanaProjects.ToListAsync(cancellationToken));
                await db.SaveChangesAsync(cancellationToken);
                import.State = CrawlState.NotStarted;
                import.WorkspaceGid = workspace.Gid;
                import.WorkspaceName = workspace.Name;
            }

            await items.MergeProjectsAsync(projects, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> IncludeProjectAsync(AsanaProjectChoice choice, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        AsanaProject project = await db.AsanaProjects.SingleOrDefaultAsync(candidate => candidate.Id == choice.ProjectId, cancellationToken)
                               ?? throw new RefusedException(Refusal.UnknownAsanaProject);
        project.IsExcluded = !choice.IsIncluded;
        await db.SaveChangesAsync(cancellationToken);
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> StartCrawlAsync(CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport? import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken);
            if (import?.WorkspaceGid is null)
                throw new RefusedException(Refusal.AsanaNotReady);
            if (import.State == CrawlState.Running)
                throw new RefusedException(Refusal.CrawlRunning);

            import.Start(admin.Id, clock.GetUtcNow());
            foreach (AsanaProject project in await db.AsanaProjects.Where(project => project.IsUnavailable).ToListAsync(cancellationToken))
                project.IsUnavailable = false;

            await jobs.EnqueueAsync(new CrawlSlice(import.Run), cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> StopCrawlAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport? import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken);
            if (import is not { State: CrawlState.Running })
                return;

            import.End(CrawlState.Stopped, clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> DeleteRawCrawlAsync(RawCrawlDeletion deletion, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);
            if (import.State == CrawlState.Running)
                throw new RefusedException(Refusal.CrawlRunning);

            IQueryable<RawItem> deleted = db.RawItems;
            if (deletion.ProjectId is { } projectId)
            {
                if (!await db.AsanaProjects.AnyAsync(project => project.Id == projectId, cancellationToken))
                    throw new RefusedException(Refusal.UnknownAsanaProject);

                deleted = deleted.Where(item => item.ProjectId == projectId);
            }
            else
                import.State = CrawlState.NotStarted;

            await items.RemoveAsync(deleted, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<AsanaWorkspace>> ReadWorkspacesAsync(string token, CancellationToken cancellationToken)
    {
        JsonArray workspaces = await AskAsync(() => asana.ReadListAsync(new AsanaRequest(token, AsanaPaths.WORKSPACES), cancellationToken));
        return workspaces.OfType<JsonObject>().Select(workspace => new AsanaWorkspace(workspace["gid"]!.GetValue<string>(), workspace["name"]!.GetValue<string>())).ToList();
    }

    private async Task<AsanaImportView> ViewAsync(CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        AsanaImport? import = await db.AsanaImports.AsNoTracking().Include(row => row.TokenSavedBy).SingleOrDefaultAsync(cancellationToken);
        if (import is null)
            return new AsanaImportView(null, null, [], new CrawlView(CrawlState.NotStarted, 0, 0, null, null, null, null, false));

        int round = import.Round;
        Dictionary<long, ItemCount> counts = await db.RawItems
            .GroupBy(item => item.ProjectId)
            .Select(group => new
            {
                ProjectId = group.Key,
                Stored = group.Count(item => item.IsStored),
                Fetched = group.Count(item => item.Round == round && item.IsFetched),
                Waiting = group.Count(item => item.Round == round && !item.IsFetched),
            })
            .ToDictionaryAsync(group => group.ProjectId ?? 0, group => new ItemCount(group.Stored, group.Fetched, group.Waiting), cancellationToken);
        List<AsanaProject> projects = await db.AsanaProjects.AsNoTracking().OrderBy(project => project.Name).ThenBy(project => project.Id).ToListAsync(cancellationToken);
        HashSet<long> left = projects.Where(project => project.IsExcluded || project.IsUnavailable).Select(project => project.Id).ToHashSet();
        int fetched = counts.Values.Sum(count => count.Fetched);
        int waiting = counts.Where(count => !left.Contains(count.Key)).Sum(count => count.Value.Waiting);

        AsanaWorkspace? workspace = import.WorkspaceGid is { } gid ? new AsanaWorkspace(gid, import.WorkspaceName!) : null;
        SavedAsanaToken token = new(import.TokenEnding, import.TokenSavedBy.Name, import.TokenSavedAt);
        List<AsanaProjectView> views = projects.Select(project =>
        {
            ItemCount count = counts.GetValueOrDefault(project.Id);
            return new AsanaProjectView(project.Id, project.Name, project.IsArchived, !project.IsExcluded, project.IsUnavailable, count.Stored, count.Waiting);
        }).ToList();
        CrawlView crawl = new(import.State, fetched, waiting, MinutesLeft(import, waiting), import.WaitsUntil > clock.GetUtcNow() ? import.WaitsUntil : null,
            import.EndedAt, import.Problem, counts.Values.Any(count => count.Stored > 0));
        return new AsanaImportView(token, workspace, views, crawl);
    }

    /// <summary>The minutes the waiting items take at the pace of those fetched since the crawl was last started; null while there is too little to tell.</summary>
    private int? MinutesLeft(AsanaImport import, int waiting)
    {
        if (import.State != CrawlState.Running || import.FetchedInRun < ITEMS_BEFORE_ESTIMATE || waiting == 0)
            return null;

        TimeSpan elapsed = clock.GetUtcNow() - import.StartedAt!.Value;
        return Math.Max(1, (int)Math.Ceiling(elapsed.TotalMinutes / import.FetchedInRun * waiting));
    }

    /// <summary>What Asana answers, or the refusal that says why it did not.</summary>
    private static async Task<T> AskAsync<T>(Func<Task<T>> ask)
    {
        try
        {
            return await ask();
        }
        catch (AsanaException exception)
        {
            throw new RefusedException(exception.Fault is AsanaFault.TokenRefused or AsanaFault.Unavailable ? Refusal.AsanaTokenRefused : Refusal.AsanaUnreachable);
        }
    }

    private readonly record struct ItemCount(int Stored, int Fetched, int Waiting);
}

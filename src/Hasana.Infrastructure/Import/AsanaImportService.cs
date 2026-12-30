using System.Data;
using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaImportService(HasanaDbContext db, IAsanaClient asana, IOrganisationSecrets secrets, IRawCrawlItems items, IImportLinks links, IVisibility visibility, ILiveReach reach, IJobQueue jobs, ICurrentPerson currentPerson, TimeProvider clock, ILogger<AsanaImportService> logger) : IAsanaImportService
{
    /// <summary>How long a call the admin waits on may take before Asana counts as not answering.</summary>
    private static readonly TimeSpan ASK_TIMEOUT = TimeSpan.FromSeconds(30);

    public async Task<AsanaImportView> GetAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await ViewAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AsanaWorkspace>> GetWorkspacesAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        AsanaImport import = await RequireOpenAsync(db.AsanaImports.AsNoTracking(), cancellationToken);
        return await ReadWorkspacesAsync(TokenOf(import), cancellationToken);
    }

    public async Task<AsanaImportView> SaveTokenAsync(AsanaTokenForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        await db.RequireOpenImportAsync(cancellationToken);
        string token = form.Token.Trim();
        string encrypted = secrets.Encrypt(token, SecretPlace.ASANA_TOKEN);
        IReadOnlyList<AsanaWorkspace> workspaces = await ReadWorkspacesAsync(token, cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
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
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> ChooseWorkspaceAsync(AsanaWorkspaceChoice choice, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        AsanaImport read = await RequireOpenAsync(db.AsanaImports.AsNoTracking(), cancellationToken);
        string token = TokenOf(read);
        AsanaWorkspace workspace = (await ReadWorkspacesAsync(token, cancellationToken)).FirstOrDefault(candidate => candidate.Gid == choice.Gid)
                                   ?? throw new RefusedException(Refusal.AsanaWorkspaceUnseen);
        JsonArray projects = await AskAsync(limit => asana.ReadListAsync(new AsanaRequest(token, AsanaKinds.Of(RawItemKind.Projects).Address(workspace.Gid)), limit), cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await RequireOpenAsync(db.AsanaImports, cancellationToken);
            RefuseWhileRunning(import);
            await db.RefuseWhileLoadingAsync(cancellationToken);
            if (import.WorkspaceGid != workspace.Gid)
            {
                if (await db.RawItems.AnyAsync(item => item.IsStored, cancellationToken))
                    throw new RefusedException(Refusal.RawCrawlHeld);

                await items.RemoveAsync(db.RawItems, cancellationToken);
                db.AsanaProjects.RemoveRange(await db.AsanaProjects.ToListAsync(cancellationToken));
                db.AsanaPortfolios.RemoveRange(await db.AsanaPortfolios.ToListAsync(cancellationToken));
                db.AsanaGoals.RemoveRange(await db.AsanaGoals.ToListAsync(cancellationToken));
                db.AsanaGoalTeams.RemoveRange(await db.AsanaGoalTeams.ToListAsync(cancellationToken));
                db.AsanaUsers.RemoveRange(await db.AsanaUsers.ToListAsync(cancellationToken));
                await db.SaveChangesAsync(cancellationToken);
                import.ForgetCrawl();
                import.WorkspaceGid = workspace.Gid;
                import.WorkspaceName = workspace.Name.CutTo(AsanaImport.MAX_NAME_LENGTH);
            }

            await items.MergeProjectsAsync(projects, cancellationToken);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> IncludeProjectAsync(AsanaProjectChoice choice, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            await db.RefuseWhileLoadingAsync(cancellationToken);
            AsanaProject project = await db.AsanaProjects.SingleOrDefaultAsync(candidate => candidate.Id == choice.ProjectId, cancellationToken)
                                   ?? throw new RefusedException(Refusal.UnknownAsanaProject);
            project.IsExcluded = !choice.IsIncluded;
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            AsanaImport import = await db.AsanaImports.SingleAsync(cancellationToken);
            if (!choice.IsIncluded && import.State != CrawlState.Running)
                await items.RemoveUnusedSharedAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> StartCrawlAsync(CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await RequireOpenAsync(db.AsanaImports, cancellationToken);
            if (import.WorkspaceGid is null)
                throw new RefusedException(Refusal.AsanaNotReady);

            RefuseWhileRunning(import);
            await db.RefuseWhileLoadingAsync(cancellationToken);
            import.Start(admin.Id, clock.GetUtcNow());
            foreach (AsanaProject project in await db.AsanaProjects.Where(project => project.IsUnavailable).ToListAsync(cancellationToken))
                project.IsUnavailable = false;

            await db.RawItems.Where(item => item.Kind == RawItemKind.Photo && item.IsRefused)
                .ExecuteUpdateAsync(set => set.SetProperty(item => item.IsFetched, false).SetProperty(item => item.IsRefused, false), cancellationToken);
            await jobs.EnqueueAsync(new CrawlSlice(import.Run, import.Slice), cancellationToken);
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
            await items.RemoveUnusedSharedAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> CloseImportAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await RequireOpenAsync(db.AsanaImports, cancellationToken);
            if (await CloseRefusalAsync(import, cancellationToken) is { } refusal)
                throw new RefusedException(refusal);

            import.Close(clock.GetUtcNow());
            reach.Record(db, [LiveItem.ImportMapping]);
            db.InboxItems.RemoveRange(await db.InboxItems.Where(item => item.Kind == NoticeKind.MappingAwaitsSignOff || item.Kind == NoticeKind.MappingSentBack).ToListAsync(cancellationToken));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    public async Task<AsanaImportView> DeleteRawCrawlAsync(RawCrawlDeletion deletion, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaImport import = await RequireImportAsync(db.AsanaImports, cancellationToken);
            RefuseWhileRunning(import);
            await db.RefuseWhileLoadingAsync(cancellationToken);
            if (deletion.ProjectId is not { } projectId)
            {
                await RemoveEverythingAsync(import, cancellationToken);
                return;
            }

            if (!await db.AsanaProjects.AnyAsync(project => project.Id == projectId, cancellationToken))
                throw new RefusedException(Refusal.UnknownAsanaProject);

            await items.RemoveAsync(db.RawItems.Where(item => item.ProjectId == projectId), cancellationToken);
            if (!await db.RawItems.AnyAsync(item => item.ProjectId != null && item.IsStored, cancellationToken))
                await RemoveEverythingAsync(import, cancellationToken);
        });
        return await ViewAsync(cancellationToken);
    }

    private static async Task<AsanaImport> RequireImportAsync(IQueryable<AsanaImport> imports, CancellationToken cancellationToken) =>
        await imports.SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.AsanaNotReady);

    private static async Task<AsanaImport> RequireOpenAsync(IQueryable<AsanaImport> imports, CancellationToken cancellationToken)
    {
        AsanaImport import = await RequireImportAsync(imports, cancellationToken);
        return import.IsClosed ? throw new RefusedException(Refusal.ImportClosed) : import;
    }

    /// <summary>What keeps the import from closing now: the crawl or a load running, or a trial still loaded; null when it can close.</summary>
    private async Task<Refusal?> CloseRefusalAsync(AsanaImport import, CancellationToken cancellationToken)
    {
        if (import.State == CrawlState.Running)
            return Refusal.CrawlRunning;

        if (await db.ImportLoads.Running().AnyAsync(cancellationToken))
            return Refusal.ImportRunning;

        return await db.ImportLoads.Kept(ImportLoadKind.Trial).AnyAsync(cancellationToken) ? Refusal.TrialLoaded : null;
    }

    private static void RefuseWhileRunning(AsanaImport import)
    {
        if (import.State == CrawlState.Running)
            throw new RefusedException(Refusal.CrawlRunning);
    }

    /// <summary>Removes the whole Raw crawl, which leaves the crawl as before it was started.</summary>
    private async Task RemoveEverythingAsync(AsanaImport import, CancellationToken cancellationToken)
    {
        await items.RemoveAsync(db.RawItems, cancellationToken);
        foreach (AsanaProject project in await db.AsanaProjects.Where(project => project.IsUnavailable).ToListAsync(cancellationToken))
            project.IsUnavailable = false;

        import.ForgetCrawl();
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<AsanaWorkspace>> ReadWorkspacesAsync(string token, CancellationToken cancellationToken)
    {
        JsonArray workspaces = await AskAsync(limit => asana.ReadListAsync(new AsanaRequest(token, AsanaKinds.WORKSPACES), limit), cancellationToken);
        try
        {
            return workspaces.OfType<JsonObject>().Select(workspace => new AsanaWorkspace(workspace["gid"]!.GetValue<string>(), workspace["name"]!.GetValue<string>())).ToList();
        }
        catch (Exception exception) when (exception is NullReferenceException or InvalidOperationException or FormatException)
        {
            logger.LogWarning(exception, "Asana import: Asana listed its workspaces in a shape Hasana does not read.");
            throw new RefusedException(Refusal.AsanaUnreachable);
        }
    }

    /// <summary>Reads the page from one snapshot, so a load that ends while it is read never shows as ended with its projects not yet imported.</summary>
    private async Task<AsanaImportView> ViewAsync(CancellationToken cancellationToken)
    {
        await using IDbContextTransaction snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        return await ReadViewAsync(cancellationToken);
    }

    private async Task<AsanaImportView> ReadViewAsync(CancellationToken cancellationToken)
    {
        AsanaImport? import = await db.AsanaImports.AsNoTracking().Include(row => row.TokenSavedBy).SingleOrDefaultAsync(cancellationToken);
        if (import is null)
            return AsanaImportView.NotStarted;

        ImportLoadView? current = await ReadLoadAsync(cancellationToken);
        int round = import.Round;
        Dictionary<long, AsanaItemCount> counts = await db.RawItems
            .GroupBy(item => item.ProjectId)
            .Select(group => new
            {
                ProjectId = group.Key,
                Stored = group.Count(item => item.IsStored),
                Fetched = group.Count(item => item.Round == round && item.IsFetched),
                Waiting = group.Count(item => item.Round == round && !item.IsFetched),
            })
            .ToDictionaryAsync(group => group.ProjectId ?? 0, group => new AsanaItemCount(group.Stored, group.Fetched, group.Waiting), cancellationToken);
        List<AsanaProject> projects = await db.AsanaProjects.AsNoTracking().Include(project => project.Mapping).OrderBy(project => project.Name).ThenBy(project => project.Id).ToListAsync(cancellationToken);
        HashSet<long> left = projects.Where(project => project.IsExcluded || project.IsUnavailable).Select(project => project.Id).ToHashSet();
        int fetched = counts.Values.Sum(count => count.Fetched);
        int waiting = counts.Where(count => !left.Contains(count.Key)).Sum(count => count.Value.Waiting);

        HashSet<long> imported = (await db.ImportedProjectIds().ToListAsync(cancellationToken)).ToHashSet();
        HashSet<long> withoutTasks = (await db.RawItems.Where(item => item.Kind == RawItemKind.Tasks && item.IsRefused && item.ProjectId != null).Select(item => item.ProjectId!.Value).ToListAsync(cancellationToken)).ToHashSet();
        List<AsanaProjectView> views = projects.Select(project => AsanaProjectView.From(project, new AsanaProjectReadout(counts.GetValueOrDefault(project.Id), imported.Contains(project.Id), withoutTasks.Contains(project.Id)))).ToList();
        RawItemKind[] planLists = AsanaKinds.PlanLists;
        CrawlTally tally = new(fetched, waiting, counts.Values.Any(count => count.Stored > 0), clock.GetUtcNow())
        {
            Refused = await items.Refused(round).CountAsync(cancellationToken),
            RefusedLists = await items.Refused(round).Where(item => planLists.Contains(item.Kind)).Select(item => item.Kind).Order().ToListAsync(cancellationToken),
            HasSharedData = await db.RawItems.Where(AsanaKinds.IS_ZIPPED).AnyAsync(item => item.ProjectId == null && item.IsStored, cancellationToken),
        };
        return AsanaImportView.From(import, new AsanaImportReadout(
            CrawlView.From(import, tally),
            views,
            current,
            await db.ImportLoads.Kept(ImportLoadKind.Bulk).AnyAsync(cancellationToken),
            import.IsClosed ? null : await CloseRefusalAsync(import, cancellationToken),
            await db.Tasks.AnyAsync(cancellationToken)));
    }

    private async Task<ImportLoadView?> ReadLoadAsync(CancellationToken cancellationToken)
    {
        ImportLoad? load = await db.ImportLoads.AsNoTracking().Include(row => row.Projects).OrderByDescending(row => row.Id).FirstOrDefaultAsync(cancellationToken);
        if (load is null)
            return null;

        ImportAdded added = new(
            await db.Projects.CountAsync(project => project.ImportLoadId == load.Id, cancellationToken),
            await db.Tasks.CountAsync(task => task.ImportLoadId == load.Id, cancellationToken),
            await db.Comments.CountAsync(comment => comment.Task.ImportLoadId == load.Id, cancellationToken),
            await db.Attachments.CountAsync(attachment => attachment.Task!.ImportLoadId == load.Id, cancellationToken),
            await db.Portfolios.CountAsync(portfolio => portfolio.ImportLoadId == load.Id, cancellationToken),
            await db.Goals.CountAsync(goal => goal.ImportLoadId == load.Id, cancellationToken));
        UnmadeImportLinks unmade = load is { State: ImportLoadState.Failed, IsKept: true }
            ? await links.UnmadeAsync(load.Id, await visibility.GetScopeAsync(cancellationToken), cancellationToken)
            : UnmadeImportLinks.NONE;
        IQueryable<ImportLoadPortfolio> brought = db.ImportLoadPortfolios.Where(portfolio => portfolio.LoadId == load.Id && portfolio.TeamId != null);
        IQueryable<ImportLoadGoal> goals = db.ImportLoadGoals.Where(goal => goal.LoadId == load.Id);
        return ImportLoadView.From(load, new ImportLoadReadout(added, unmade)
        {
            Portfolios = new ImportLoadTally(await brought.CountAsync(cancellationToken), await brought.CountAsync(portfolio => portfolio.IsDone, cancellationToken)),
            Goals = new ImportLoadTally(await goals.CountAsync(cancellationToken), await goals.CountAsync(goal => goal.IsDone, cancellationToken)),
        });
    }

    /// <summary>The saved token in the clear; one that cannot be read, such as after the secret key changed, is as good as refused.</summary>
    private string TokenOf(AsanaImport import)
    {
        try
        {
            return secrets.Decrypt(import.Token, SecretPlace.ASANA_TOKEN);
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogWarning(exception, "Asana import: the saved token cannot be decrypted, so it is shown as refused. Check Hasana__SecretKey or save the token again.");
            throw new RefusedException(Refusal.AsanaTokenRefused);
        }
    }

    /// <summary>What Asana answers, or the refusal that says why it did not, or that it took too long.</summary>
    private async Task<T> AskAsync<T>(Func<CancellationToken, Task<T>> ask, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new(ASK_TIMEOUT, clock);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        try
        {
            return await ask(limit.Token);
        }
        catch (AsanaException exception)
        {
            throw new RefusedException(exception.Fault is AsanaFault.TokenRefused or AsanaFault.Unavailable or AsanaFault.NotInPlan ? Refusal.AsanaTokenRefused : Refusal.AsanaUnreachable);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Asana import: Asana did not answer within {Seconds} seconds.", ASK_TIMEOUT.TotalSeconds);
            throw new RefusedException(Refusal.AsanaUnreachable);
        }
    }
}

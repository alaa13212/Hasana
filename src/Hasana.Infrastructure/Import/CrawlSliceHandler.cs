using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Domain.Extensions;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Import;

/// <summary>Fetches the next items of the running crawl into storage and queues the slice after them, later when Asana asks to be left alone.</summary>
internal sealed class CrawlSliceHandler(HasanaDbContext db, IAsanaClient asana, IOrganisationSecrets secrets, IAttachmentStorage storage, IRawCrawlItems items, IMappingRows mappingRows, IJobQueue jobs, INoticeProducer notices, TimeProvider clock, ILogger<CrawlSliceHandler> logger) : IJobHandler<CrawlSlice>
{
    /// <summary>How many items one job fetches before it leaves the queue to others.</summary>
    private const int ITEMS_PER_SLICE = 20;

    /// <summary>How many fetches in a row may not get through before the crawl fails.</summary>
    private const int MAX_FAILURES = 5;

    /// <summary>How long one item may take to be fetched and stored.</summary>
    private static readonly TimeSpan ITEM_TIMEOUT = TimeSpan.FromMinutes(30);

    /// <summary>How long the download of a photo may take, headers and content.</summary>
    private static readonly TimeSpan PHOTO_TIMEOUT = TimeSpan.FromSeconds(15);

    public async Task HandleAsync(CrawlSlice job, CancellationToken cancellationToken)
    {
        for (int fetched = 0; fetched < ITEMS_PER_SLICE; fetched++)
        {
            try
            {
                if (!await TryStepAsync(job, cancellationToken))
                    return;
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Asana crawl: the next step failed and is tried again. Run={Run}", job.Run);
                db.ChangeTracker.Clear();
                await RetryAsync(job, CrawlProblem.ItemNotKept, cancellationToken);
                return;
            }
        }

        await ChangeRunningAsync(job, import => ContinueAsync(import, clock.GetUtcNow(), cancellationToken), cancellationToken);
    }

    /// <summary>Fetches the next item, or finishes the crawl when none is left; whether the slice goes on.</summary>
    private async Task<bool> TryStepAsync(CrawlSlice job, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        AsanaImport? import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (!IsCurrent(import, job))
            return false;

        RawItem? next = await NextAsync(import.Round, cancellationToken);
        if (next is null)
        {
            await PlanAsync(job, cancellationToken);
            next = await NextAsync(import.Round, cancellationToken);
        }

        if (next is not null)
            return await TryFetchAsync(new Fetch(job, import, next), cancellationToken);

        await FinishAsync(job, cancellationToken);
        return false;
    }

    /// <summary>The items of the workspace and of the projects the crawl takes.</summary>
    private IQueryable<RawItem> ItemsTaken() =>
        db.RawItems.Where(item => item.ProjectId == null || (!item.Project!.IsExcluded && !item.Project.IsUnavailable));

    private Task<RawItem?> NextAsync(int round, CancellationToken cancellationToken) =>
        ItemsTaken().AsNoTracking()
            .Where(item => item.Round == round && !item.IsFetched)
            .OrderBy(item => item.Kind)
            .ThenBy(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Adds what the round reads first of the workspace and of each project the crawl takes.</summary>
    private Task PlanAsync(CrawlSlice job, CancellationToken cancellationToken) => ChangeRunningAsync(job, async import =>
    {
        int round = import.Round;
        await items.AddAsync(new FoundItems(null, round, AsanaKinds.In(AsanaScope.Workspace).Select(kind => kind.ItemOf(string.Empty)).ToList()), cancellationToken);
        var projects = await db.AsanaProjects.Where(project => !project.IsExcluded && !project.IsUnavailable).OrderBy(project => project.Id)
            .Select(project => new { project.Id, project.Gid }).ToListAsync(cancellationToken);
        foreach (var project in projects)
            await items.AddAsync(new FoundItems(project.Id, round, AsanaKinds.In(AsanaScope.Project).Select(kind => kind.ItemOf(project.Gid)).ToList()), cancellationToken);
    }, cancellationToken);

    /// <summary>Whether the slice goes on after fetching the item; false once it has queued a later one or ended the crawl.</summary>
    private async Task<bool> TryFetchAsync(Fetch fetch, CancellationToken cancellationToken)
    {
        try
        {
            using CancellationTokenSource timeout = new(ITEM_TIMEOUT, clock);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            if (!TryReadToken(fetch.Import.Token, out string? token))
            {
                await FailAsync(fetch.Job, CrawlProblem.TokenRefused, cancellationToken);
                return false;
            }

            Fetched fetched = await ReadAsync(fetch, token, limit.Token);
            await RecordAsync(fetch, fetched, cancellationToken);
            return true;
        }
        catch (AsanaException limited) when (limited.Fault == AsanaFault.Limited)
        {
            await WaitAsync(fetch.Job, limited.RetryAfter, cancellationToken);
        }
        catch (AsanaException refused) when (refused.Fault == AsanaFault.TokenRefused)
        {
            string saved = await db.AsanaImports.Select(import => import.Token).SingleAsync(cancellationToken);
            if (saved != fetch.Import.Token)
                return true;

            logger.LogWarning(refused, "Asana crawl: the token is refused, so the crawl failed. Save a working token and crawl again.");
            await FailAsync(fetch.Job, CrawlProblem.TokenRefused, cancellationToken);
        }
        catch (AsanaException unavailable) when (unavailable.Fault is AsanaFault.Unavailable or AsanaFault.NotInPlan || (unavailable.Fault == AsanaFault.Rejected && AsanaKinds.Of(fetch.Item.Kind).WhenRefused == WhenRefused.LeaveOut))
        {
            logger.LogWarning(unavailable, "Asana crawl: an item is left out. Reason={Reason} Item={Path} Project={ProjectId}", unavailable.Message, fetch.Item.Path, fetch.Item.ProjectId);
            await LeaveOutAsync(fetch, cancellationToken);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Asana crawl: an item could not be fetched and is tried again. Item={Path} Project={ProjectId}", fetch.Item.Path, fetch.Item.ProjectId);
            db.ChangeTracker.Clear();
            await RetryAsync(fetch.Job, exception is AsanaException or HttpRequestException or HttpIOException ? CrawlProblem.AsanaUnreachable : CrawlProblem.ItemNotKept, cancellationToken);
        }

        return false;
    }

    /// <summary>The saved token in the clear; false, logged, when it cannot be decrypted, such as after the secret key changed.</summary>
    private bool TryReadToken(string sealedToken, [NotNullWhen(true)] out string? token)
    {
        try
        {
            token = secrets.Decrypt(sealedToken, SecretPlace.ASANA_TOKEN);
            return true;
        }
        catch (Exception exception) when (UnreadableSecrets.Match(exception))
        {
            logger.LogWarning(exception, "Asana crawl: the saved token cannot be decrypted, so the crawl failed. Check Hasana__SecretKey or save the token again.");
            token = null;
            return false;
        }
    }

    /// <summary>Reads the item from Asana, stores it under its pending key and says what it showed there is to read next.</summary>
    private async Task<Fetched> ReadAsync(Fetch fetch, string token, CancellationToken cancellationToken)
    {
        RawItem item = fetch.Item;
        AsanaKind kind = AsanaKinds.Of(item.Kind);
        AsanaRequest request = new(token, kind.Address(kind.Scope == AsanaScope.Workspace ? fetch.Import.WorkspaceGid! : item.Gid));
        if (kind.Reading == AsanaReading.File)
        {
            JsonObject record = await asana.ReadAsync(request, cancellationToken);
            AsanaFile named = kind.NamedFile(record) ?? throw new AsanaException(AsanaFault.Unavailable, "Asana gives no download address for the file.");
            await using Stream content = item.Kind == RawItemKind.Photo ? await DownloadPhotoAsync(named, cancellationToken) : await asana.DownloadAsync(named.Address, cancellationToken);
            await StoreAsync(item, content, cancellationToken);
            return new Fetched([], null) { Version = named.Version };
        }

        JsonNode answer = kind.Reading == AsanaReading.Record
            ? await asana.ReadAsync(request, cancellationToken)
            : await ReadPagesAsync(item, request, cancellationToken);
        if (item.NextPage is not null)
            await SetNextPageAsync(item, null, cancellationToken);

        await StoreAsync(item, answer, cancellationToken);
        bool hasPlan = kind.HasPlan(answer);
        if (answer is not JsonArray records)
            return new Fetched(kind.Find([answer.AsObject()]).ToList(), null) { HasPlan = hasPlan, TemplateGid = answer["created_from_template"].GidOf() };

        return new Fetched(kind.Find(records.OfType<JsonObject>()).ToList(), item.Kind == RawItemKind.Projects ? records : null) { HasPlan = hasPlan };
    }

    /// <summary>The whole content of <paramref name="photo" />, asked for once; one that does not arrive within <see cref="PHOTO_TIMEOUT" /> or is larger than a Person picture may be is unavailable.</summary>
    private async Task<Stream> DownloadPhotoAsync(AsanaFile photo, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new(PHOTO_TIMEOUT, clock);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
        byte[]? read;
        try
        {
            await using Stream content = await asana.DownloadAsync(photo.Address, limit.Token);
            read = await content.ReadWithinAsync(PersonPictureForm.SIZE_LIMIT, limit.Token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AsanaException(AsanaFault.Unavailable, $"The photo did not download: {exception.Message}", exception);
        }

        return read is null ? throw new AsanaException(AsanaFault.Unavailable, "The photo is too large.") : new MemoryStream(read, false);
    }

    /// <summary>Every record of the item's list, going on from the page an earlier try reached and keeping the pages read when this one stops short.</summary>
    private async Task<JsonArray> ReadPagesAsync(RawItem item, AsanaRequest request, CancellationToken cancellationToken)
    {
        JsonArray? kept = await ReadKeptPagesAsync(item, cancellationToken);
        JsonArray records = kept ?? new JsonArray();
        string? offset = kept is null ? null : item.NextPage;
        try
        {
            do
            {
                AsanaPage page = await asana.ReadPageAsync(request, offset, cancellationToken);
                page.AddTo(records);
                offset = page.Next;
            }
            while (offset is not null);
        }
        catch (AsanaException missing) when (offset is null && missing.Fault == AsanaFault.NotInPlan && AsanaKinds.Of(item.Kind).WhenRefused == WhenRefused.NoneOutsidePlan)
        {
            logger.LogInformation(missing, "Asana crawl: a list counts as empty because the workspace's plan does not offer it. Item={Path}", item.Path);
        }
        catch (AsanaException rejected) when (offset is null && rejected.Fault == AsanaFault.Rejected && AsanaKinds.Of(item.Kind).WhenRefused == WhenRefused.NoneOutsidePlan)
        {
            throw new AsanaException(AsanaFault.Unavailable, rejected.Message, rejected);
        }
        catch (AsanaException exception) when (offset is not null)
        {
            if (exception.Fault == AsanaFault.Rejected)
                await SetNextPageAsync(item, null, cancellationToken);
            else
                await KeepPagesAsync(new Pages(item, records, offset), cancellationToken);

            throw;
        }

        return records;
    }

    private async Task<JsonArray?> ReadKeptPagesAsync(RawItem item, CancellationToken cancellationToken)
    {
        if (item.NextPage is null || item.PendingKey is null)
            return null;

        await using Stream? content = await storage.OpenAsync(item.PendingKey, cancellationToken);
        return content is null ? null : await JsonNode.ParseAsync(content, cancellationToken: cancellationToken) as JsonArray;
    }

    private async Task KeepPagesAsync(Pages pages, CancellationToken cancellationToken)
    {
        await SetNextPageAsync(pages.Item, null, cancellationToken);
        await StoreAsync(pages.Item, pages.Records, cancellationToken);
        await SetNextPageAsync(pages.Item, pages.Next, cancellationToken);
    }

    private async Task SetNextPageAsync(RawItem item, string? next, CancellationToken cancellationToken)
    {
        item.NextPage = next;
        await db.ChangeHoldingImportAsync(() => db.RawItems.Where(row => row.Id == item.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.NextPage, next), cancellationToken));
    }

    private async Task StoreAsync(RawItem item, JsonNode answer, CancellationToken cancellationToken)
    {
        using MemoryStream content = new(Encoding.UTF8.GetBytes(answer.ToJsonString()));
        await StoreAsync(item, content, cancellationToken);
    }

    /// <summary>Stores the content under the item's pending key, which the item holds before anything is stored there, in place of what an earlier try stored.</summary>
    private async Task StoreAsync(RawItem item, Stream content, CancellationToken cancellationToken)
    {
        if (item.PendingKey is null)
        {
            string key = StorageKeyExtensions.NewRawCrawlKey();
            await db.ChangeHoldingImportAsync(() => db.RawItems.Where(row => row.Id == item.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.PendingKey, key), cancellationToken));
            item.PendingKey = key;
        }

        await storage.SaveAsync(item.PendingKey, content, cancellationToken);
        if (!await db.RawItems.AnyAsync(row => row.Id == item.Id, cancellationToken))
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent([item.PendingKey]), cancellationToken);
    }

    private Task RecordAsync(Fetch fetch, Fetched fetched, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        RawItem? item = await db.RawItems.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == fetch.Item.Id, cancellationToken);
        if (item is null)
        {
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent([fetch.Item.PendingKey!]), cancellationToken);
            return;
        }

        if (item.IsStored)
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent([item.StorageKey]), cancellationToken);

        item.StorageKey = fetch.Item.PendingKey!;
        item.PendingKey = null;
        item.NextPage = null;
        item.IsRefused = false;
        item.IsStored = true;
        item.HasPlan = fetched.HasPlan;
        item.Version = fetched.Version;
        item.IsFetched = true;
        if (item is { Kind: RawItemKind.Project, Project: { } project })
            project.TemplateGid = fetched.TemplateGid;

        AsanaImport import = await db.AsanaImports.SingleAsync(cancellationToken);
        if (import.Run == fetch.Job.Run)
        {
            import.FetchedInRun++;
            import.Failures = 0;
            import.WaitsUntil = null;
        }

        if (fetched.Projects is { } projects)
            await items.MergeProjectsAsync(projects, cancellationToken);
        if (fetched.Items.Count > 0)
            await items.AddAsync(new FoundItems(item.ProjectId, item.Round, fetched.Items), cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>Has done with an item Asana does not share or Hasana does not download, which ends the failures in a row; one that is the project's own record leaves the whole project out.</summary>
    private Task LeaveOutAsync(Fetch left, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        RawItem? item = await db.RawItems.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == left.Item.Id, cancellationToken);
        if (item is null)
            return;

        await db.AsanaImports.Where(import => import.Run == left.Job.Run)
            .ExecuteUpdateAsync(set => set.SetProperty(import => import.Failures, 0).SetProperty(import => import.WaitsUntil, (DateTimeOffset?)null), cancellationToken);

        item.IsRefused = true;
        item.NextPage = null;
        if (item.PendingKey is { } pending)
        {
            item.PendingKey = null;
            await jobs.EnqueueAsync(new ReleaseRawCrawlContent([pending]), cancellationToken);
        }
        if (item is { Kind: RawItemKind.Project, Project: { } project })
            project.IsUnavailable = true;
        else
            item.IsFetched = true;

        await db.SaveChangesAsync(cancellationToken);
    });

    private Task RetryAsync(CrawlSlice job, CrawlProblem problem, CancellationToken cancellationToken) => ChangeRunningAsync(job, async import =>
    {
        import.Failures++;
        if (import.Failures >= MAX_FAILURES)
        {
            await EndAsync(import, problem, cancellationToken);
            return;
        }

        await ContinueAfterAsync(import, TimeSpan.FromMinutes(import.Failures * import.Failures), cancellationToken);
    }, cancellationToken);

    private Task WaitAsync(CrawlSlice job, TimeSpan wait, CancellationToken cancellationToken) =>
        ChangeRunningAsync(job, import => ContinueAfterAsync(import, wait, cancellationToken), cancellationToken);

    /// <summary>Has the crawl wait, then go on with the next slice.</summary>
    private Task ContinueAfterAsync(AsanaImport import, TimeSpan wait, CancellationToken cancellationToken)
    {
        import.WaitsUntil = clock.GetUtcNow() + wait;
        return ContinueAsync(import, import.WaitsUntil.Value, cancellationToken);
    }

    /// <summary>Queues the slice that follows the current one, which no other slice of the run may then follow.</summary>
    private Task ContinueAsync(AsanaImport import, DateTimeOffset runAt, CancellationToken cancellationToken)
    {
        import.Slice++;
        return jobs.EnqueueAtAsync(new CrawlSlice(import.Run, import.Slice), runAt, cancellationToken);
    }

    private Task FailAsync(CrawlSlice job, CrawlProblem problem, CancellationToken cancellationToken) =>
        ChangeRunningAsync(job, import => EndAsync(import, problem, cancellationToken), cancellationToken);

    private Task FinishAsync(CrawlSlice job, CancellationToken cancellationToken) => ChangeRunningAsync(job, async import =>
    {
        int round = import.Round;
        RawItemKind[] planLists = AsanaKinds.PlanLists;
        List<RawItemKind> refusedLists = await items.Refused(round).Where(item => item.IsStored && planLists.Contains(item.Kind)).Select(item => item.Kind).ToListAsync(cancellationToken);
        RawItemKind[] kept = refusedLists.SelectMany(kind => AsanaKinds.Of(kind).KeptWithList).ToArray();
        IQueryable<RawItem> itemLists = db.RawItems.Where(item => item.ProjectId == null && item.Kind == RawItemKind.PortfolioItems && item.Round == round);
        await items.RemoveAsync(ItemsTaken().Where(item => item.Kind == RawItemKind.Portfolio && item.Round < round && itemLists.Any(list => list.Gid == item.Gid)), cancellationToken);
        RawItemKind[] keeping = AsanaKinds.KeepingLists;
        RawItemKind[] keptInProject = keeping.SelectMany(kind => AsanaKinds.Of(kind).KeptWithList).Distinct().ToArray();
        await items.RemoveAsync(ItemsTaken().Where(item => item.Round < round && !kept.Contains(item.Kind)
                                                          && (item.ProjectId == null || (item.Project!.Items.Any(other => other.Round == round)
                                                                                         && !(keptInProject.Contains(item.Kind) && item.Project.Items.Any(list => list.IsRefused && list.IsStored && list.Round == round && keeping.Contains(list.Kind)))))), cancellationToken);
        await items.RemoveUnusedSharedAsync(cancellationToken);
        await mappingRows.SyncAsync(import.StartedById!.Value, cancellationToken);
        await EndAsync(import, null, cancellationToken);
    }, cancellationToken);

    private async Task EndAsync(AsanaImport import, CrawlProblem? problem, CancellationToken cancellationToken)
    {
        import.End(problem is null ? CrawlState.Finished : CrawlState.Failed, clock.GetUtcNow());
        import.Problem = problem;
        int refused = problem is null ? await items.Refused(import.Round).CountAsync(cancellationToken) : 0;
        NoticeKind kind = problem is null ? NoticeKind.CrawlFinished : NoticeKind.CrawlFailed;
        await notices.ProduceCrawlEndedAsync(new CrawlEnding(kind, import.StartedById!.Value, refused), cancellationToken);
    }

    /// <summary>Makes <paramref name="change" /> to the import and saves it, unless the crawl of <paramref name="job" /> no longer runs.</summary>
    private Task ChangeRunningAsync(CrawlSlice job, Func<AsanaImport, Task> change, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        AsanaImport? import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken);
        if (!IsCurrent(import, job))
            return;

        await change(import);
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>Whether <paramref name="job" /> is the one slice the running crawl waits for.</summary>
    private static bool IsCurrent([NotNullWhen(true)] AsanaImport? import, CrawlSlice job) =>
        import is { State: CrawlState.Running } && import.Run == job.Run && import.Slice == job.Number;

    private sealed record Fetch(CrawlSlice Job, AsanaImport Import, RawItem Item);

    private sealed record Fetched(IReadOnlyList<FoundItem> Items, JsonArray? Projects)
    {
        public bool HasPlan { get; init; }

        public string? Version { get; init; }

        /// <summary>The Asana id of the project template a project was made from; null for none.</summary>
        public string? TemplateGid { get; init; }
    }

    private sealed record Pages(RawItem Item, JsonArray Records, string Next);
}

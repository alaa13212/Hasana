using System.Text;
using System.Text.Json.Nodes;
using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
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
internal sealed class CrawlSliceHandler(HasanaDbContext db, IAsanaClient asana, IOrganisationSecrets secrets, IAttachmentStorage storage, IRawCrawlItems items, IJobQueue jobs, INoticeProducer notices, TimeProvider clock, ILogger<CrawlSliceHandler> logger) : IJobHandler<CrawlSlice>
{
    /// <summary>How many items one job fetches before it leaves the queue to others.</summary>
    private const int ITEMS_PER_SLICE = 20;

    /// <summary>How many fetches in a row may not get through before the crawl fails.</summary>
    private const int MAX_FAILURES = 5;

    /// <summary>The host Asana names for a file it keeps itself, unlike one of a cloud drive.</summary>
    private const string ASANA_HOST = "asana";

    /// <summary>How long one item may take to be fetched and stored.</summary>
    private static readonly TimeSpan ITEM_TIMEOUT = TimeSpan.FromMinutes(30);

    /// <summary>The lists every crawl reads once for the workspace.</summary>
    private static readonly RawItemKind[] SHARED_KINDS =
        [RawItemKind.Projects, RawItemKind.Teams, RawItemKind.Users, RawItemKind.WorkspaceMemberships, RawItemKind.CustomFields, RawItemKind.Tags];

    /// <summary>What every crawl reads first of each project.</summary>
    private static readonly RawItemKind[] PROJECT_KINDS = [RawItemKind.Project, RawItemKind.Sections, RawItemKind.Tasks];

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

        await jobs.EnqueueAsync(job, cancellationToken);
    }

    /// <summary>Fetches the next item, or finishes the crawl when none is left; whether the slice goes on.</summary>
    private async Task<bool> TryStepAsync(CrawlSlice job, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        AsanaImport? import = await db.AsanaImports.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (import is null || import.State != CrawlState.Running || import.Run != job.Run)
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
        await items.AddAsync(new FoundItems(null, round, SHARED_KINDS.Select(kind => new FoundItem(kind, string.Empty, AsanaPaths.ZipPathOf(kind, string.Empty))).ToList()), cancellationToken);
        var projects = await db.AsanaProjects.Where(project => !project.IsExcluded && !project.IsUnavailable).OrderBy(project => project.Id)
            .Select(project => new { project.Id, project.Gid }).ToListAsync(cancellationToken);
        foreach (var project in projects)
            await items.AddAsync(new FoundItems(project.Id, round, PROJECT_KINDS.Select(kind => new FoundItem(kind, project.Gid, AsanaPaths.ZipPathOf(kind, project.Gid))).ToList()), cancellationToken);
    }, cancellationToken);

    /// <summary>Whether the slice goes on after fetching the item; false once it has queued a later one or ended the crawl.</summary>
    private async Task<bool> TryFetchAsync(Fetch fetch, CancellationToken cancellationToken)
    {
        try
        {
            using CancellationTokenSource timeout = new(ITEM_TIMEOUT, clock);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);
            Fetched fetched = await ReadAsync(fetch, secrets.Decrypt(fetch.Import.Token), limit.Token);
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
        catch (AsanaException unavailable) when (unavailable.Fault == AsanaFault.Unavailable || (unavailable.Fault == AsanaFault.Rejected && fetch.Item.Kind == RawItemKind.Teams))
        {
            logger.LogWarning(unavailable, "Asana crawl: an item is left out because Asana does not give it. Item={Path} Project={ProjectId}", fetch.Item.Path, fetch.Item.ProjectId);
            await LeaveOutAsync(fetch.Item, cancellationToken);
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

    /// <summary>Reads the item from Asana, stores it under its key and says what it showed there is to read next.</summary>
    private async Task<Fetched> ReadAsync(Fetch fetch, string token, CancellationToken cancellationToken)
    {
        RawItem item = fetch.Item;
        string gid = item.Kind < RawItemKind.Project ? fetch.Import.WorkspaceGid! : item.Gid;
        AsanaRequest request = new(token, AsanaPaths.Of(item.Kind, gid));
        if (item.Kind == RawItemKind.File)
        {
            JsonObject attachment = await asana.ReadAsync(request, cancellationToken);
            string address = attachment["download_url"]?.GetValue<string>() ?? throw new AsanaException(AsanaFault.Unavailable, "Asana gives no download address for the file.");
            await using Stream file = await asana.DownloadAsync(new Uri(address), cancellationToken);
            await StoreAsync(item, file, cancellationToken);
            return new Fetched([], null);
        }

        JsonNode answer = item.Kind == RawItemKind.Project
            ? await asana.ReadAsync(request, cancellationToken)
            : await asana.ReadListAsync(request, cancellationToken);
        using MemoryStream content = new(Encoding.UTF8.GetBytes(answer.ToJsonString()));
        await StoreAsync(item, content, cancellationToken);
        return item.Kind switch
        {
            RawItemKind.Projects => new Fetched([], (JsonArray)answer),
            RawItemKind.Tasks or RawItemKind.Subtasks => new Fetched(((JsonArray)answer).OfType<JsonObject>().SelectMany(FoundIn).ToList(), null),
            RawItemKind.Attachments => new Fetched(((JsonArray)answer).OfType<JsonObject>().Where(IsKeptByAsana).Select(FileOf).ToList(), null),
            _ => new Fetched([], null),
        };
    }

    private async Task StoreAsync(RawItem item, Stream content, CancellationToken cancellationToken)
    {
        await storage.DeleteAsync(item.StorageKey, cancellationToken);
        await storage.SaveAsync(item.StorageKey, content, cancellationToken);
    }

    private Task RecordAsync(Fetch fetch, Fetched fetched, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        RawItem? item = await db.RawItems.SingleOrDefaultAsync(row => row.Id == fetch.Item.Id, cancellationToken);
        if (item is null)
        {
            await storage.DeleteAsync(fetch.Item.StorageKey, cancellationToken);
            return;
        }

        item.IsStored = true;
        item.IsFetched = true;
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

    /// <summary>Has done with an item Asana does not give; one that is the project's own record leaves the whole project out.</summary>
    private Task LeaveOutAsync(RawItem left, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        RawItem? item = await db.RawItems.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == left.Id, cancellationToken);
        if (item is null)
            return;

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

        import.WaitsUntil = clock.GetUtcNow() + TimeSpan.FromMinutes(import.Failures * import.Failures);
        await jobs.EnqueueAtAsync(job, import.WaitsUntil.Value, cancellationToken);
    }, cancellationToken);

    private Task WaitAsync(CrawlSlice job, TimeSpan wait, CancellationToken cancellationToken) => ChangeRunningAsync(job, async import =>
    {
        import.WaitsUntil = clock.GetUtcNow() + wait;
        await jobs.EnqueueAtAsync(job, import.WaitsUntil.Value, cancellationToken);
    }, cancellationToken);

    private Task FailAsync(CrawlSlice job, CrawlProblem problem, CancellationToken cancellationToken) =>
        ChangeRunningAsync(job, import => EndAsync(import, problem, cancellationToken), cancellationToken);

    private Task FinishAsync(CrawlSlice job, CancellationToken cancellationToken) => ChangeRunningAsync(job, async import =>
    {
        int round = import.Round;
        await items.RemoveAsync(ItemsTaken().Where(item => item.Round < round && (item.ProjectId == null || item.Project!.Items.Any(other => other.Round == round))), cancellationToken);
        await EndAsync(import, null, cancellationToken);
    }, cancellationToken);

    private async Task EndAsync(AsanaImport import, CrawlProblem? problem, CancellationToken cancellationToken)
    {
        import.End(problem is null ? CrawlState.Finished : CrawlState.Failed, clock.GetUtcNow());
        import.Problem = problem;
        await notices.ProduceCrawlEndedAsync(problem is null ? NoticeKind.CrawlFinished : NoticeKind.CrawlFailed, import.StartedById!.Value, cancellationToken);
    }

    /// <summary>Makes <paramref name="change" /> to the import and saves it, unless the crawl of <paramref name="job" /> no longer runs.</summary>
    private Task ChangeRunningAsync(CrawlSlice job, Func<AsanaImport, Task> change, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        AsanaImport? import = await db.AsanaImports.SingleOrDefaultAsync(cancellationToken);
        if (import is null || import.State != CrawlState.Running || import.Run != job.Run)
            return;

        await change(import);
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>What there is to read about one task.</summary>
    private static IEnumerable<FoundItem> FoundIn(JsonObject task)
    {
        string gid = task["gid"]!.GetValue<string>();
        RawItemKind[] kinds = task["num_subtasks"]?.GetValue<int>() > 0
            ? [RawItemKind.Subtasks, RawItemKind.Stories, RawItemKind.Attachments]
            : [RawItemKind.Stories, RawItemKind.Attachments];
        return kinds.Select(kind => new FoundItem(kind, gid, AsanaPaths.ZipPathOf(kind, gid)));
    }

    private static bool IsKeptByAsana(JsonObject attachment) => attachment["host"]?.GetValue<string>() == ASANA_HOST;

    private static FoundItem FileOf(JsonObject attachment)
    {
        string gid = attachment["gid"]!.GetValue<string>();
        string name = AttachmentName.Clean(attachment["name"]?.GetValue<string>() ?? gid);
        return new FoundItem(RawItemKind.File, gid, $"files/{gid}/{name}");
    }

    private sealed record Fetch(CrawlSlice Job, AsanaImport Import, RawItem Item);

    private sealed record Fetched(IReadOnlyList<FoundItem> Items, JsonArray? Projects);
}

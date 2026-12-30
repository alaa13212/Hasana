using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;

namespace Hasana.Domain.Import;

/// <summary>The workspace's one import from Asana: its token, the Asana workspace picked and how its crawl stands.</summary>
public sealed class AsanaImport
{
    /// <summary>The longest name kept of an Asana workspace or project.</summary>
    public const int MAX_NAME_LENGTH = 300;

    /// <summary>The longest Asana id.</summary>
    public const int MAX_GID_LENGTH = 40;

    /// <summary>How many of the token's last characters are shown.</summary>
    public const int TOKEN_ENDING_LENGTH = 4;

    /// <summary>How many items a crawl fetches before the time left is estimated.</summary>
    private const int ITEMS_BEFORE_ESTIMATE = 10;

    public long Id { get; set; }

    /// <summary>The Asana token, encrypted.</summary>
    public string Token { get; set; } = string.Empty;

    [StringLength(TOKEN_ENDING_LENGTH)] public string TokenEnding { get; set; } = string.Empty;

    public long TokenSavedById { get; set; }

    public DateTimeOffset TokenSavedAt { get; set; }

    /// <summary>The Asana id of the workspace to crawl; null until one is picked.</summary>
    [StringLength(MAX_GID_LENGTH)] public string? WorkspaceGid { get; set; }

    [StringLength(MAX_NAME_LENGTH)] public string? WorkspaceName { get; set; }

    public CrawlState State { get; set; }

    /// <summary>Counts the times a crawl was started or resumed; work queued for an earlier one is dropped.</summary>
    public int Run { get; set; }

    /// <summary>Counts the slices queued; only the job of the latest one goes on.</summary>
    public int Slice { get; set; }

    /// <summary>Counts the crawls from the beginning; resuming a stopped or failed one keeps it.</summary>
    public int Round { get; set; }

    /// <summary>The id of the admin who last started the crawl.</summary>
    public long? StartedById { get; set; }

    /// <summary>When the crawl was last started or resumed.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>When the crawl last finished, failed or was stopped.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>How many items were fetched since the crawl was last started or resumed.</summary>
    public int FetchedInRun { get; set; }

    /// <summary>How many fetches in a row did not get through.</summary>
    public int Failures { get; set; }

    /// <summary>Until when Asana's rate limit, or a failed fetch, has the crawl wait.</summary>
    public DateTimeOffset? WaitsUntil { get; set; }

    public CrawlProblem? Problem { get; set; }

    /// <summary>When a workspace admin closed the import, which ended Asana access for good; null while it is open.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    public Person TokenSavedBy { get; set; } = null!;

    /// <summary>Whether the import was closed.</summary>
    public bool IsClosed => ClosedAt is not null;

    /// <summary>Closes the import: the token is deleted and no part of the import can change again.</summary>
    public void Close(DateTimeOffset now)
    {
        ClosedAt = now;
        Token = string.Empty;
        TokenEnding = string.Empty;
    }

    /// <summary>Leaves the crawl as before it was ever started.</summary>
    public void ForgetCrawl()
    {
        State = CrawlState.NotStarted;
        EndedAt = null;
        Problem = null;
    }

    /// <summary>Starts a crawl for the person with <paramref name="personId" />: a new round after a finished one or the first, else the same round again.</summary>
    public void Start(long personId, DateTimeOffset now)
    {
        if (State is CrawlState.NotStarted or CrawlState.Finished)
            Round++;

        Run++;
        State = CrawlState.Running;
        StartedById = personId;
        StartedAt = now;
        EndedAt = null;
        FetchedInRun = 0;
        Failures = 0;
        WaitsUntil = null;
        Problem = null;
    }

    /// <summary>The minutes <paramref name="waiting" /> items take at the pace of those fetched since the crawl was last started; null while there is too little to tell.</summary>
    public int? MinutesLeft(int waiting, DateTimeOffset now)
    {
        if (State != CrawlState.Running || FetchedInRun < ITEMS_BEFORE_ESTIMATE || waiting == 0)
            return null;

        TimeSpan elapsed = now - StartedAt!.Value;
        return Math.Max(1, (int)Math.Ceiling(elapsed.TotalMinutes / FetchedInRun * waiting));
    }

    /// <summary>Ends the running crawl in <paramref name="state" />.</summary>
    public void End(CrawlState state, DateTimeOffset now)
    {
        State = state;
        EndedAt = now;
        WaitsUntil = null;
    }
}

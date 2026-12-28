using Hasana.Application.Attachments;
using Hasana.Application.Branding;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Domain.Attachments;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>What becomes of files whose delete the storage takes and never answers.</summary>
public sealed class SilentStorageTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string TASKS = """[{"gid":"2001","name":"Sketch the hero","num_subtasks":0}]""";

    private InMemoryAttachmentStorage Files => Workspace.Server.Files;

    /// <summary>The stored files that are no part of the Raw crawl.</summary>
    private List<string> Kept => Files.Keys.Where(key => !key.StartsWith("crawl/", StringComparison.Ordinal)).ToList();

    [Fact]
    public async Task A_logo_that_was_not_saved_is_deleted_by_a_later_try()
    {
        IOrganisationBrandingService branding = Workspace.Server.Api<IOrganisationBrandingService>(Workspace.Admin.Browser);
        byte[] svg = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1 1"></svg>"""u8.ToArray();
        byte[] png = TestPictures.Png(1, 1);
        Files.SavesLeft = 1;
        await Assert.ThrowsAnyAsync<Exception>(() => branding.ChangeAsync(new BrandingForm { Name = "Al-Noor", Logo = new LogoUpload { Content = svg, EmailPng = png, Favicon = png, HomeIcon = png } }, Ct));
        Assert.Single(Files.Keys);
        Files.SilentDeletes = 1;

        Workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        await Workspace.RunJobsUntilFilesKeptAsync(0);

        Assert.Equal(0, Files.SilentDeletes);
    }

    [Fact]
    public async Task A_deleted_raw_crawl_leaves_the_storage_by_a_later_try()
    {
        await Crawl.CrawlAsync();
        Assert.NotEmpty(Files.Keys);
        Files.SilentDeletes = 1;

        await Crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);

        await Workspace.RunJobsUntilFilesKeptAsync(0);
        Assert.Equal(0, Files.SilentDeletes);
    }

    [Fact]
    public async Task A_crawl_goes_on_after_a_delete_without_an_answer()
    {
        Files.SilentDeletes = 1;

        await PassingTimeAsync(Workspace.Server.Clock, Crawl.CrawlAsync());

        Assert.Equal(0, Files.SilentDeletes);
    }

    [Fact]
    public async Task A_file_copied_for_an_import_step_that_failed_is_deleted_a_day_later()
    {
        Crawl.Fill("1001", TASKS);
        await Crawl.CrawlAsync();
        await Workspace.Server.StopWorkersAsync();
        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        long load;
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            load = await db.ImportLoads.Select(row => row.Id).SingleAsync(Ct);

        FailingCommits commits = new("INSERT INTO tasks");
        Workspace.Server.Intercept(commits);
        Files.SilentDeletes = 1;
        await PassingTimeAsync(Workspace.Server.Clock, Crawl.RunSliceAsync(load));
        Assert.Equal((1, 0), (commits.Count, Files.SilentDeletes));
        Assert.Single(Kept);

        await RunReleasesADayLaterAsync();

        Assert.Empty(Kept);
    }

    [Fact]
    public async Task An_imported_file_is_kept_after_a_day()
    {
        Crawl.Fill("1001", TASKS);
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        await Workspace.Server.StopWorkersAsync();

        await RunReleasesADayLaterAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Attachment file = await db.Attachments.SingleAsync(attachment => attachment.StorageKey != null, Ct);
        Assert.Contains(file.StorageKey, Kept);
    }

    [Fact]
    public async Task A_storage_that_never_answers_is_logged_as_the_server_starts()
    {
        HasanaSession other = Workspace.AddServer(builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.UseSetting(AttachmentStorageSettings.KIND_KEY, "azureblob");
            builder.UseSetting(AzureBlobStorageSettings.CONTAINER_KEY, "files");
            builder.UseSetting(AzureBlobStorageSettings.CONNECTION_STRING_KEY, "UseDevelopmentStorage=true");
        });
        other.Files.SilentDeletes = 1;
        await other.StartWorkersAsync();

        await PassingTimeAsync(other.Clock, other.Log.WaitForAsync("Attachment storage cannot be used", Ct));

        Assert.Equal(0, other.Files.SilentDeletes);
    }

    /// <summary>Waits for <paramref name="work" /> while <paramref name="clock" /> moves on.</summary>
    private static async Task PassingTimeAsync(FakeTimeProvider clock, Task work)
    {
        while (!work.IsCompleted)
        {
            clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        await work;
    }

    private async Task RunReleasesADayLaterAsync()
    {
        Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        using DueJobs releases = new(Workspace.Server, JobRunner<ReleaseAttachmentContent>.Type);
        int ran = 0;
        while (await releases.TryRunNextAsync())
            ran++;

        Assert.NotEqual(0, ran);
    }
}

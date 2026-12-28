using System.IO.Compression;
using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>The photos of Asana's users, from the crawl to the people of the workspace.</summary>
public sealed class AsanaPhotoImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string NOUR = "nour@example.com";

    /// <summary>Another picture than <see cref="TestPictures.AsciiBmp" />.</summary>
    private static readonly string OTHER_PHOTO = $"{TestPictures.AsciiBmp[..^1]}\u0001";

    private int _replaced;

    [Fact]
    public async Task People_an_import_makes_and_people_already_here_show_their_Asana_photo()
    {
        Staff(("600", Lead.Email), ("601", NOUR), ("602", null), ("603", "rami@example.com"));
        Assign("600", "601", "602", "603");
        Photograph("600", "601", "602");
        await Crawl.CrawlAsync();
        Assert.Empty(await ShownAsync());

        await LoadAsync();

        IReadOnlyDictionary<string, ShownPersonPicture> shown = await ShownAsync();
        Assert.Equal(new[] { Lead.Email, NOUR, "asana-602@asana.invalid" }.Order(), shown.Keys.Order());
        using HttpClient client = Workspace.Server.CreateDefaultClient(new CookieContainerHandler(Lead.Browser));
        using HttpResponseMessage picture = await client.GetAsync(PersonPictureRoutes.PathOf(shown[NOUR].PictureId, PersonPictureSize.Large), Ct);
        Assert.Equal((HttpStatusCode.OK, "image/webp"), (picture.StatusCode, picture.Content.Headers.ContentType!.MediaType));
    }

    [Fact]
    public async Task The_crawl_takes_the_large_photo_and_sends_its_address_no_token()
    {
        Photograph("600");
        Give("600", new JsonObject { ["image_128x128"] = "https://photos.example/small/600", ["image_1024x1024"] = AddressOf("600") });

        await Crawl.CrawlAsync();

        Assert.Equal(1, Crawl.Asana.TimesAsked(AddressOf("600")));
        Assert.DoesNotContain(Crawl.Asana.Asked, asked => asked.StartsWith("https://photos.example/small/", StringComparison.Ordinal));
        Assert.Equal(0, await PhotosLeftOutAsync());
    }

    [Fact]
    public async Task A_user_with_only_the_smaller_photo_shows_that_one()
    {
        Photograph("600");
        Give("600", new JsonObject { ["image_128x128"] = AddressOf("600") });
        await Crawl.CrawlAsync();

        await LoadAsync();

        Assert.Equal(Lead.Email, Assert.Single(await ShownAsync()).Key);
    }

    [Fact]
    public async Task An_import_uses_the_crawled_photo_once_its_address_stopped_working()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        Crawl.Asana.Errors[AddressOf("600")] = HttpStatusCode.Forbidden;
        Crawl.Asana.IsDown = true;
        int asked = Crawl.Asana.Asked.Count;

        await LoadAsync();

        Assert.Single(await ShownAsync());
        Assert.Equal(asked, Crawl.Asana.Asked.Count);
    }

    [Fact]
    public async Task An_uploaded_picture_stays_and_a_removed_one_does_not_come_back_until_the_Asana_photo_is_picked()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        IPersonPictureService pictures = Workspace.Server.Api<IPersonPictureService>(Lead.Browser);
        await pictures.UploadAsync(new PersonPictureForm { Content = TestPictures.Png(300, 300) }, Ct);
        long uploaded = Assert.Single(await ShownAsync()).Value.PictureId;

        await LoadAsync(ImportLoadKind.Trial);
        Assert.Equal(uploaded, Assert.Single(await ShownAsync()).Value.PictureId);

        await pictures.RemoveOwnAsync(Ct);
        await Crawl.Load.RemoveTrialAsync(Ct);
        Rephotograph("600", OTHER_PHOTO);
        await Crawl.CrawlAgainAsync();
        await LoadAsync();
        Assert.Empty(await ShownAsync());

        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            (await db.People.SingleAsync(person => person.Id == Lead.Id, Ct)).PickPicture(PersonPictureSource.Asana);
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal(await AsanaPictureIdAsync(), Assert.Single(await ShownAsync()).Value.PictureId);
    }

    [Fact]
    public async Task A_second_crawl_downloads_only_photos_that_changed_and_an_import_keeps_an_unchanged_one()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        await LoadAsync(ImportLoadKind.Trial);
        long first = await AsanaPictureIdAsync();
        await Crawl.Load.RemoveTrialAsync(Ct);

        Give("600", new JsonObject { ["image_1024x1024"] = $"{PathOf("600")}?signature=second" });
        await Crawl.CrawlAgainAsync();
        Assert.Equal(1, Downloads());

        Rephotograph("600", TestPictures.AsciiBmp);
        await Crawl.CrawlAgainAsync();
        await LoadAsync(ImportLoadKind.Trial);
        Assert.Equal((2, first), (Downloads(), await AsanaPictureIdAsync()));
        await Crawl.Load.RemoveTrialAsync(Ct);

        Rephotograph("600", OTHER_PHOTO);
        await Crawl.CrawlAgainAsync();
        await LoadAsync(ImportLoadKind.Trial);
        Assert.Equal(3, Downloads());
        Assert.NotEqual(first, await AsanaPictureIdAsync());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_photo_that_does_not_download_leaves_the_crawl_and_the_import_as_they_are(HttpStatusCode answer)
    {
        Staff(("600", Lead.Email), ("601", NOUR));
        Assign("600", "601");
        Photograph("600", "601");
        Crawl.Asana.Errors[AddressOf("600")] = answer;

        await Crawl.CrawlAsync();
        Assert.Equal((1, 1), (await PhotosLeftOutAsync(), Crawl.Asana.TimesAsked(AddressOf("600"))));
        await LoadAsync();

        Assert.Equal(NOUR, Assert.Single(await ShownAsync()).Key);
    }

    [Fact]
    public async Task Photos_that_all_fail_neither_use_up_nor_inherit_the_failures_of_the_crawl()
    {
        string[] gids = PhotographMany();
        foreach (string gid in gids)
            Crawl.Asana.Errors[AddressOf(gid)] = HttpStatusCode.InternalServerError;

        bool hasFailed = false;
        BeforeQuery end = new("INSERT INTO asana_users");
        Workspace.Server.Intercept(end);
        end.Run(() =>
        {
            hasFailed = true;
            throw new IOException("The database did not answer.");
        });
        FakeAsana.Gate last = Crawl.Asana.Hold(PathOf(gids[^1]));
        await StartFirstCrawlAsync();
        while (!last.Reached.Task.IsCompleted)
            await TickAsync(TimeSpan.FromSeconds(1));

        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.AsanaImports.ExecuteUpdateAsync(set => set.SetProperty(import => import.Failures, 4), Ct);
        last.Opened.SetResult();

        await CrawlThroughWaitsAsync(CrawlState.Finished);

        Assert.True(hasFailed);
        Assert.Equal(gids.Length, await PhotosLeftOutAsync());
        Assert.All(gids, gid => Assert.Equal(1, Crawl.Asana.TimesAsked(AddressOf(gid))));
    }

    [Fact]
    public async Task A_photo_left_out_is_tried_again_by_the_next_crawl_also_after_one_that_failed()
    {
        Photograph("600");
        Crawl.Asana.Errors[AddressOf("600")] = HttpStatusCode.InternalServerError;
        await Crawl.CrawlAsync();

        await Crawl.CrawlAgainAsync();
        Assert.Equal((1, 2), (await PhotosLeftOutAsync(), Downloads()));

        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.AsanaImports.ExecuteUpdateAsync(set => set.SetProperty(import => import.State, CrawlState.Failed), Ct);
        Crawl.Asana.Errors.Clear();
        await Crawl.CrawlAgainAsync();

        Assert.Equal((0, 3), (await PhotosLeftOutAsync(), Downloads()));
    }

    [Fact]
    public async Task A_photo_whose_content_stalls_is_left_out_within_seconds()
    {
        Photograph("600");
        Crawl.Asana.Stalled.Add(AddressOf("600"));
        await StartFirstCrawlAsync();
        while (Downloads() == 0)
            await TickAsync(TimeSpan.FromSeconds(1));

        DateTimeOffset asked = Workspace.Server.Clock.GetUtcNow();
        while ((await Crawl.Import.GetAsync(Ct)).Crawl.State == CrawlState.Running)
        {
            Assert.True(Workspace.Server.Clock.GetUtcNow() - asked < TimeSpan.FromMinutes(5), "The crawl still waits for the photo.");
            await TickAsync(TimeSpan.FromSeconds(1));
        }

        Assert.Equal((CrawlState.Finished, 1), ((await Crawl.Import.GetAsync(Ct)).Crawl.State, await PhotosLeftOutAsync()));
    }

    [Fact]
    public async Task Asana_not_answering_for_the_user_of_a_photo_fails_the_crawl()
    {
        Photograph("600");
        Crawl.Asana.Errors["users/600"] = HttpStatusCode.InternalServerError;
        await StartFirstCrawlAsync();

        await CrawlThroughWaitsAsync(CrawlState.Failed);

        Assert.Equal((CrawlProblem.AsanaUnreachable, 5), ((await Crawl.Import.GetAsync(Ct)).Crawl.Problem, Crawl.Asana.TimesAsked("users/600")));
    }

    [Fact]
    public async Task Storage_that_fails_a_photo_fails_the_crawl()
    {
        Photograph("600");
        FakeAsana.Gate photo = Crawl.Asana.Hold(PathOf("600"));
        await StartFirstCrawlAsync();
        while (!photo.Reached.Task.IsCompleted)
            await TickAsync(TimeSpan.FromSeconds(1));

        Workspace.Server.Files.IsFailingSaves = true;
        photo.Opened.SetResult();
        await CrawlThroughWaitsAsync(CrawlState.Failed);

        Assert.Equal(CrawlProblem.ItemNotKept, (await Crawl.Import.GetAsync(Ct)).Crawl.Problem);
    }

    [Fact]
    public async Task Someone_who_joined_Hasana_after_the_crawl_and_is_in_no_loaded_project_shows_their_photo_and_nobody_is_made()
    {
        Staff(("601", NOUR), ("603", "rami@example.com"));
        Photograph("601", "603");
        await Crawl.CrawlAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            db.People.Add(new Person { Name = "Nour Aziz", Email = NOUR, CreatedAt = Workspace.Server.Clock.GetUtcNow() });
            await db.SaveChangesAsync(Ct);
        }

        await LoadAsync();

        Assert.Equal(NOUR, Assert.Single(await ShownAsync()).Key);
        await using HasanaDbContext after = Workspace.Server.OpenDatabase();
        Assert.False(await after.People.AnyAsync(person => person.Email == "rami@example.com", Ct));
    }

    [Fact]
    public async Task A_slow_job_of_an_earlier_load_does_not_bring_back_the_photo_a_later_one_replaced()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        await LoadAsync(ImportLoadKind.Trial);
        await Crawl.Load.RemoveTrialAsync(Ct);
        Rephotograph("600", OTHER_PHOTO);
        await Crawl.CrawlAgainAsync();
        await Workspace.Server.StopWorkersAsync();

        long newest = 0;
        BeforeQuery copying = new("INSERT INTO jobs");
        Workspace.Server.Intercept(copying);
        copying.Run(async () =>
        {
            Rephotograph("600", $"{TestPictures.AsciiBmp[..^1]}\u0002");
            await Crawl.CrawlAgainAsync();
            await LoadAsync(ImportLoadKind.Trial);
            newest = await AsanaPictureIdAsync();
        });
        await using AsyncServiceScope scope = Workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJobHandler<KeepAsanaPhoto>>().HandleAsync(new KeepAsanaPhoto("600"), Ct);

        Assert.NotEqual(0, newest);
        Assert.Equal(newest, await AsanaPictureIdAsync());
    }

    [Fact]
    public async Task A_photo_at_an_address_that_is_not_https_is_never_asked_for()
    {
        const string address = "http://photos.example/600.png";
        Photograph("600");
        Give("600", new JsonObject { ["image_1024x1024"] = address });

        await Crawl.CrawlAsync();

        Assert.Equal((1, 0), (await PhotosLeftOutAsync(), Crawl.Asana.TimesAsked(address)));
    }

    [Fact]
    public async Task A_photo_that_is_no_picture_leaves_the_import_finished_and_the_others_shown()
    {
        Staff(("600", Lead.Email), ("601", NOUR));
        Assign("600", "601");
        Photograph("600", "601");
        Crawl.Asana.Files["600.png"] = "not a picture";
        await Crawl.CrawlAsync();

        await LoadAsync();

        Assert.Equal(NOUR, Assert.Single(await ShownAsync()).Key);
    }

    [Fact]
    public async Task A_photo_storage_does_not_answer_for_leaves_the_import_finished_and_arrives_once_it_does()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Workspace.Server.Files.SilentKey = await db.RawItems.Where(item => item.Kind == RawItemKind.Photo).Select(item => item.StorageKey).SingleAsync(Ct);
        await Crawl.StartAsync(ImportLoadKind.Bulk);
        Assert.Equal(ImportLoadState.Finished, (await Crawl.UntilLoadedAsync()).Load!.State);

        while (!await db.Jobs.AnyAsync(job => job.Type == JobRunner<KeepAsanaPhoto>.Type && job.LastError != null, Ct))
        {
            Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(10));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Workspace.Server.Files.SilentKey = null;
        while ((await ShownAsync()).Count == 0)
        {
            Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }
    }

    [Fact]
    public async Task Photos_stay_with_their_people_when_the_trial_and_the_crawled_data_go()
    {
        Staff(("601", NOUR));
        Assign("601");
        Photograph("601");
        await Crawl.CrawlAsync();
        await LoadAsync(ImportLoadKind.Trial);

        await Crawl.Load.RemoveTrialAsync(Ct);
        await Crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);

        Assert.Equal(NOUR, Assert.Single(await ShownAsync()).Key);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.RawItems.AnyAsync(Ct));
    }

    [Fact]
    public async Task People_a_failed_import_brought_in_have_their_photos()
    {
        Staff(("601", NOUR));
        Assign("601");
        Photograph("601");
        await Crawl.CrawlAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.RawItems.Where(item => item.Kind == RawItemKind.Project && item.Project!.Gid == "1002").ExecuteUpdateAsync(set => set.SetProperty(item => item.IsStored, false), Ct);
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.AsanaProjects.Where(project => project.Gid == "1002").ExecuteUpdateAsync(set => set.SetProperty(project => project.Name, "Zoo site"), Ct);

        await LoadAsync(expected: ImportLoadState.Failed);

        Assert.Equal(NOUR, Assert.Single(await ShownAsync()).Key);
    }

    [Fact]
    public async Task The_zip_of_a_project_holds_the_photos()
    {
        Photograph("600");
        await Crawl.CrawlAsync();
        using HttpClient client = Workspace.Server.CreateDefaultClient(new CookieContainerHandler(Workspace.Admin.Browser));

        await using Stream content = await client.GetStreamAsync(RawCrawlRoutes.PathOf(await Crawl.ProjectIdAsync(SPRING)), Ct);

        using MemoryStream file = new();
        await content.CopyToAsync(file, Ct);
        await using ZipArchive zip = new(file);
        ZipArchiveEntry photo = Assert.Single(zip.Entries, entry => entry.FullName == "shared/photos/600.png");
        Assert.Equal(TestPictures.AsciiBmp.Length, photo.Length);
    }

    private static string PathOf(string gid) => $"https://photos.example/{gid}.png";

    private static string AddressOf(string gid) => $"{PathOf(gid)}?signature=first";

    private void Staff(params (string Gid, string? Email)[] users) => Crawl.Staff(users.Select(user => (user.Gid, $"Person {user.Gid}", user.Email)).ToArray());

    /// <summary>Has Asana list one task of Spring release for each of <paramref name="gids" />, assigned to them.</summary>
    private void Assign(params string[] gids) => Crawl.Fill("1001", new JsonArray(gids.Select(gid => (JsonNode)new JsonObject
    {
        ["gid"] = $"2{gid}",
        ["name"] = $"Task of {gid}",
        ["num_subtasks"] = 0,
        ["assignee"] = new JsonObject { ["gid"] = gid, ["name"] = $"Person {gid}" },
    }).ToArray()).ToJsonString());

    /// <summary>Gives each of the listed users <paramref name="gids" /> a photo in Asana.</summary>
    private void Photograph(params string[] gids)
    {
        foreach (string gid in gids)
        {
            Crawl.Asana.Files[$"{gid}.png"] = TestPictures.AsciiBmp;
            Give(gid, new JsonObject { ["image_1024x1024"] = AddressOf(gid) });
        }
    }

    /// <summary>Gives more users than a crawl may have failures in a row a photo in Asana; their Asana ids.</summary>
    private string[] PhotographMany()
    {
        string[] gids = Enumerable.Range(610, 7).Select(gid => $"{gid}").ToArray();
        Staff(gids.Select(gid => (gid, (string?)$"person{gid}@example.com")).ToArray());
        Photograph(gids);
        return gids;
    }

    /// <summary>Gives the listed user <paramref name="gid" /> the photo <paramref name="content" /> at an address no photo had before.</summary>
    private void Rephotograph(string gid, string content)
    {
        Crawl.Asana.Files[$"{gid}.png"] = content;
        Give(gid, new JsonObject { ["image_1024x1024"] = $"https://photos.example/{++_replaced}/{gid}.png" });
    }

    /// <summary>Has Asana name <paramref name="photo" /> for the listed user <paramref name="gid" />.</summary>
    private void Give(string gid, JsonObject photo)
    {
        const string users = "workspaces/100/users";
        JsonNode reply = JsonNode.Parse(Crawl.Asana.Changed[users])!;
        JsonNode user = reply["data"]!.AsArray().Single(listed => listed!["gid"]!.GetValue<string>() == gid)!;
        user["photo"] = photo;
        Crawl.Asana.Changed[users] = reply.ToJsonString();
        Crawl.Asana.Changed[$"users/{gid}"] = new JsonObject { ["data"] = user.DeepClone() }.ToJsonString();
    }

    private async Task StartFirstCrawlAsync()
    {
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await Crawl.Import.StartCrawlAsync(Ct);
    }

    /// <summary>Moves the clock on by <paramref name="time" /> and lets the server's workers go on.</summary>
    private async Task TickAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
    }

    /// <summary>Has the crawl that runs end in <paramref name="expected" />, moving the clock to the end of every wait before a failed fetch is tried again.</summary>
    private async Task CrawlThroughWaitsAsync(CrawlState expected)
    {
        while (true)
        {
            CrawlView crawl = (await Crawl.UntilAsync(view => view.Crawl.State != CrawlState.Running || view.Crawl.WaitsUntil > Workspace.Server.Clock.GetUtcNow(), "The crawl neither ended nor waits.")).Crawl;
            if (crawl.State != CrawlState.Running)
            {
                Assert.Equal(expected, crawl.State);
                return;
            }

            Workspace.Server.Clock.Advance(crawl.WaitsUntil!.Value - Workspace.Server.Clock.GetUtcNow());
        }
    }

    /// <summary>How many items the crawl left out besides the custom fields, which the plan of the faked workspace does not offer.</summary>
    private async Task<int> PhotosLeftOutAsync() => (await Crawl.Import.GetAsync(Ct)).Crawl.RefusedItems - 1;

    private int Downloads() => Crawl.Asana.Asked.Count(asked => asked.StartsWith("https://photos.example/", StringComparison.Ordinal));

    /// <summary>Runs a load of <paramref name="kind" />, a trial taking Spring release, to its end, and every job it queued for the photos.</summary>
    private async Task LoadAsync(ImportLoadKind kind = ImportLoadKind.Bulk, ImportLoadState expected = ImportLoadState.Finished)
    {
        await Crawl.StartAsync(kind, kind == ImportLoadKind.Trial ? [SPRING] : []);
        Assert.Equal(expected, (await Crawl.UntilLoadedAsync()).Load!.State);
        using DueJobs jobs = new(Workspace.Server, JobRunner<KeepAsanaPhoto>.Type);
        while (await jobs.TryRunNextAsync())
        {
        }
    }

    /// <summary>The picture everyone sees of each person who has one, by the person's email.</summary>
    private async Task<IReadOnlyDictionary<string, ShownPersonPicture>> ShownAsync()
    {
        IReadOnlyList<ShownPersonPicture> shown = await Workspace.Server.Api<IPersonPictureService>(Lead.Browser).GetPicturesAsync(Ct);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Dictionary<long, string> emails = await db.People.ToDictionaryAsync(person => person.Id, person => person.Email, Ct);
        return shown.ToDictionary(picture => emails[picture.PersonId]);
    }

    private async Task<long> AsanaPictureIdAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.PersonPictures.Where(picture => picture.PersonId == Lead.Id && picture.Source == PersonPictureSource.Asana).Select(picture => picture.Id).SingleAsync(Ct);
    }
}

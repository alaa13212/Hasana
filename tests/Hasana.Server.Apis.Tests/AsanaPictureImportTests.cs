using System.Net;
using System.Text.Json;
using Hasana.Application.Attachments;
using Hasana.Application.Tasks;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The pictures and files that come from Asana: their small copies, and their places in the texts that show them.</summary>
public sealed class AsanaPictureImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    /// <summary>What Asana's plain text holds where a file stands, before the file's id.</summary>
    private const string ADDRESS = "https://app.asana.com/app/asana/-/get_asset?asset_id=";

    /// <summary><see cref="ADDRESS" /> as it stays in Markdown.</summary>
    private const string KEPT_ADDRESS = @"https://app.asana.com/app/asana/-/get\_asset?asset\_id=";

    [Fact]
    public async Task An_imported_picture_gets_a_small_copy_once_it_is_scanned()
    {
        Crawl.Asana.Files["3001"] = TestPictures.AsciiBmp;
        Crawl.Fill("1001", """[{"gid":"2001","name":"Sketch the hero","num_subtasks":0}]""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        long id = await UntilCopiedAsync();
        using HttpResponseMessage copy = await new AttachmentCalls(Workspace, Lead).Client.GetAsync(AttachmentRoutes.SmallCopyPathOf(id), Ct);
        Assert.Equal((HttpStatusCode.OK, "image/webp"), (copy.StatusCode, copy.Content.Headers.ContentType!.MediaType));
    }

    [Fact]
    public async Task Pictures_and_files_show_where_a_description_and_a_comment_had_them_and_stay_listed_once()
    {
        Fill(($"Before\n{ADDRESS}3001\nafter {ADDRESS}3003.", null));
        Attach("2001", ("3001", "hero.png"), ("3003", "plan.pdf"), ("3004", "note.mp3"));
        Say("2001", $"Look: {ADDRESS}3001 and {ADDRESS}3004");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Dictionary<string, long> ids = await db.Attachments.ToDictionaryAsync(file => file.Name, file => file.Id, Ct);
        TaskItem task = await db.Tasks.SingleAsync(Ct);
        Assert.Equal($"Before\\\n![](hasana:attachment/{ids["hero.png"]})\\\nafter [](hasana:attachment/{ids["plan.pdf"]}).", task.Description);
        Assert.Equal($"Look: ![](hasana:attachment/{ids["hero.png"]}) and [](hasana:attachment/{ids["note.mp3"]})", await db.Comments.Select(comment => comment.Body).SingleAsync(Ct));
        await db.Attachments.ExecuteUpdateAsync(set => set.SetProperty(file => file.Scan, ScanState.Ready), Ct);
        TaskDetail shown = await Workspace.Server.Api<ITaskService>(Lead.Browser).GetTaskAsync(task.Id, Ct);
        Assert.Equal(["hero.png", "note.mp3", "plan.pdf"], shown.Attachments!.Select(file => file.Name).Order());
        string html = shown.DescriptionHtml;
        Assert.Contains(AttachmentRoutes.ContentPathOf(ids["plan.pdf"]), html);
        Assert.Contains($"<img src=\"{AttachmentRoutes.ContentPathOf(ids["hero.png"])}", html);
        Assert.DoesNotContain("app.asana.com", html);
    }

    [Fact]
    public async Task A_link_kept_outside_Asana_shows_as_a_link_even_when_it_is_named_like_a_picture()
    {
        Fill(($"See {ADDRESS}3002", null));
        Crawl.Asana.Changed["attachments/2001"] = """{"data":[{"gid":"3002","name":"Brief.png","host":"gdrive","view_url":"https://docs.google.com/document/d/brief"}]}""";

        await LoadAsync();

        Assert.Equal($"See []({await AddressOfAsync("Brief.png")})", await DescriptionAsync());
    }

    [Fact]
    public async Task An_address_of_a_file_that_did_not_arrive_or_is_on_another_task_stays()
    {
        Crawl.Fill("1001", $$"""
            [{"gid":"2001","name":"Build the hero","num_subtasks":0,"notes":{{Json($"See {ADDRESS}3009, {ADDRESS}3010 and {ADDRESS}3003")}}},{"gid":"2002","name":"Plan","num_subtasks":0}]
            """);
        Crawl.Asana.Changed["attachments/2001"] = """{"data":[{"gid":"3009","name":"lost.png","host":"asana"}]}""";
        Crawl.Asana.Errors["attachments/3009"] = HttpStatusCode.NotFound;
        Attach("2002", ("3003", "plan.pdf"));

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal($"See {KEPT_ADDRESS}3009, {KEPT_ADDRESS}3010 and {KEPT_ADDRESS}3003", await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.Description).SingleAsync(Ct));
    }

    [Fact]
    public async Task What_stands_right_beside_an_address_stays_as_it_was()
    {
        const string profile = "https://app.asana.com/0/profile/700";
        const string link = "https://app.asana.com/1/100/project/1002/task/2002?focus=true";
        const string mention = $"<a href=\"{profile}\" data-asana-gid=\"600\" data-asana-type=\"user\">@Lina Haddad</a>";
        string plain = $"*{ADDRESS}3001*Wow!{ADDRESS}3003!{ADDRESS}3001{ADDRESS}3003{profile}{ADDRESS}3001{profile} {link}{ADDRESS}3001{link} \\!{ADDRESS}30032 parts";
        Fill((plain, $"<body>{plain.Replace(profile, mention).Replace($"{ADDRESS}3001", "<img data-asana-gid=\"3001\">").Replace($"{ADDRESS}3003", "<img data-asana-gid=\"3003\">")}</body>"));
        Attach("2001", ("3001", "hero.png"), ("3003", "plan.pdf"));
        Crawl.Fill("1002", """[{"gid":"2002","name":"Archive it","num_subtasks":0}]""");

        await LoadAsync();

        string picture = $"![]({await AddressOfAsync("hero.png")})";
        string file = $"[]({await AddressOfAsync("plan.pdf")})";
        string lina = $"[](hasana:person/{Lead.Id})";
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        string task = $"[](hasana:task/{await db.Tasks.Where(row => row.AsanaGid == "2002").Select(row => row.Id).SingleAsync(Ct)})";
        Assert.Equal($@"\*{picture}\*Wow\!{file}!{picture}{file}{lina}{picture}{lina} {task}{picture}{task} \\\!{file}2 parts", await DescriptionAsync());
    }

    [Theory]
    [InlineData("approved")]
    [InlineData("pending")]
    public async Task Comments_and_verdicts_of_an_approval_show_the_files_that_moved_to_its_parent_task(string status)
    {
        Fill((string.Empty, null), "\"num_subtasks\":1");
        Attach("2001");
        Say("2001");
        Crawl.Asana.Changed["tasks/2001/subtasks"] = $$"""
            {"data":[{"gid":"2020","name":"Sign off","resource_subtype":"approval","approval_status":"{{status}}","completed":false,"assignee":{"gid":"600","name":"Lina Haddad"},"num_subtasks":0}]}
            """;
        Attach("2020", ("3001", "hero.png"));
        Say("2020", $"Early {ADDRESS}3001", $"Late {ADDRESS}3001");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        string picture = $"![]({await AddressOfAsync("hero.png")})";
        List<string> verdicts = await db.ReviewVerdicts.Select(verdict => verdict.Comment).ToListAsync(Ct);
        List<string> comments = await db.Comments.OrderBy(comment => comment.Id).Select(comment => comment.Body).ToListAsync(Ct);
        Assert.Equal([$"**Sign off**\n\nEarly {picture}", $"**Sign off**\n\nLate {picture}"], [.. comments, .. verdicts.Select(verdict => $"**Sign off**\n\n{verdict}")]);
        Assert.Equal(status == "approved" ? 1 : 0, verdicts.Count);
    }

    [Fact]
    public async Task A_text_cut_to_its_longest_never_ends_in_half_a_picture()
    {
        string filler = new('x', TaskItem.MAX_DESCRIPTION_LENGTH - 10);
        string commentFiller = new('x', Comment.MAX_BODY_LENGTH);
        Fill(($"{filler} {ADDRESS}3001", null));
        Attach("2001", ("3001", "hero.png"), ("3003", "plan.pdf"));
        Say("2001", $"{commentFiller[..^1]}{ADDRESS}3001", $"{commentFiller[..^2]}{ADDRESS}3001", $"{commentFiller[..^5]} {ADDRESS}3003");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(filler, await DescriptionAsync());
        Assert.Equal([commentFiller[..^1], commentFiller[..^2], commentFiller[..^5]], await db.Comments.OrderBy(comment => comment.Id).Select(comment => comment.Body).ToListAsync(Ct));
    }

    [Fact]
    public async Task Removing_a_trial_leaves_none_of_the_files_its_texts_showed()
    {
        Fill(($"See {ADDRESS}3001", null));
        Attach("2001", ("3001", "hero.png"));
        await Crawl.CrawlAsync();
        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        await Crawl.UntilLoadedAsync();
        Assert.Contains("![](hasana:attachment/", await DescriptionAsync());

        await Crawl.Load.RemoveTrialAsync(Ct);

        await AssertNothingIsLeftAsync();
    }

    [Fact]
    public async Task A_load_that_fails_after_a_text_showed_a_file_leaves_neither()
    {
        Crawl.Fill("1002", $$"""[{"gid":"2001","name":"Archive it","num_subtasks":0,"notes":{{Json($"See {ADDRESS}3001")}}}]""");
        Attach("2001", ("3001", "hero.png"));
        Crawl.Fill("1001", """[{"gid":"2002","name":"Build the hero","num_subtasks":0}]""");
        Attach("2002", ("3003", "plan.pdf"));
        await Crawl.CrawlAsync();
        await Workspace.Server.StopWorkersAsync();
        await Crawl.StartAsync(ImportLoadKind.Bulk);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long load = await db.ImportLoads.Select(row => row.Id).SingleAsync(Ct);
        await Crawl.RunSliceAsync(load);
        Assert.Contains("![](hasana:attachment/", await DescriptionAsync());
        Workspace.Server.Files.IsFailing = true;

        await Crawl.RunSliceAsync(load);

        Assert.Equal(ImportLoadState.Failed, await db.ImportLoads.Select(row => row.State).SingleAsync(Ct));
        await AssertNothingIsLeftAsync();
    }

    private static string Json(string? text) => JsonSerializer.Serialize(text);

    /// <summary>Has Spring release hold one task with the notes given and the JSON member <paramref name="more" />.</summary>
    private void Fill((string Plain, string? Html) notes, string more = "\"num_subtasks\":0") =>
        Crawl.Fill("1001", $$"""[{"gid":"2001","name":"Build the hero","completed":false,"notes":{{Json(notes.Plain)}},"html_notes":{{Json(notes.Html)}},{{more}}}]""");

    /// <summary>Has the Asana task <paramref name="task" /> hold only <paramref name="files" />, kept by Asana.</summary>
    private void Attach(string task, params (string Gid, string Name)[] files)
    {
        Crawl.Asana.Changed[$"attachments/{task}"] = $$"""{"data":[{{string.Join(',', files.Select(file => $$"""{"gid":"{{file.Gid}}","name":"{{file.Name}}","host":"asana"}"""))}}]}""";
        foreach ((string gid, string name) in files)
        {
            Crawl.Asana.Files[gid] = "content";
            Crawl.Asana.Changed[$"attachments/{gid}"] = $$"""{"data":{"gid":"{{gid}}","name":"{{name}}","host":"asana","download_url":"https://asanausercontent.example/files/{{gid}}"} }""";
        }
    }

    /// <summary>Has Lina write <paramref name="texts" />, a minute apart, on the Asana task <paramref name="task" />.</summary>
    private void Say(string task, params string[] texts) => Crawl.Asana.Changed[$"tasks/{task}/stories"] = $$"""
        {"data":[{{string.Join(',', texts.Select((text, index) => $$"""{"gid":"40{{index}}","type":"comment","text":{{Json(text)}},"created_at":"2025-03-01T09:0{{index}}:00.000Z","created_by":{"gid":"600","name":"Lina Haddad"} }"""))}}]}
        """;

    private async Task LoadAsync()
    {
        await Crawl.CrawlAsync();
        Assert.Equal(ImportLoadState.Finished, (await Crawl.LoadEverythingAsync()).Load!.State);
    }

    private async Task AssertNothingIsLeftAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal((0, 0), (await db.Tasks.IgnoreQueryFilters().CountAsync(Ct), await db.Attachments.IgnoreQueryFilters().CountAsync(Ct)));
    }

    /// <summary>The Hasana address of the imported attachment called <paramref name="name" />.</summary>
    private async Task<string> AddressOfAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return new MentionLink(MentionKind.Attachment, await db.Attachments.Where(file => file.Name == name).Select(file => file.Id).SingleAsync(Ct)).ToAddress();
    }

    /// <summary>The description of the Asana task 2001.</summary>
    private async Task<string> DescriptionAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.Description).SingleAsync(Ct);
    }

    /// <summary>Lets the workers run until the imported picture has its small copy, and answers the picture's id.</summary>
    private async Task<long> UntilCopiedAsync()
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            await using HasanaDbContext db = Workspace.Server.OpenDatabase();
            Attachment picture = await db.Attachments.SingleAsync(file => file.Name == "hero.png", Ct);
            if (picture.HasSmallCopy)
                return picture.Id;

            Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The imported picture got no small copy.");
        return 0;
    }
}

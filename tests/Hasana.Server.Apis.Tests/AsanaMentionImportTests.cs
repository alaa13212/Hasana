using System.Text.Json;
using Hasana.Application.Comments;
using Hasana.Application.Import;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>The people and projects that Asana's texts mention, as a load brings the texts in.</summary>
public sealed class AsanaMentionImportTests(PostgresContainer postgres) : AsanaGoalImportTestsBase(postgres)
{
    private const string LINA_ADDRESS = "https://app.asana.com/0/profile/700";

    private const string NOUR_ADDRESS = "https://app.asana.com/1/100/profile/701";

    /// <summary>A text that mentions Lina, and the same as Asana's rich text.</summary>
    private static readonly (string Plain, string Html) ASKS_LINA = ($"Ask {LINA_ADDRESS}, please", $"<body>Ask {Mention(LINA_ADDRESS, ("600", "Lina Haddad"))}, please</body>");

    /// <summary>A text that links to the project Old site, and the same as Asana's rich text.</summary>
    private static readonly (string Plain, string Html) LINKS_OLD_SITE =
        ("See https://app.asana.com/0/1002/list.", "<body>See <a href=\"https://app.asana.com/0/1002/list\" data-asana-gid=\"1002\" data-asana-type=\"project\">Old site</a>.</body>");

    [Theory]
    [InlineData("https://app.asana.com/0/profile/700")]
    [InlineData("https://app.asana.com/1/100/profile/700")]
    [InlineData("https://app.asana.com/0/700/list")]
    [InlineData("https://app.asana.com/0/700/board")]
    [InlineData("https://app.asana.com/0/700/700")]
    public async Task A_mentioned_person_arrives_as_a_Mention_whatever_address_Asana_gives_them(string address)
    {
        await LoadNotesAsync($"Ask {address} first", $"<body>Ask {Mention(address, ("600", "Lina Haddad"))} first</body>");

        Assert.Equal($"Ask [](hasana:person/{Lead.Id}) first", await DescriptionAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long task = await db.Tasks.Select(row => row.Id).SingleAsync(Ct);
        Assert.Contains("Lina Haddad", (await Workspace.Server.Api<ITaskService>(Lead.Browser).GetTaskAsync(task, Ct)).DescriptionHtml);
    }

    [Fact]
    public async Task Mentions_repeated_beside_each_other_and_against_words_digits_and_marks_all_arrive()
    {
        string lina = Mention(LINA_ADDRESS, ("600", "Lina Haddad"));
        string nour = Mention(NOUR_ADDRESS, ("601", "Nour Aziz"));

        await LoadNotesAsync(
            $"{LINA_ADDRESS}{NOUR_ADDRESS} and {LINA_ADDRESS}'s\n- Thanks!{NOUR_ADDRESS}2 *now*({LINA_ADDRESS})and{NOUR_ADDRESS}",
            $"<body>{lina}{nour} and {lina}'s\n<ul><li>Thanks!{nour}2 *now*({lina})and{nour}</li></ul></body>");

        string l = $"[](hasana:person/{Lead.Id})";
        string n = $"[](hasana:person/{await PersonIdAsync("Nour Aziz")})";
        Assert.Equal($"{l}{n} and {l}'s\n- Thanks\\!{n}2 \\*now\\*({l})and{n}", await DescriptionAsync());
    }

    [Fact]
    public async Task A_user_the_crawl_does_not_list_arrives_as_their_name_even_when_assigned_the_task()
    {
        const string address = "https://app.asana.com/0/profile/799";
        Fill(($"Ask {address}!", $"<body>Ask {Mention(address, ("699", "Omar *Star* &amp; [Said]"))}!</body>"), "\"assignee\":{\"gid\":\"699\",\"name\":\"Omar\"}");

        await LoadAsync();

        Assert.Equal(@"Ask @Omar \*Star\* \& \[Said\]!", await DescriptionAsync());
    }

    [Fact]
    public async Task A_person_who_arrives_deactivated_is_mentioned_too()
    {
        const string memberships = """{"data":[{"user":{"gid":"600"},"is_active":true,"is_guest":false},{"user":{"gid":"601"},"is_active":false,"is_guest":false}]}""";
        Fill(($"Ask {NOUR_ADDRESS}", $"<body>Ask {Mention(NOUR_ADDRESS, ("601", "Nour Aziz"))}</body>"));

        await LoadAsync(memberships);

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Person nour = await db.People.SingleAsync(person => person.Name == "Nour Aziz", Ct);
        Assert.NotNull(nour.DeactivatedAt);
        Assert.Equal($"Ask [](hasana:person/{nour.Id})", await DescriptionAsync());
    }

    [Fact]
    public async Task An_address_a_person_typed_stays_beside_a_mention_with_the_same_one()
    {
        string typed = $"<a href=\"{LINA_ADDRESS}\">{LINA_ADDRESS}</a>";

        await LoadNotesAsync(
            $"{LINA_ADDRESS} is {LINA_ADDRESS}, not {LINA_ADDRESS}9 or {NOUR_ADDRESS}",
            $"<body>{typed} is {Mention(LINA_ADDRESS, ("600", "Lina Haddad"))}, not {LINA_ADDRESS}9 or {NOUR_ADDRESS}</body>");

        Assert.Equal($"{LINA_ADDRESS} is [](hasana:person/{Lead.Id}), not {LINA_ADDRESS}9 or {NOUR_ADDRESS}", await DescriptionAsync());
    }

    [Theory]
    [InlineData(LINA_ADDRESS)]
    [InlineData("her page")]
    public async Task A_named_link_to_the_same_address_before_a_mention_never_takes_its_place(string shown)
    {
        await LoadNotesAsync($"{shown} is {LINA_ADDRESS}", $"<body><a href=\"{LINA_ADDRESS}\">her page</a> is {Mention(LINA_ADDRESS, ("600", "Lina Haddad"))}</body>");

        Assert.Equal($"{shown} is [](hasana:person/{Lead.Id})", await DescriptionAsync());
    }

    [Fact]
    public async Task People_and_projects_are_mentioned_in_comments_verdicts_goals_and_status_updates_and_nobody_is_told_or_follows()
    {
        (string plain, string html) = ($"{ASKS_LINA.Plain}\n{LINKS_OLD_SITE.Plain}", $"{ASKS_LINA.Html}\n{LINKS_OLD_SITE.Html}");
        string text = $"\"text\":{Json(plain)},\"html_text\":{Json(html)}";
        string updates = $$"""{"data":[{"gid":"7001","title":"Week 1","status_type":"on_track",{{text}},"created_at":"2025-03-01T09:00:00.000Z"},{"gid":"7002","title":"Week 2","status_type":"on_track","text":{{Json($"Next steps\n{plain}")}},"html_text":{{Json($"<strong>Next steps</strong>\n{html}")}},"created_at":"2025-03-02T09:00:00.000Z"}]}""";
        Fill((plain, html), "\"num_subtasks\":1");
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""{"data":[{"gid":"4001","type":"comment",{{text}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}""";
        Crawl.Asana.Changed["tasks/2001/subtasks"] = """
            {"data":[{"gid":"2020","name":"Sign off","resource_subtype":"approval","approval_status":"approved","completed":true,"assignee":{"gid":"601","name":"Nour Aziz"},"num_subtasks":0}]}
            """;
        Crawl.Asana.Changed["tasks/2020/stories"] = $$"""{"data":[{"gid":"4002","type":"comment",{{text}},"created_by":{"gid":"601","name":"Nour Aziz"} }]}""";
        Crawl.Asana.Changed["status_updates/1001"] = updates;
        Crawl.OfferGoals(("6001", "Grow", "Art", []));
        Crawl.DescribeGoal("6001", $$"""{"notes":{{Json(plain)}},"html_notes":{{Json(html)}}}""");
        Crawl.Asana.Changed["status_updates/6001"] = updates;

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long project = await ProjectIdAsync("1002");
        string arrived = $"Ask [](hasana:person/{Lead.Id}), please\\\nSee [](hasana:project/{project}).";
        Assert.Equal(arrived, await DescriptionAsync());
        Comment comment = await db.Comments.Include(row => row.Mentions).SingleAsync(Ct);
        Assert.Equal(arrived, comment.Body);
        Assert.Equal([(MentionKind.Person, Lead.Id), (MentionKind.Project, project)], comment.Mentions.Select(mention => (mention.Kind, mention.TargetId)).Order());
        Assert.Equal(arrived, await db.ReviewVerdicts.Select(verdict => verdict.Comment).SingleAsync(Ct));
        Assert.Equal(arrived, await db.Goals.Select(goal => goal.Description).SingleAsync(Ct));
        Assert.Equal([(arrived, string.Empty), (string.Empty, arrived)],
            (await db.StatusUpdates.OrderBy(update => update.PostedAt).ToListAsync(Ct)).Select(update => (update.CurrentProgress, update.NextSteps)));
        Assert.Equal([(arrived, string.Empty), (string.Empty, arrived)],
            (await db.GoalStatusUpdates.OrderBy(update => update.PostedAt).ToListAsync(Ct)).Select(update => (update.CurrentProgress, update.NextSteps)));
        Assert.Empty(await db.TaskFollowers.ToListAsync(Ct));
        Assert.Empty(await db.InboxItems.Where(item => item.RecipientId == Lead.Id && item.Kind != NoticeKind.MappingAwaitsSignOff).ToListAsync(Ct));
    }

    [Fact]
    public async Task Editing_an_imported_comment_tells_nobody_of_the_people_it_already_mentioned()
    {
        Crawl.Fill("1001", """[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0}]""");
        string text = $"Ask {NOUR_ADDRESS}";
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""
            {"data":[{"gid":"4001","type":"comment","text":{{Json(text)}},"html_text":{{Json($"<body>Ask {Mention(NOUR_ADDRESS, ("601", "Nour Aziz"))}</body>")}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}
            """;
        await LoadAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Comment comment = await db.Comments.SingleAsync(Ct);

        await Workspace.Server.Api<ICommentService>(Lead.Browser).EditCommentAsync(new EditCommentForm { CommentId = comment.Id, Body = $"{comment.Body} today" }, Ct);

        long nour = await PersonIdAsync("Nour Aziz");
        Assert.False(await db.InboxItems.AnyAsync(item => item.RecipientId == nour, Ct));
        Assert.Empty(await db.TaskFollowers.ToListAsync(Ct));
    }

    [Theory]
    [InlineData("https://app.asana.com/0/1002")]
    [InlineData("https://app.asana.com/0/1002/1002")]
    [InlineData("https://app.asana.com/0/1002/board")]
    [InlineData("https://app.asana.com/1/100/project/1002")]
    [InlineData("https://app.asana.com/1/100/project/1002/list/3003?focus=true")]
    public async Task A_link_to_a_project_arrives_as_a_Mention_whatever_its_address(string address)
    {
        await LoadNotesAsync($"See!{address}, or {address}", null);

        string mention = $"[](hasana:project/{await ProjectIdAsync("1002")})";
        Assert.Equal($"See\\!{mention}, or {mention}", await DescriptionAsync());
    }

    [Fact]
    public async Task A_link_to_a_project_of_an_earlier_load_becomes_a_Mention_and_one_to_a_project_not_in_Hasana_stays()
    {
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();
        await IncludeOldSiteAsync(isIncluded: true);
        Crawl.Fill("1002", $$"""
            [{"gid":"2002","name":"Archive it","completed":false,"num_subtasks":0,"notes":"After https://app.asana.com/0/1001/list and https://app.asana.com/0/1009/list and https://app.asana.com/0/1001/2999"}]
            """);
        await Crawl.CrawlAgainAsync();

        await Crawl.StartAsync(ImportLoadKind.Project, "Old site");
        Assert.Equal(ImportLoadState.Finished, (await Crawl.UntilLoadedAsync()).Load!.State);

        Assert.Equal($"After [](hasana:project/{await ProjectIdAsync("1001")}) and https://app.asana.com/0/1009/list and https://app.asana.com/0/1001/2999", await DescriptionAsync());
    }

    [Fact]
    public async Task Status_updates_and_goals_edited_as_the_load_writes_their_links_keep_the_edits()
    {
        const string edited = "Edited, see https://app.asana.com/0/1002/list";
        Fill(("None", null));
        string update = $$"""{"data":[{"gid":"7001","title":"Week 1","status_type":"on_track","text":{{Json(LINKS_OLD_SITE.Plain)}},"created_at":"2025-03-01T09:00:00.000Z"}]}""";
        Crawl.Asana.Changed["status_updates/1001"] = update;
        Crawl.OfferGoals(("6001", "Grow", "Art", []));
        Crawl.DescribeGoal("6001", $$"""{"notes":{{Json(LINKS_OLD_SITE.Plain)}}}""");
        long load = await Crawl.LoadUntilLinkingAsync();
        await Crawl.RunSliceAsync(load);
        await using HasanaDbContext rival = Workspace.Server.OpenDatabase();
        long project = await ProjectIdAsync("1001");
        long goal = await GoalIdAsync("Grow");
        Task linking;
        await using (IDbContextTransaction editing = await rival.Database.BeginTransactionAsync(Ct))
        {
            await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {project} FOR NO KEY UPDATE; UPDATE status_updates SET current_progress = {edited} WHERE project_id = {project}", Ct);
            await rival.Database.ExecuteSqlAsync($"UPDATE goals SET description = {edited} WHERE id = {goal}", Ct);
            linking = Crawl.RunSliceAsync(load);
            await Task.WhenAny(linking, Workspace.WaitForBlockedAsync(1));
            await editing.CommitAsync(Ct);
        }

        await linking;

        string expected = $"Edited, see [](hasana:project/{await ProjectIdAsync("1002")})";
        Assert.Equal(expected, await rival.StatusUpdates.Select(row => row.CurrentProgress).SingleAsync(Ct));
        Assert.Equal(expected, await rival.Goals.Select(row => row.Description).SingleAsync(Ct));
        Assert.Equal(ImportLoadState.Finished, await rival.ImportLoads.Select(row => row.State).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_text_cut_to_its_longest_never_ends_in_half_a_Mention_or_half_an_Asana_address()
    {
        string mention = Mention(LINA_ADDRESS, ("600", "Lina Haddad"));
        string filler = new('x', Comment.MAX_BODY_LENGTH - 10);
        Crawl.Fill("1001", """[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0}]""");
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""
            {"data":[{"gid":"4001","type":"comment","text":{{Json($"{filler} {LINA_ADDRESS}")}},"html_text":{{Json($"<body>{filler} {mention}</body>")}},"created_by":{"gid":"600","name":"Lina Haddad"} },
            {"gid":"4002","type":"comment","text":{{Json($"{filler[..^20]} https://app.asana.com/0/1002/2999")}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}
            """;

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([filler, filler[..^20]], await db.Comments.OrderBy(comment => comment.Id).Select(comment => comment.Body).ToListAsync(Ct));
    }

    private static string Mention(string address, (string Gid, string Name) user) =>
        $"<a href=\"{address}\" data-asana-gid=\"{user.Gid}\" data-asana-accessible=\"true\" data-asana-type=\"user\" data-asana-dynamic=\"true\">@{user.Name}</a>";

    private static string Json(string? text) => JsonSerializer.Serialize(text);

    /// <summary>Has Spring release hold one task with the notes given and the JSON member <paramref name="more" />.</summary>
    private void Fill((string Plain, string? Html) notes, string more = "\"num_subtasks\":0") => Crawl.Fill("1001",
        $$"""[{"gid":"2001","name":"Build the hero","completed":false,"notes":{{Json(notes.Plain)}},"html_notes":{{Json(notes.Html)}},{{more}}}]""");

    private Task LoadNotesAsync(string notes, string? html)
    {
        Fill((notes, html));
        return LoadAsync();
    }

    /// <summary>Crawls Asana, whose people are Lina and Nour with the reply <paramref name="memberships" /> on their memberships, and runs the bulk import.</summary>
    private async Task LoadAsync(string? memberships = null)
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", "nour@example.com")], memberships);
        Crawl.Asana.Changed.TryAdd("status_updates/1001", """{"data":[]}""");
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
    }

    private async Task<string> DescriptionAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Tasks.Select(task => task.Description).SingleAsync(Ct);
    }

    private async Task<long> PersonIdAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.People.Where(person => person.Name == name).Select(person => person.Id).SingleAsync(Ct);
    }

    private async Task<long> ProjectIdAsync(string gid)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Projects.Where(project => project.AsanaGid == gid).Select(project => project.Id).SingleAsync(Ct);
    }
}

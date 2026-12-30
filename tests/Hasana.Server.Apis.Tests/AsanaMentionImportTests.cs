using System.Text.Json;
using Hasana.Application.Comments;
using Hasana.Application.Import;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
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
        Assert.Equal($"{l}{n} and {l}'s\n\n- Thanks\\!{n}2 \\*now\\*({l})and{n}", await DescriptionAsync());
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

        Assert.Equal($"[her page]({LINA_ADDRESS}) is [](hasana:person/{Lead.Id})", await DescriptionAsync());
    }

    [Fact]
    public async Task People_and_projects_are_mentioned_in_comments_verdicts_goals_and_status_updates_and_nobody_is_told_or_follows()
    {
        (string plain, string html) = ($"{ASKS_LINA.Plain}\n{LINKS_OLD_SITE.Plain}", $"{ASKS_LINA.Html}\n{LINKS_OLD_SITE.Html}");
        string text = $"\"text\":{Json(plain)},\"html_text\":{Json(html)}";
        string updates = $$"""{"data":[{"gid":"7001","title":"Week 1","status_type":"on_track",{{text}},"created_at":"2025-03-01T09:00:00.000Z"},{"gid":"7002","title":"Week 2","status_type":"on_track","text":{{Json($"Next steps\n{plain}")}},"html_text":{{Json($"<strong>Next steps</strong>\n{html}")}},"created_at":"2025-03-02T09:00:00.000Z"}]}""";
        Fill((plain, html), "\"num_subtasks\":1");
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""{"data":[{"gid":"4001","type":"comment","created_at":"2025-03-01T09:00:00.000Z",{{text}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}""";
        Crawl.Asana.Changed["tasks/2001/subtasks"] = """
            {"data":[{"gid":"2020","name":"Sign off","resource_subtype":"approval","approval_status":"approved","completed":true,"completed_at":"2025-03-01T10:00:00.000Z","assignee":{"gid":"601","name":"Nour Aziz"},"num_subtasks":0}]}
            """;
        Crawl.Asana.Changed["tasks/2020/stories"] = $$"""{"data":[{"gid":"4002","type":"comment","created_at":"2025-03-01T09:00:00.000Z",{{text}},"created_by":{"gid":"601","name":"Nour Aziz"} }]}""";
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

    [Theory]
    [InlineData(ProjectKind.Delivery, "2027-01-31")]
    [InlineData(ProjectKind.Backlog, null)]
    public async Task A_projects_description_arrives_with_its_formatting_people_and_projects(ProjectKind kind, string? due)
    {
        Fill(("None", null));
        string html = $"<body><h1>Aim</h1>{ASKS_LINA.Html} and {Mention(NOUR_ADDRESS, ("601", "Nour Aziz"))}. {LINKS_OLD_SITE.Html}</body>";
        Crawl.Describe("1001", $$"""{"notes":"Plain","html_notes":{{Json(html)}},"due_on":{{Json(due)}}}""");
        Crawl.Describe("1002", """{"notes":"Only *plain*"}""");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Dictionary<string, Project> projects = await db.Projects.ToDictionaryAsync(project => project.AsanaGid!, Ct);
        string expected = $"# Aim\n\nAsk [](hasana:person/{Lead.Id}), please and [](hasana:person/{await PersonIdAsync("Nour Aziz")}). See [](hasana:project/{projects["1002"].Id}).";
        Assert.Equal((kind, expected), (projects["1001"].Kind, projects["1001"].Description));
        Assert.Equal(@"Only \*plain\*", projects["1002"].Description);
        Assert.DoesNotContain(await Crawl.LossesAsync(), loss => loss.Kind == ImportReportKind.ProjectDescriptionShortened);
    }

    [Fact]
    public async Task A_projects_description_too_long_for_Hasana_is_cut_and_listed()
    {
        string filler = new('x', TaskItem.MAX_DESCRIPTION_LENGTH - 10);
        Fill(("None", null));
        Crawl.Describe("1001", $$"""{"html_notes":{{Json(TooLong(filler).Html)}}}""");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(filler, await db.Projects.Where(project => project.AsanaGid == "1001").Select(project => project.Description).SingleAsync(Ct));
        Assert.Equal("Spring release", Assert.Single(await Crawl.LossesAsync(), loss => loss.Kind == ImportReportKind.ProjectDescriptionShortened).SourceName);
    }

    [Fact]
    public async Task Editing_an_imported_comment_tells_nobody_of_the_people_it_already_mentioned()
    {
        Crawl.Fill("1001", """[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0}]""");
        string text = $"Ask {NOUR_ADDRESS}";
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""
            {"data":[{"gid":"4001","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":{{Json(text)}},"html_text":{{Json($"<body>Ask {Mention(NOUR_ADDRESS, ("601", "Nour Aziz"))}</body>")}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}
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

    [Theory]
    [InlineData("https://app.asana.com/1/100/project/1002/list?focus=true", "project")]
    [InlineData("https://app.asana.com/1/100/project/1002/task/2002?focus=true", "task")]
    public async Task A_link_with_a_query_right_before_a_mentioned_person_keeps_the_person_and_the_marks_between(string address, string kind)
    {
        string lina = Mention(LINA_ADDRESS, ("600", "Lina Haddad"));
        (string plain, string html) = ($"See {address},{LINA_ADDRESS} or {address}{LINA_ADDRESS}", $"<body>See {address},{lina} or {address}{lina}</body>");
        FillLinked();
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""
            {"data":[{"gid":"4001","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":{{Json(plain)}},"html_text":{{Json(html)}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}
            """;

        await LoadAsync();

        string link = await LinkedAsync(kind);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Comment comment = await db.Comments.Include(row => row.Mentions).SingleAsync(Ct);
        Assert.Equal($"See {link},[](hasana:person/{Lead.Id}) or {link}[](hasana:person/{Lead.Id})", comment.Body);
        Assert.Contains(comment.Mentions, mention => mention.Kind == MentionKind.Person && mention.TargetId == Lead.Id);
    }

    [Theory]
    [InlineData("https://app.asana.com/1/100/project/1002/list?focus=true", "project")]
    [InlineData("https://app.asana.com/1/100/project/1002/task/2002?focus=true", "task")]
    public async Task A_link_with_a_query_at_the_end_of_an_approvals_name_leaves_the_name_bold(string address, string kind)
    {
        FillLinked("\"num_subtasks\":1");
        Crawl.Asana.Changed["tasks/2001/subtasks"] = $$"""
            {"data":[{"gid":"2020","name":{{Json($"Sign off {address}")}},"resource_subtype":"approval","approval_status":"pending","completed":false,"assignee":{"gid":"601","name":"Nour Aziz"},"num_subtasks":0}]}
            """;
        Crawl.Asana.Changed["tasks/2020/stories"] = """{"data":[{"gid":"4002","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":"Soon","created_by":{"gid":"601","name":"Nour Aziz"} }]}""";

        await LoadAsync();

        string link = await LinkedAsync(kind);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal($"**Sign off {link}**\n\nSoon", await db.Comments.Where(comment => comment.Body.EndsWith("Soon")).Select(comment => comment.Body).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_link_with_a_query_at_the_end_of_a_bold_heading_of_a_status_update_leaves_the_heading_bold()
    {
        const string heading = "Moved to https://app.asana.com/1/100/project/1002/list?focus=true";
        Fill(("None", null));
        Crawl.Asana.Changed["status_updates/1001"] = $$"""{"data":[{"gid":"7001","title":"Week 1","status_type":"on_track","text":{{Json($"{heading}\nAll of it")}},"html_text":{{Json($"<body><strong>{heading}</strong>\nAll of it</body>")}},"created_at":"2025-03-01T09:00:00.000Z"}]}""";

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal($"**Moved to [](hasana:project/{await ProjectIdAsync("1002")})**\n\nAll of it", await db.StatusUpdates.Select(update => update.CurrentProgress).SingleAsync(Ct));
    }

    [Theory]
    [InlineData("https://app.asana.com/1/100/project/1002/list?focus=true", "project")]
    [InlineData("https://app.asana.com/1/100/project/1002/task/2002?focus=true", "task")]
    public async Task The_punctuation_after_a_link_with_a_query_stays_in_the_text(string address, string kind)
    {
        FillLinked("\"num_subtasks\":0", $"See {address}, {address}. {address}\u060C {address}\u061B {address}\u061F");

        await LoadAsync();

        string link = await LinkedAsync(kind);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal($"See {link}, {link}. {link}\u060C {link}\u061B {link}\u061F", await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.Description).SingleAsync(Ct));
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
    public async Task A_description_and_a_comment_with_links_to_a_task_and_a_project_get_both_as_Mentions()
    {
        const string both = "Move https://app.asana.com/0/1002/2002 out of https://app.asana.com/0/1002/list";
        FillLinked(notes: both);
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""{"data":[{"gid":"4001","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":{{Json(both)}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}""";

        await LoadAsync();

        string arrived = $"Move {await LinkedAsync("task")} out of {await LinkedAsync("project")}";
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(arrived, await db.Tasks.Where(task => task.AsanaGid == "2001").Select(task => task.Description).SingleAsync(Ct));
        Comment comment = await db.Comments.Include(row => row.Mentions).SingleAsync(Ct);
        Assert.Equal(arrived, comment.Body);
        Assert.Equal([MentionKind.Task, MentionKind.Project], comment.Mentions.Select(mention => mention.Kind).Order());
    }

    [Fact]
    public async Task Status_updates_and_goals_edited_as_the_load_writes_their_links_stay_as_edited()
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
            await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE id = {project} FOR NO KEY UPDATE; UPDATE status_updates SET current_progress = {edited}, is_edited = TRUE WHERE project_id = {project}", Ct);
            await rival.Database.ExecuteSqlAsync($"UPDATE goals SET description = {edited}, description_version = description_version + 1 WHERE id = {goal}", Ct);
            linking = Crawl.RunSliceAsync(load);
            await Task.WhenAny(linking, Workspace.WaitForBlockedAsync(1));
            await editing.CommitAsync(Ct);
        }

        await linking;

        Assert.Equal(edited, await rival.StatusUpdates.Select(row => row.CurrentProgress).SingleAsync(Ct));
        Assert.Equal(edited, await rival.Goals.Select(row => row.Description).SingleAsync(Ct));
        Assert.Equal(ImportLoadState.Finished, await rival.ImportLoads.Select(row => row.State).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_text_cut_to_its_longest_never_ends_in_half_a_Mention_or_half_an_Asana_address()
    {
        string mention = Mention(LINA_ADDRESS, ("600", "Lina Haddad"));
        string filler = new('x', Comment.MAX_BODY_LENGTH - 10);
        Crawl.Fill("1001", """[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0}]""");
        Crawl.Asana.Changed["tasks/2001/stories"] = $$"""
            {"data":[{"gid":"4001","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":{{Json($"{filler} {LINA_ADDRESS}")}},"html_text":{{Json($"<body>{filler} {mention}</body>")}},"created_by":{"gid":"600","name":"Lina Haddad"} },
            {"gid":"4002","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":{{Json($"{filler[..^20]} https://app.asana.com/0/1002/2999")}},"created_by":{"gid":"600","name":"Lina Haddad"} }]}
            """;

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([filler, filler[..^20]], await db.Comments.OrderBy(comment => comment.Id).Select(comment => comment.Body).ToListAsync(Ct));
    }

    [Fact]
    public async Task Descriptions_verdicts_goals_and_status_updates_cut_to_their_longest_never_end_in_half_a_Mention()
    {
        string filler = new('x', TaskItem.MAX_DESCRIPTION_LENGTH - 10);
        string verdictFiller = new('x', ReviewVerdict.MAX_COMMENT_LENGTH - 10);
        const string fields = "Region: North";
        string goalFiller = filler[..^(fields.Length + 2)];
        Fill(TooLong(filler), "\"num_subtasks\":1");
        Crawl.Asana.Changed["tasks/2001/subtasks"] = """
            {"data":[{"gid":"2020","name":"Sign off","resource_subtype":"approval","approval_status":"approved","completed":true,"completed_at":"2025-03-01T10:00:00.000Z","assignee":{"gid":"601","name":"Nour Aziz"},"num_subtasks":0}]}
            """;
        Crawl.Asana.Changed["tasks/2020/stories"] = $$"""{"data":[{"gid":"4002","type":"comment","created_at":"2025-03-01T09:00:00.000Z",{{TextOf(TooLong(verdictFiller))}},"created_by":{"gid":"601","name":"Nour Aziz"} }]}""";
        Crawl.Asana.Changed["status_updates/1001"] = $$"""
            {"data":[{"gid":"7001","title":"Week 1","status_type":"on_track",{{TextOf(TooLong(filler))}},"created_at":"2025-03-01T09:00:00.000Z"},
            {"gid":"7002","title":"Week 2","status_type":"on_track",{{TextOf(TooLong(filler, "Next steps\n"))}},"created_at":"2025-03-02T09:00:00.000Z"}]}
            """;
        Crawl.OfferGoals(("6001", "Grow", "Art", []));
        (string goalPlain, string goalHtml) = TooLong(goalFiller);
        Crawl.DescribeGoal("6001", $$"""{"notes":{{Json(goalPlain)}},"html_notes":{{Json(goalHtml)}},"custom_fields":[{"gid":"9001","name":"Region","display_value":"North"}]}""");

        await LoadAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(filler, await DescriptionAsync());
        Assert.Equal(verdictFiller, await db.ReviewVerdicts.Select(verdict => verdict.Comment).SingleAsync(Ct));
        Assert.Equal($"{goalFiller}\n\n{fields}", await db.Goals.Select(goal => goal.Description).SingleAsync(Ct));
        Assert.Equal([(filler, string.Empty), (string.Empty, filler)],
            (await db.StatusUpdates.OrderBy(update => update.PostedAt).ToListAsync(Ct)).Select(update => (update.CurrentProgress, update.NextSteps)));
    }

    private static string Mention(string address, (string Gid, string Name) user) =>
        $"<a href=\"{address}\" data-asana-gid=\"{user.Gid}\" data-asana-accessible=\"true\" data-asana-type=\"user\" data-asana-dynamic=\"true\">@{user.Name}</a>";

    private static string Json(string? text) => JsonSerializer.Serialize(text);

    /// <summary>A text, plain and rich, that starts with <paramref name="start" /> and mentions Lina right after <paramref name="filler" />.</summary>
    private static (string Plain, string Html) TooLong(string filler, string start = "") =>
        ($"{start}{filler} {LINA_ADDRESS}", $"<body>{start}{filler} {Mention(LINA_ADDRESS, ("600", "Lina Haddad"))}</body>");

    /// <summary>The JSON members that hold <paramref name="text" />.</summary>
    private static string TextOf((string Plain, string Html) text) => $"\"text\":{Json(text.Plain)},\"html_text\":{Json(text.Html)}";

    /// <summary>Has Spring release hold a task with the JSON member <paramref name="more" /> and the notes given, and Old site another.</summary>
    private void FillLinked(string more = "\"num_subtasks\":0", string? notes = null)
    {
        Fill((notes ?? string.Empty, null), more);
        Crawl.Fill("1002", """[{"gid":"2002","name":"Archive it","completed":false,"num_subtasks":0}]""");
    }

    /// <summary>The Mention of Old site, or of its task when <paramref name="kind" /> is task.</summary>
    private async Task<string> LinkedAsync(string kind)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long id = kind == "project" ? await ProjectIdAsync("1002") : await db.Tasks.Where(task => task.AsanaGid == "2002").Select(task => task.Id).SingleAsync(Ct);
        return $"[](hasana:{kind}/{id})";
    }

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

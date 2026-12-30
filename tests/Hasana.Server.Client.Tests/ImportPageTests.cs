using Bunit;
using Hasana.Application.Import;
using Hasana.Application.Projects;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Domain.Import;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ImportPageTests : LocalisedContextBase
{
    private static readonly AsanaImportView READY = new(
        new SavedAsanaToken("dddd", "Sara Nasser", new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)),
        new AsanaWorkspace("100", "Alnoor"),
        [
            new AsanaProjectView(1, "Spring release", false, true, false, 12, 0),
            new AsanaProjectView(2, "Old site", true, false, false, 0, 0),
        ],
        new CrawlView(CrawlState.Finished, 12, 0, null, null, null, null, true));

    private static readonly AsanaProjectView CRAWLED = new AsanaProjectView(1, "Spring release", false, true, false, 12, 0) { IsCrawled = true, HasTeam = true };

    private static readonly ImportLoadView LOAD = new(ImportLoadKind.Trial, ImportLoadState.Finished, 2, 1, new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero), null, new ImportAdded(1, 5, 2, 1, 0, 0))
    {
        IsKept = true,
    };

    private static readonly DateTimeOffset CLOSED = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static readonly AsanaImportView RUNNING = READY with { Crawl = new CrawlView(CrawlState.Running, 12, 30, 4, null, null, null, true) };

    [Theory]
    [InlineData("en", "The token ending dddd", "Crawl again")]
    [InlineData("ar", "المنتهي بـ", "الجلب مرة أخرى")]
    public void An_admin_sees_the_saved_token_the_projects_and_their_downloads(string code, string saved, string again)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY);

        Assert.Contains(saved, Plain(page.Find("#asana-token-saved").TextContent));
        Assert.Equal(again, page.Find("#start-crawl").TextContent.Trim());
        Assert.Equal("raw-crawl/1", page.Find("#download-1").GetAttribute("href"));
        Assert.Empty(page.FindAll("#download-2"));
        Assert.True(page.Find("#include-1").HasAttribute("checked"));
        Assert.False(page.Find("#include-2").HasAttribute("checked"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_finished_crawl_fills_the_whole_bar_and_the_token_ending_reads_left_to_right(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Crawl = READY.Crawl with { FetchedItems = 17, WaitingItems = 0 } });

        Assert.Equal(("17", "17"), (page.Find("#crawl-progress").GetAttribute("value"), page.Find("#crawl-progress").GetAttribute("max")));
        Assert.Equal("dddd", page.Find("#asana-token-saved bdi[dir=ltr]").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_running_crawl_shows_progress_and_the_estimate_and_offers_only_to_stop(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, RUNNING);

        Assert.Equal(("12", "42"), (page.Find("#crawl-progress").GetAttribute("value"), page.Find("#crawl-progress").GetAttribute("max")));
        Assert.Contains("4", page.Find("#crawl-estimate").TextContent);
        Assert.Empty(page.FindAll("#start-crawl, #delete-1, #delete-raw-crawl"));
        page.Find("#stop-crawl").Click();
        Assert.Single(Server.CallsTo<IAsanaImportService>(service => service.StopCrawlAsync(default)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_pastes_a_token_unticks_a_project_and_deletes_data(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY);

        page.Find("#asana-token-input").Change("1/2:pasted");
        page.Find("#asana-token-form").Submit();
        page.Find("#include-1").Change(false);
        page.Find("#delete-1-confirm").Click();

        Assert.Equal("1/2:pasted", Assert.Single(Server.Sent<IAsanaImportService, AsanaTokenForm>(service => service.SaveTokenAsync(default!, default))).Token);
        AsanaProjectChoice choice = Assert.Single(Server.Sent<IAsanaImportService, AsanaProjectChoice>(service => service.IncludeProjectAsync(default!, default)));
        Assert.Equal((1L, false), (choice.ProjectId, choice.IsIncluded));
        Assert.Equal(1L, Assert.Single(Server.Sent<IAsanaImportService, RawCrawlDeletion>(service => service.DeleteRawCrawlAsync(default!, default))).ProjectId);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void What_Asana_did_not_share_is_shown_and_shared_data_gives_every_project_a_download(string code)
    {
        AsanaImportView partly = READY with
        {
            Projects = [new AsanaProjectView(3, "Hidden plans", false, true, true, 0, 0)],
            Crawl = READY.Crawl with { RefusedItems = 7, HasSharedData = true },
        };

        IRenderedComponent<ImportPage> page = Show(code, partly);

        Assert.Equal("7", page.Find("#crawl-refused bdi[dir=ltr]:last-of-type").TextContent);
        Assert.Equal("Asana", page.Find("#crawl-refused bdi").TextContent);
        Assert.Equal("Asana", page.Find("#crawl-unavailable span > bdi[dir=ltr]").TextContent);
        Assert.Equal(code == "ar" ? "عناصر لم يشاركها Asana أو لم ينزّلها Hasana: 7" : "Items Asana did not share or Hasana did not download: 7", Plain(page.Find("#crawl-refused").TextContent));
        Assert.StartsWith(code == "ar" ? "مشاريع لم يشاركها Asana:" : "Projects Asana did not share:", Plain(page.Find("#crawl-unavailable").TextContent).Trim());
        Assert.Contains("Hidden plans", page.Find("#crawl-unavailable").TextContent);
        Assert.NotNull(page.Find("#download-3"));
        Assert.Empty(page.FindAll("#delete-3"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Asana did not share the list of goals. An import uses the goals an earlier crawl read, or brings none.")]
    [InlineData("ar", "لم تشارك Asana قائمة الأهداف. يستخدم الاستيراد الأهداف التي قرأها جلب سابق، وإلا فلا يجلب أي هدف.")]
    public void A_refused_list_of_goals_is_named_beside_the_count(string code, string said)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Crawl = READY.Crawl with { RefusedItems = 1, RefusedLists = [RawItemKind.Goals] } });

        Assert.Equal(said, page.Find("#crawl-refused-goals").TextContent);
        Assert.Empty(page.FindAll("#crawl-refused-portfolios"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Asana did not share the list of portfolios shared with the token's owner. An import may miss some of them.", "Asana did not share the list of portfolios the token's owner starred. An import may miss some of them.")]
    [InlineData("ar", "لم تشارك Asana قائمة المحافظ المشتركة مع صاحب الرمز. قد يغيب بعضها عن الاستيراد.", "لم تشارك Asana قائمة المحافظ التي ميّزها صاحب الرمز بنجمة. قد يغيب بعضها عن الاستيراد.")]
    public void Refused_lists_of_shared_and_starred_portfolios_are_named_beside_the_count(string code, string shared, string starred)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Crawl = READY.Crawl with { RefusedItems = 2, RefusedLists = [RawItemKind.SharedPortfolios, RawItemKind.StarredPortfolios] } });

        Assert.Equal(shared, page.Find("#crawl-refused-sharedportfolios").TextContent);
        Assert.Equal(starred, page.Find("#crawl-refused-starredportfolios").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_crawl_shows_while_Asana_has_not_yet_listed_its_workspaces(string code)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), RUNNING);
        Server.Hold<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default));

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.WaitForAssertion(() => Assert.NotNull(page.Find("#stop-crawl")));
        Assert.NotNull(page.Find("#crawl-progress"));
    }

    [Theory]
    [InlineData("en", Refusal.AsanaTokenRefused, "Asana refused the token.")]
    [InlineData("ar", Refusal.AsanaTokenRefused, "رفضت Asana الرمز.")]
    [InlineData("en", Refusal.AsanaUnreachable, "Asana could not be reached. Try again shortly.")]
    [InlineData("ar", Refusal.AsanaUnreachable, "تعذّر الوصول إلى Asana. حاول بعد قليل.")]
    public void A_workspace_list_Asana_refuses_is_said_calmly_and_the_crawl_still_shows(string code, Refusal refusal, string said)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), READY);
        Server.Refuse<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), refusal);

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.WaitForAssertion(() => Assert.Equal(said, page.Find("#asana-workspaces [role=alert]").TextContent.Trim()));
        Assert.NotNull(page.Find("#crawl-state"));
        Assert.NotNull(page.Find("#download-1"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_workspace_list_that_faults_is_said_calmly_and_the_crawl_still_shows(string code)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), READY);
        Server.Fault<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), new RemoteServiceException("The server failed.", 500));

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("#asana-workspaces [role=alert]").TextContent));
        Assert.NotNull(page.Find("#crawl-state"));
    }

    [Theory]
    [InlineData("en", "The token cannot see that Asana workspace.")]
    [InlineData("ar", "لا يرى الرمز مساحة عمل Asana هذه.")]
    public void A_picked_workspace_the_token_no_longer_sees_is_said_calmly(string code, string said)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), READY);
        Server.Answer<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), [new AsanaWorkspace("200", "Lina personal")]);

        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));

        page.WaitForAssertion(() => Assert.Equal(said, page.Find("#asana-workspaces [role=alert]").TextContent.Trim()));
        Assert.NotNull(page.Find("#crawl-state"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_workspace_list_that_failed_is_read_again_on_the_next_live_update(string code)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), READY);
        Server.Fault<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), new HttpRequestException("down"));
        IRenderedComponent<ImportPage> page = Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("#asana-workspaces [role=alert]").TextContent));

        Server.Answer<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), [new AsanaWorkspace("100", "Alnoor")]);
        await page.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(LiveItem.Import));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#asana-workspaces [role=alert]")));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_picked_crawled_project_starts_a_trial_and_a_project_with_no_team_is_marked(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED, CRAWLED with { Id = 3, Name = "Loose", HasTeam = false }] });
        Server.Answer<IImportLoadService>(service => service.StartAsync(default!, default));

        Assert.True(page.Find("#start-trial").HasAttribute("disabled"));
        page.Find("#import-pick-1").Change(true);
        page.Find("#start-trial").Click();

        System.Text.Json.JsonElement form = Assert.Single(Server.CallsTo<IImportLoadService>(service => service.StartAsync(default!, default))).Arguments[0];
        Assert.Equal([1L], form.GetProperty("projectIds").EnumerateArray().Select(id => id.GetInt64()));
        Assert.Single(page.FindAll(".badge-warning"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Some portfolios have no team yet. Choose a team for each first.", "These portfolios have no team yet:")]
    [InlineData("ar", "بعض المحافظ بلا فريق بعد. اختر فريقًا لكل منها أولًا.", "هذه المحافظ بلا فريق بعد:")]
    public void An_import_refused_for_portfolios_with_no_team_names_them(string code, string refusal, string intro)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED] });
        Server.Refuse<IImportLoadService>(service => service.StartAsync(default!, default), Refusal.ImportPortfoliosHaveNoTeam);
        Server.Answer<IImportLoadService, IReadOnlyList<string>>(service => service.GetPortfoliosWithoutTeamAsync(default!, default), ["Launches", "Tied"]);

        page.Find("#import-pick-1").Change(true);
        page.Find("#start-trial").Click();

        page.WaitForAssertion(() => Assert.Equal([intro, "Launches", "Tied"], page.FindAll("#import-portfolios-no-team > span").Select(part => part.TextContent.Trim())));
        Assert.Equal(refusal, page.Find("#asana-import [role=alert]").TextContent.Trim());
        System.Text.Json.JsonElement asked = Assert.Single(Server.CallsTo<IImportLoadService>(service => service.GetPortfoliosWithoutTeamAsync(default!, default))).Arguments[0];
        Assert.Equal((nameof(ImportLoadKind.Trial), 1L), (asked.GetProperty("kind").GetString(), asked.GetProperty("projectIds")[0].GetInt64()));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Some goals to import have no team yet. Choose a team for the goals of each Asana team first.", "The goals of these Asana teams have no team yet:")]
    [InlineData("ar", "بعض الأهداف المطلوب استيرادها بلا فريق بعد. اختر أولًا فريقًا لأهداف كل فريق في Asana.", "أهداف هذه الفرق في Asana بلا فريق بعد:")]
    public void An_import_refused_for_goals_with_no_team_names_their_Asana_teams(string code, string refusal, string intro)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED] });
        Server.Refuse<IImportLoadService>(service => service.StartAsync(default!, default), Refusal.ImportGoalTeamsHaveNoTeam);
        Server.Answer<IImportLoadService, IReadOnlyList<string>>(service => service.GetGoalTeamsWithoutTeamAsync(default!, default), ["Billing", "Recruiting"]);

        page.Find("#start-bulk-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal([intro, "Billing", "Recruiting"], page.FindAll("#import-goal-teams-no-team > span").Select(part => part.TextContent.Trim())));
        Assert.Equal(refusal, page.Find("#asana-import [role=alert]").TextContent.Trim());
        Assert.Empty(page.FindAll("#import-portfolios-no-team"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_refusal_stands_alone_when_the_portfolios_with_no_team_cannot_be_read(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED] });
        Server.Refuse<IImportLoadService>(service => service.StartAsync(default!, default), Refusal.ImportPortfoliosHaveNoTeam);
        Server.Refuse<IImportLoadService, IReadOnlyList<string>>(service => service.GetPortfoliosWithoutTeamAsync(default!, default), Refusal.NotWorkspaceAdmin);

        page.Find("#start-bulk-confirm").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("#asana-import [role=alert]").TextContent));
        Assert.Empty(page.FindAll("#import-portfolios-no-team"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_refusal_shows_while_the_portfolios_with_no_team_are_read_and_a_read_that_never_answers_is_given_up(string code)
    {
        FakeTimeProvider clock = new(LOAD.StartedAt);
        Services.AddSingleton<TimeProvider>(clock);
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED] });
        Server.Refuse<IImportLoadService>(service => service.StartAsync(default!, default), Refusal.ImportPortfoliosHaveNoTeam);
        TaskCompletionSource<IReadOnlyList<string>> held = Server.Hold<IImportLoadService, IReadOnlyList<string>>(service => service.GetPortfoliosWithoutTeamAsync(default!, default));

        page.Find("#start-bulk-confirm").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.Find("#asana-import [role=alert]").TextContent));
        clock.Advance(AsanaImportLoad.NAMES_LIMIT);
        held.SetResult(["Launches"]);

        page.WaitForAssertion(() => Assert.False(page.Find("#start-bulk").HasAttribute("disabled")));
        Assert.Empty(page.FindAll("#import-portfolios-no-team"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_running_load_shows_its_progress_and_offers_only_to_stop(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = LOAD with { State = ImportLoadState.Running } });

        Assert.Equal(("1", "2"), (page.Find("#import-progress").GetAttribute("value"), page.Find("#import-progress").GetAttribute("max")));
        Assert.Empty(page.FindAll("#start-trial, #start-bulk, #remove-trial"));
        Assert.NotNull(page.Find("#stop-import"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", new[] { 1, 1, 1, 3, 1, 1 }, "Added: 1 project, 1 portfolio, 1 goal, 3 tasks, 1 comment, 1 attachment", "1 of 2 projects imported")]
    [InlineData("en", new[] { 0, 0, 0, 2, 5, 0 }, "Added: 0 projects, 0 portfolios, 0 goals, 2 tasks, 5 comments, 0 attachments", "1 of 2 projects imported")]
    [InlineData("ar", new[] { 1, 2, 2, 3, 2, 11 }, "المضاف: مشروع واحد، ومحفظتان، وهدفان، و3 مهام، وتعليقان، و11 مرفقًا", "استُورد 1 من مشروعين")]
    [InlineData("ar", new[] { 2, 3, 12, 1, 4, 100 }, "المضاف: مشروعان، و3 محافظ، و12 هدفًا، ومهمة واحدة، و4 تعليقات، و100 مرفق", "استُورد 1 من مشروعين")]
    public void The_counts_of_a_load_agree_in_number_with_what_they_count(string code, int[] counts, string added, string progress)
    {
        ImportLoadView load = LOAD with { State = ImportLoadState.Running, Added = new ImportAdded(counts[0], counts[3], counts[4], counts[5], counts[1], counts[2]) };

        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = load });

        Assert.Equal(added, Plain(page.Find("#import-added").TextContent).Trim());
        Assert.Equal(progress, Plain(page.Find("#import-count").TextContent).Trim());
    }

    [Theory]
    [InlineData("en", 5, "2 of 5 portfolios imported")]
    [InlineData("en", 2, "2 of 2 portfolios imported")]
    [InlineData("ar", 5, "استُورد 2 من 5 محافظ")]
    [InlineData("ar", 12, "استُورد 2 من 12 محفظة")]
    public void The_progress_of_a_load_counts_its_portfolios_after_its_projects(string code, int portfolios, string progress)
    {
        ImportLoadView load = LOAD with { State = ImportLoadState.Running, DoneProjects = 2, Portfolios = new ImportLoadTally(portfolios, 2) };

        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = load });

        Assert.Equal(progress, Plain(page.Find("#import-portfolio-count").TextContent).Trim());
        Assert.Equal(("4", $"{portfolios + 2}"), (page.Find("#import-progress").GetAttribute("value"), page.Find("#import-progress").GetAttribute("max")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", 5, "2 of 5 goals imported")]
    [InlineData("ar", 5, "استُورد 2 من 5 أهداف")]
    [InlineData("ar", 12, "استُورد 2 من 12 هدفًا")]
    public void The_progress_of_a_load_counts_its_goals_after_its_portfolios(string code, int goals, string progress)
    {
        ImportLoadView load = LOAD with { State = ImportLoadState.Running, DoneProjects = 2, Portfolios = new ImportLoadTally(1, 1), Goals = new ImportLoadTally(goals, 2) };

        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = load });

        Assert.Equal(progress, Plain(page.Find("#import-goal-count").TextContent).Trim());
        Assert.Equal(("5", $"{goals + 3}"), (page.Find("#import-progress").GetAttribute("value"), page.Find("#import-progress").GetAttribute("max")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_finished_trial_offers_to_be_removed_and_nothing_else(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = LOAD });

        Assert.NotNull(page.Find("#remove-trial"));
        Assert.Empty(page.FindAll("#start-trial, #start-bulk, #stop-import"));
        Assert.NotEmpty(page.Find("#import-added").TextContent);
    }

    [Theory]
    [InlineData("en", "These tasks still hold Asana links to other tasks:", "links to", "This list shows at most 20")]
    [InlineData("ar", "وما زالت هذه المهام تحمل روابط Asana إلى مهام أخرى:", "تشير إلى", "أكثر من 20")]
    public void A_trial_whose_link_step_failed_keeps_its_tasks_lists_the_links_it_could_not_make_and_offers_to_be_removed(string code, string lead, string linksTo, string more)
    {
        UnmadeImportLinks unmade = new([new UnmadeImportLink(new ImportedTaskView(7, 3, "Build the hero"), new ImportedTaskView(8, 4, "Write copy"))], true);
        ImportLoadView load = LOAD with { State = ImportLoadState.Failed, EndedAt = LOAD.StartedAt, UnmadeLinks = unmade };

        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = load });

        Assert.Equal(lead, Plain(page.Find("#import-unmade-lead").TextContent).Trim());
        Assert.Equal(["Build the hero", linksTo, "Write copy"], page.FindAll("#import-unmade-links li span > *").Select(part => Plain(part.TextContent).Trim()));
        Assert.Equal([ProjectLink.TaskPathOf(3, 7), ProjectLink.TaskPathOf(4, 8)], page.FindAll("#import-unmade-links a").Select(link => link.GetAttribute("href")));
        Assert.Contains(more, Plain(page.Find("#import-unmade-more").TextContent));
        Assert.NotNull(page.Find("#import-added"));
        Assert.NotNull(page.Find("#remove-trial"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "What the import added was kept, but some of its links to Asana tasks and projects could not be written as mentions.", false)]
    [InlineData("en", "What the import added was kept, but some of its links to Asana tasks and projects could not be written as mentions.", true)]
    [InlineData("ar", "بقي ما أضافه الاستيراد، لكن تعذّرت كتابة بعض روابطه إلى مهام Asana ومشاريعها إشاراتٍ.", false)]
    [InlineData("ar", "بقي ما أضافه الاستيراد، لكن تعذّرت كتابة بعض روابطه إلى مهام Asana ومشاريعها إشاراتٍ.", true)]
    public void A_load_whose_link_step_failed_with_no_link_to_show_says_so_without_a_list(string code, string failed, bool hasMore)
    {
        ImportLoadView load = LOAD with { State = ImportLoadState.Failed, EndedAt = LOAD.StartedAt, UnmadeLinks = new UnmadeImportLinks([], hasMore) };

        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = load });

        Assert.Equal(failed, Plain(page.Find("#import-links-failed").TextContent).Trim());
        Assert.Empty(page.FindAll("#import-unmade-lead, #import-unmade-links, #import-unmade-more"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_load_that_failed_and_removed_what_it_added_lists_no_links_and_no_counts(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], Load = LOAD with { State = ImportLoadState.Failed, IsKept = false } });

        Assert.Empty(page.FindAll("#import-links-failed, #import-unmade-links, #import-unmade-more, #import-added, #remove-trial"));
        Assert.NotNull(page.Find("#start-trial"));
    }

    [Theory]
    [InlineData("en", "It brings in 3 projects.", "2 projects are not signed off or were sent back.", "Every project is signed off.")]
    [InlineData("ar", "يجلب 3 مشاريع.", "مشروعان لم يُوافَق عليهما بعد أو أُعيدا.", "كل المشاريع موافق عليها.")]
    public async Task The_bulk_import_asks_first_with_the_counts_as_they_are_when_the_dialog_opens(string code, string count, string unsigned, string signed)
    {
        AsanaProjectView signedOff = CRAWLED with { SignOff = MappingSignOff.SignedOff };
        AsanaImportView all = READY with { Projects = [signedOff, signedOff with { Id = 3 }, signedOff with { Id = 4 }, signedOff with { Id = 5, IsIncluded = false }] };
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [signedOff, signedOff with { Id = 3, SignOff = MappingSignOff.Awaiting }, signedOff with { Id = 4, SignOff = MappingSignOff.SentBack }] });
        Server.Answer<IImportLoadService>(service => service.StartAsync(default!, default));

        page.Find("#start-bulk").Click();
        Assert.Empty(Server.CallsTo<IImportLoadService>(service => service.StartAsync(default!, default)));
        Assert.Equal((count, unsigned), (page.Find("#bulk-count").TextContent, page.Find("#bulk-unsigned").TextContent));
        AssertFitsAPhone(page);

        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), all);
        await page.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(LiveItem.ImportMapping));
        Assert.Equal(unsigned, page.Find("#bulk-unsigned").TextContent);
        page.Find("#start-bulk").Click();
        page.WaitForAssertion(() => Assert.Equal((count, signed), (page.Find("#bulk-count").TextContent, page.Find("#bulk-signed").TextContent)));

        page.Find("#start-bulk-confirm").Click();
        Assert.Single(Server.CallsTo<IImportLoadService>(service => service.StartAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Asana did not share its tasks")]
    [InlineData("ar", "لم تشارك Asana مهامه")]
    public void A_project_whose_tasks_Asana_refused_is_marked_on_its_row(string code, string words)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED with { HasRefusedTasks = true }, CRAWLED with { Id = 3 }, CRAWLED with { Id = 4, IsUnavailable = true, HasRefusedTasks = true }] });

        Assert.Equal(words, page.Find("#tasks-refused-1").TextContent);
        Assert.Single(page.FindAll("[id^=tasks-refused-]"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_bulk_import_is_off_while_the_workspace_has_tasks(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED], HasTasks = true });

        Assert.True(page.Find("#start-bulk").HasAttribute("disabled"));
        Assert.NotNull(page.Find("#import-has-tasks"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void After_the_bulk_import_a_crawled_project_not_yet_in_Hasana_is_imported_on_its_own(string code)
    {
        AsanaProjectView later = CRAWLED with { Id = 3, Name = "Old site" };
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED with { IsImported = true }, later], HasBulkImport = true, Load = LOAD with { Kind = ImportLoadKind.Bulk } });
        Server.Answer<IImportLoadService>(service => service.StartAsync(default!, default));

        Assert.Empty(page.FindAll("#start-trial, #start-bulk, #import-1, #later-1"));
        page.Find("#import-3").Click();

        System.Text.Json.JsonElement form = Assert.Single(Server.CallsTo<IImportLoadService>(service => service.StartAsync(default!, default))).Arguments[0];
        Assert.Equal([3L], form.GetProperty("projectIds").EnumerateArray().Select(id => id.GetInt64()));
        Assert.Equal(nameof(ImportLoadKind.Project), form.GetProperty("kind").GetString());
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_later_import_shows_it_has_nothing_to_import_only_when_every_crawled_project_is_in_Hasana(string code)
    {
        IRenderedComponent<ImportPage> everything = Show(code, READY with { Projects = [CRAWLED with { IsImported = true }], HasBulkImport = true, Load = LOAD with { Kind = ImportLoadKind.Bulk } });
        Assert.Empty(everything.FindAll("#asana-import li, #asana-import button[id^=import-]"));
        Assert.Contains(code == "ar" ? "كل مشروع جُلب موجود في Hasana" : "Every crawled project is in Hasana", everything.Find("#asana-import").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_later_import_of_a_project_with_no_team_is_marked_and_cannot_start(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED with { HasTeam = false }], HasBulkImport = true, Load = LOAD with { Kind = ImportLoadKind.Bulk } });

        Assert.True(page.Find("#import-1").HasAttribute("disabled"));
        Assert.Single(page.FindAll("#later-1 .badge-warning"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_closes_the_import_after_confirming_when_nothing_runs_and_no_trial_remains(string code)
    {
        IRenderedComponent<ImportPage> page = Show(code, READY with { Projects = [CRAWLED] });
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.CloseImportAsync(default), READY with { ClosedAt = CLOSED });

        page.Find("#close-import-confirm").Click();

        Assert.Single(Server.CallsTo<IAsanaImportService>(service => service.CloseImportAsync(default)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_import_cannot_be_closed_while_a_crawl_or_a_load_runs_or_a_trial_remains(string code)
    {
        AsanaImportView[] views =
        [
            RUNNING with { CloseRefusal = Refusal.CrawlRunning },
            READY with { Projects = [CRAWLED], Load = LOAD with { State = ImportLoadState.Running }, CloseRefusal = Refusal.ImportRunning },
            READY with { Projects = [CRAWLED], Load = LOAD, CloseRefusal = Refusal.TrialLoaded },
        ];

        foreach (AsanaImportView view in views)
        {
            IRenderedComponent<ImportPage> page = Show(code, view);

            Assert.Empty(page.FindAll("#close-import"));
            Assert.NotNull(page.Find("#close-blocked"));
        }
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_closed_import_is_read_only_but_the_Raw_crawl_can_still_be_downloaded_and_deleted(string code)
    {
        AsanaImportView closed = READY with { Token = null, ClosedAt = CLOSED, HasBulkImport = true, Projects = [CRAWLED with { IsImported = true }], Load = LOAD with { Kind = ImportLoadKind.Bulk } };

        IRenderedComponent<ImportPage> page = Show(code, closed);

        Assert.NotNull(page.Find("#import-closed"));
        Assert.NotNull(page.Find("#asana-token-deleted"));
        Assert.Empty(page.FindAll("#asana-token-form, #start-crawl, #stop-crawl, #choose-100, #start-trial, #start-bulk, #close-import, [id^=import-1], [id^=later-]"));
        Assert.True(page.Find("#include-1").HasAttribute("disabled"));
        Assert.NotNull(page.Find("#download-1"));
        Assert.NotNull(page.Find("#delete-1"));
        Assert.NotNull(page.Find("#delete-raw-crawl"));
        AssertFitsAPhone(page);
    }

    private static string Plain(string text) => text.Replace("\u2068", "").Replace("\u2069", "");

    private IRenderedComponent<ImportPage> Show(string code, AsanaImportView view)
    {
        UseLanguage(code);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.GetAsync(default), view);
        Server.Answer<IAsanaImportService, IReadOnlyList<AsanaWorkspace>>(service => service.GetWorkspacesAsync(default), [new AsanaWorkspace("100", "Alnoor")]);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.SaveTokenAsync(default!, default), view);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.IncludeProjectAsync(default!, default), view);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.StopCrawlAsync(default), view);
        Server.Answer<IAsanaImportService, AsanaImportView>(service => service.DeleteRawCrawlAsync(default!, default), view);
        return Render<ImportPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
    }
}

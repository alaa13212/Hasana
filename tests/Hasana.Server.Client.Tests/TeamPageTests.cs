using Bunit;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TeamPageTests : LocalisedContextBase
{
    public TeamPageTests() => Services.AddSingleton<IBrowserElements>(new StubBrowserElements());

    [Theory]
    [InlineData("en", "Members", "Projects", "Goals", "Sub-teams", "Project templates", "Finished work", "Lead")]
    [InlineData("ar", "الأعضاء", "المشاريع", "الأهداف", "الفرق الفرعية", "قوالب المشاريع", "العمل المنجز", "قائد")]
    public void A_team_page_speaks_its_language(string code, string members, string projects, string goals, string subTeams, string templates, string finished, string lead)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS));

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal([members, projects, goals, subTeams, templates, finished], page.FindAll("h2:not(.dialog-title)").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(lead, page.Find($"#role-{DefaultServerAnswers.SAAD.Id}").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Intake")]
    [InlineData("ar", "طلبات الفريق")]
    public void A_team_page_leads_to_the_teams_Intake(string code, string intake)
    {
        UseLanguage(code);

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(intake, page.Find("#team-intake").TextContent.Trim());
        Assert.Equal($"/teams/{DefaultServerAnswers.CHARACTERS}/intake", page.Find("#team-intake").GetAttribute("href"));
    }

    [Fact]
    public void A_team_page_shows_the_teams_above_it_and_its_name_as_typed()
    {
        UseLanguage("en");

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.RIGGING);

        Assert.Equal(["Teams", "Art", "الشخصيات"], page.FindAll(".breadcrumbs a").Select(link => link.TextContent));
        Assert.Equal("/teams/2", page.FindAll(".breadcrumbs a")[2].GetAttribute("href"));
        Assert.Equal("Rigging", page.Find("h1 bdi[dir=auto]").TextContent);
    }

    [Fact]
    public void A_member_sees_who_belongs_and_changes_nothing()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.CHARACTERS ? new TeamRights(TeamRole.Member, TeamRight.None) : TeamRights.NONE));

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal("Your role: Member", page.Find("#your-standing").TextContent);
        Assert.Equal(["Saad Al-Qahtani", "منى السعود"], page.FindAll("#members li .item-name bdi").Select(name => name.TextContent));
        Assert.Empty(page.FindAll("form"));
        Assert.Empty(page.FindAll("#members [id^=role-]:is(button)"));
        Assert.Empty(Server.CallsTo<ITeamService>(service => service.GetPeopleAsync(default)));
    }

    [Theory]
    [InlineData("en", "You lead a team above this one, so you act as its lead and Dispatcher.")]
    [InlineData("ar", "أنت قائد فريق أعلى من هذا الفريق، لذا تعمل قائدًا وموزّعًا له.")]
    public void A_parent_lead_is_told_they_act_as_lead_and_manages_the_team(string code, string standing)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(null, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers | TeamRight.CreateSubTeam)));

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(standing, page.Find("#your-standing").TextContent);
        Assert.Equal(2, page.FindAll("#members [id^=role-]:is(button)").Count);
        Assert.NotNull(page.Find("#add-member"));
        Assert.NotNull(page.Find("#add-sub-team"));
        Assert.Empty(page.FindAll("#team-place"));
    }

    [Fact]
    public void While_memberships_follow_the_provider_a_manager_sees_them_read_only()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TEAM_LIST with { Source = TeamSource.ProviderGroups });

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(["Saad Al-Qahtani", "منى السعود"], page.FindAll("#members li .item-name bdi").Select(name => name.TextContent));
        Assert.Empty(page.FindAll("#members [id^=role-]:is(button)"));
        Assert.Empty(page.FindAll("#add-member"));
        Assert.Equal("Memberships follow the provider's groups, so they change at each member's next sign-in.", page.Find("#memberships-follow-provider").TextContent);
        Assert.NotNull(page.Find("#add-sub-team"));
    }

    [Fact]
    public async Task Adding_a_person_offers_only_people_outside_the_team_and_shows_them_at_once_as_a_Member()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> added = Server.Hold<ITeamService>(service => service.SetMemberAsync(default!, default));
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal([DefaultServerAnswers.HUDA.Name], page.OptionsOf("add-member"));
        page.Pick("add-member", 0);

        MembershipForm sent = Assert.Single(Server.Sent<ITeamService, MembershipForm>(service => service.SetMemberAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.CHARACTERS, DefaultServerAnswers.HUDA.Id, TeamRole.Member), (sent.TeamId, sent.PersonId, sent.Role));
        Assert.Equal("Member", page.Find($"#role-{DefaultServerAnswers.HUDA.Id}").TextContent.Trim());

        await page.InvokeAsync(() => added.SetException(new RefusedException(Refusal.MembershipChangeNotAllowed)));
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#role-{DefaultServerAnswers.HUDA.Id}")));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_member_removed_leaves_the_list_before_the_server_answers()
    {
        Server.Hold<ITeamService>(service => service.RemoveMemberAsync(0, 0, default));
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Remove(page, DefaultServerAnswers.SAAD);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#remove-{DefaultServerAnswers.SAAD.Id}")));
        Assert.Equal([DefaultServerAnswers.MONA.Name], page.FindAll("#members li .item-name bdi").Select(name => name.TextContent));
    }

    [Fact]
    public void A_manager_changes_a_role_and_removes_a_member_from_the_list()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        page.Pick($"role-{DefaultServerAnswers.MONA.Id}", 1);
        Remove(page, DefaultServerAnswers.SAAD);

        MembershipForm change = Assert.Single(Server.Sent<ITeamService, MembershipForm>(service => service.SetMemberAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.CHARACTERS, DefaultServerAnswers.MONA.Id, TeamRole.Dispatcher), (change.TeamId, change.PersonId, change.Role));
        RecordedCall removal = Assert.Single(Server.CallsTo<ITeamService>(service => service.RemoveMemberAsync(0, 0, default)));
        Assert.Equal((DefaultServerAnswers.CHARACTERS, DefaultServerAnswers.SAAD.Id), (removal.Argument<long>(), removal.Argument<long>(1)));
        Assert.Equal("Remove \u2068Saad Al-Qahtani\u2069", page.Find($"#remove-{DefaultServerAnswers.SAAD.Id}").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", 0, "Remove \u2068Saad Al-Qahtani\u2069 from the team?", "None of their open tasks will need reassignment.")]
    [InlineData("en", 3, "Remove \u2068Saad Al-Qahtani\u2069 from the team?", "3 of their open tasks will need reassignment.")]
    [InlineData("ar", 0, "إزالة \u2068Saad Al-Qahtani\u2069 من الفريق؟", "لن تحتاج أي من مهامه المفتوحة إلى إعادة إسناد.")]
    [InlineData("ar", 3, "إزالة \u2068Saad Al-Qahtani\u2069 من الفريق؟", "ستحتاج 3 مهام من مهامه المفتوحة إلى إعادة إسناد.")]
    public void Removing_a_member_asks_first_and_tells_what_needs_reassignment_and_which_rules_use_them(string code, int taskCount, string title, string tasks)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();
        Server.Answer<ITeamService, int>(service => service.CountTasksLeftByAsync(0, 0, default), taskCount);
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        page.Find($"#remove-{DefaultServerAnswers.SAAD.Id}").Click();

        Assert.Equal(title, page.Find("#remove-member .dialog-title").TextContent.Trim());
        Assert.Equal(tasks, page.Find("#remove-member-tasks").TextContent);
        Assert.Equal(DefaultServerAnswers.CHARACTERS, page.AssertNamesRuleUse(Server, ("remove-member-uses-rules", RuleThing.Person, [DefaultServerAnswers.SAAD.Id])).TeamId);
        RecordedCall counted = Assert.Single(Server.CallsTo<ITeamService>(service => service.CountTasksLeftByAsync(0, 0, default)));
        Assert.Equal((DefaultServerAnswers.CHARACTERS, DefaultServerAnswers.SAAD.Id), (counted.Argument<long>(), counted.Argument<long>(1)));
        Assert.Empty(Server.CallsTo<ITeamService>(service => service.RemoveMemberAsync(0, 0, default)));
        AssertFitsAPhone(page);

        page.Find("#remove-member-confirm").Click();
        Assert.Single(Server.CallsTo<ITeamService>(service => service.RemoveMemberAsync(0, 0, default)));
    }

    [Theory]
    [InlineData("en", "Their open tasks could not be counted. Those assigned to them in this team will need reassignment.")]
    [InlineData("ar", "تعذّر عدّ مهامه المفتوحة. ما أُسند إليه منها في هذا الفريق سيحتاج إلى إعادة إسناد.")]
    public async Task A_member_whose_tasks_are_not_counted_in_time_can_still_be_removed(string code, string uncounted)
    {
        UseLanguage(code);
        FakeTimeProvider clock = new();
        Services.AddSingleton<TimeProvider>(clock);
        Server.Hold<ITeamService, int>(service => service.CountTasksLeftByAsync(0, 0, default));
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find($"#remove-{DefaultServerAnswers.SAAD.Id}").Click();
        Assert.True(page.Find("#remove-member-confirm").HasAttribute("disabled"));

        await page.InvokeAsync(() => clock.Advance(MemberDepartureNote.READ_LIMIT));

        page.WaitForAssertion(() => Assert.False(page.Find("#remove-member-confirm").HasAttribute("disabled")));
        Assert.Equal(uncounted, page.Find("#remove-member-tasks").TextContent);
    }

    [Theory]
    [InlineData("en", "Includes private tasks you can't see")]
    [InlineData("ar", "تشمل مهام خاصة لا يمكنك رؤيتها")]
    public void A_team_page_says_when_its_counts_include_tasks_the_reader_cannot_read(string code, string note)
    {
        UseLanguage(code);
        TeamNumbers numbers = new(DefaultServerAnswers.CHARACTERS, "Characters", 7, 2, 4, 1, 3, 1) { HasHiddenProjects = true };
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [numbers]);
        Assert.Empty(Show(DefaultServerAnswers.CHARACTERS).FindAll("#team-numbers-hidden"));

        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [numbers with { HasHiddenTasks = true }]);
        Assert.Equal(note, Show(DefaultServerAnswers.CHARACTERS).Find("#team-numbers-hidden").TextContent);
    }

    [Theory]
    [InlineData("en", "Joins the team", "No Dispatchers are set. The team's leads, and the leads and Dispatchers of teams above it, triage its Intake.",
        "Joining the team: هدى الحربي. They will see the private projects, portfolios and goals of this team and the teams below it.",
        "No longer Dispatchers: منى السعود. They stay in the team as Members. Remove them on the team page if they should leave it.")]
    [InlineData("ar", "ينضم إلى الفريق", "لا يوجد موزّعون. يفرز طلبات الفريق قادته، وقادة الفرق الأعلى منه وموزّعوها.",
        "ينضمون إلى الفريق: هدى الحربي. وسيرون كل ما هو خاص من مشاريع ومحافظ وأهداف في هذا الفريق والفرق التي تحته.",
        "لم يعودوا موزّعين: منى السعود. ويبقون في الفريق أعضاءً. أزلهم من صفحة الفريق إن كان عليهم مغادرته.")]
    public void The_policy_preview_names_who_joins_the_team_and_who_stays_as_a_Member(string code, string joins, string none, string joining, string staying)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Lead, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers)));
        Server.Answer<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default), [DefaultServerAnswers.HUDA, DefaultServerAnswers.MONA]);
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            _ => new TeamPolicies(DefaultServerAnswers.CHARACTERS, false, false, 2, [TeamMember.From(DefaultServerAnswers.MONA, TeamRole.Dispatcher)], [], [], []));
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();
        Assert.Empty(page.FindAll("#preview-dispatchers-joining, #preview-dispatchers-staying"));

        page.Find("#policy-dispatchers").Click();
        Assert.Equal([joins], page.FindAll("#policy-dispatchers-options .picker-item-note").Select(note => note.TextContent));
        page.Find("#policy-dispatchers").Click();
        page.Find($"#policy-dispatchers-remove-{DefaultServerAnswers.MONA.Id}").Click();

        Assert.Equal((none, staying), (page.Find("#preview-dispatchers").TextContent, page.Find("#preview-dispatchers-staying").TextContent));

        page.Pick("policy-dispatchers", 0);
        Assert.Equal(joining, page.Find("#preview-dispatchers-joining").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only a workspace admin, or a lead of this team or a team above it, can change who belongs to it.")]
    [InlineData("ar", "لا يغيّر أعضاء هذا الفريق إلا مسؤول مساحة العمل أو قائد هذا الفريق أو فريق أعلى منه.")]
    public void A_refused_change_to_the_list_says_why(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<ITeamService>(service => service.RemoveMemberAsync(0, 0, default), Refusal.MembershipChangeNotAllowed);
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Remove(page, DefaultServerAnswers.MONA);

        Assert.Equal(message, page.Find("[role=alert].alert").TextContent);
    }

    [Fact]
    public void Creating_a_sub_team_sends_it_under_this_team()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(["Rigging"], page.FindAll("#sub-teams .team-name a bdi").Select(name => name.TextContent));
        page.Find("#add-sub-team").Input("Faces");
        page.Find("#add-sub-team").KeyDown("Enter");

        NewTeamForm sent = Assert.Single(Server.Sent<ITeamService, NewTeamForm>(service => service.CreateTeamAsync(default!, default)));
        Assert.Equal(("Faces", (long?)DefaultServerAnswers.CHARACTERS), (sent.Name, sent.ParentId));
    }

    [Fact]
    public void A_workspace_admin_moves_a_team_anywhere_but_under_itself()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(["Top of the tree", "Art", "Engineering"], page.OptionsOf("team-place"));
        Assert.Equal("Under \u2068Art\u2069", page.Find("#team-place").TextContent.Trim());
        page.Pick("team-place", 2);

        MoveTeamForm moved = Assert.Single(Server.Sent<ITeamService, MoveTeamForm>(service => service.MoveTeamAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.CHARACTERS, (long?)DefaultServerAnswers.ENGINEERING), (moved.TeamId, moved.ParentId));
    }

    [Theory]
    [InlineData("en", "Open tasks", "2 open", "1 late", "0 open")]
    [InlineData("ar", "المهام المفتوحة", "2 مفتوحة", "1 متأخرة", "0 مفتوحة")]
    public void A_team_page_counts_the_teams_work_and_each_members(string code, string openTasks, string open, string late, string none)
    {
        UseLanguage(code);
        Server.Answer<IWidgetNumbersService, IReadOnlyList<TeamNumbers>>(service => service.GetTeamsAsync(default!, default), [new TeamNumbers(DefaultServerAnswers.CHARACTERS, "Characters", 7, 2, 4, 1, 3, 1)]);
        Server.Answer<IPersonPageService, IReadOnlyList<MemberWork>>(service => service.GetTeamWorkAsync(0, default), [new MemberWork(DefaultServerAnswers.SAAD.Id, 2, 1)]);

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal(["7", "2", "4", "1", "3"], page.FindAll("#team-numbers .fact-value").Select(count => count.TextContent));
        Assert.Equal(openTasks, page.Find("#team-number-open .fact-name").TextContent);
        Assert.Contains("is-problem", page.Find("#team-number-late").ClassList);
        Assert.Equal([open, late, none], page.FindAll("#members .work-figures > span").Select(figure => figure.TextContent));
    }

    [Theory]
    [InlineData(true, LiveItemKind.Workload)]
    [InlineData(false, LiveItemKind.TeamCalendar)]
    public void A_team_pages_counts_follow_the_work_of_its_people_and_projects(bool canSeeWorkload, LiveItemKind work)
    {
        UseLanguage("en");
        StubChangeFeed feed = new();
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));
        Services.AddSingleton<IChangeFeed>(feed);
        Services.AddSingleton<TimeProvider>(clock);
        TeamRights rights = new(TeamRole.Member, canSeeWorkload ? TeamRight.SeeWorkload : TeamRight.None);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => rights));
        ProjectSummary own = new(1, "Spring release", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.CHARACTERS, "Characters");
        ProjectSummary other = new(2, "Summer", ProjectKind.Delivery, ItemVisibility.Public, DefaultServerAnswers.ART, "Art");
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default), [own, other]);
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        LiveItem[] watched = [new(LiveItemKind.Project, own.Id), new(work, DefaultServerAnswers.CHARACTERS)];
        Assert.Equal(watched, feed.Watching.Where(item => item.Kind is LiveItemKind.Project or LiveItemKind.Workload or LiveItemKind.TeamCalendar).OrderBy(item => item.Kind));
        Server.Answer<IPersonPageService, IReadOnlyList<MemberWork>>(service => service.GetTeamWorkAsync(0, default), [new MemberWork(DefaultServerAnswers.SAAD.Id, 6, 1)]);
        Server.ClearCalls();

        foreach (LiveItem item in watched)
            _ = page.InvokeAsync(() => feed.RaiseAsync(item));

        clock.Advance(TimeSpan.FromSeconds(6));
        page.WaitForAssertion(() => Assert.Contains("6 open", page.Find("#members").TextContent));
        Assert.Single(Server.CallsTo<IPersonPageService>(service => service.GetTeamWorkAsync(0, default)));
    }

    [Fact]
    public void A_retired_team_shows_no_counts_and_no_way_to_make_a_project()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TEAM_LIST with
        {
            Teams = DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS).Teams.Select(team => team.Retired(true)).ToList(),
        });

        Assert.Empty(Show(DefaultServerAnswers.CHARACTERS).FindAll("#team-numbers, #new-team-project-open"));
    }

    [Fact]
    public async Task A_project_made_on_a_team_page_belongs_to_the_team_unless_another_is_picked()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS));
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        Assert.Empty(Server.CallsTo<ITeamService>(service => service.GetPeopleAsync(default)));

        await page.Find("#new-team-project-open").ClickAsync();
        await page.Find("#project-name").ChangeAsync("Spring");
        await page.Find("#new-team-project form").SubmitAsync();

        Assert.Equal(("Spring", (long?)DefaultServerAnswers.CHARACTERS), Assert.Single(Server.Sent<IProjectService, NewProjectForm>(service => service.CreateProjectAsync(default!, default)).Select(form => (form.Name, form.TeamId))));
    }

    [Fact]
    public async Task The_dialog_names_the_team_before_the_other_teams_are_read()
    {
        UseLanguage("en");
        TeamList teams = DefaultServerAnswers.TeamListWithRights(_ => TemplateAnswers.WORKS_ON_PROJECTS);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), teams);
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        TaskCompletionSource<TeamList> reading = Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));

        Task opening = page.Find("#new-team-project-open").ClickAsync();

        Assert.Contains(teams.Teams.Single(team => team.Id == DefaultServerAnswers.CHARACTERS).Name, page.Find("#project-team").TextContent);
        reading.SetResult(teams);
        await opening;
    }

    [Fact]
    public void A_team_page_links_to_the_projects_the_team_owns()
    {
        UseLanguage("en");

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);

        Assert.Equal("/projects/1", Assert.Single(page.FindAll("#team-projects a")).GetAttribute("href"));
    }

    [Theory]
    [InlineData("en", "This team does not exist.")]
    [InlineData("ar", "هذا الفريق غير موجود.")]
    public void A_team_that_does_not_exist_says_so(string code, string message)
    {
        UseLanguage(code);

        IRenderedComponent<TeamPage> page = Show(99);

        Assert.Equal(message, page.Find("h1").TextContent.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_team_page_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Show(DefaultServerAnswers.CHARACTERS));
    }

    [Theory]
    [InlineData("en", "Team policies", "Review types", "Who assigns inside the team", "Saad Al-Qahtani")]
    [InlineData("ar", "سياسات الفريق", "أنواع المراجعة", "من يُسند داخل الفريق", "Saad Al-Qahtani")]
    public void Anyone_opens_team_policies_read_only_and_sees_review_types_slot_and_changes(string code, string heading, string reviewTypes, string policyLabel, string changedBy)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            _ => new TeamPolicies(
                DefaultServerAnswers.CHARACTERS,
                true,
                true,
                4,
                [new TeamMember(DefaultServerAnswers.MONA.Id, DefaultServerAnswers.MONA.Name, TeamRole.Dispatcher)],
                [new PolicyChange { Policy = TeamPolicy.WhoAssignsInsideTeam, From = ["False"], To = ["True"], ChangedBy = changedBy, ChangedAt = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero) }],
                [],
                []));

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();

        Assert.Equal(heading, page.Find("#team-policies-pane h2").TextContent);
        Assert.NotNull(page.Find("#team-policies-readonly"));
        Assert.Equal(reviewTypes, page.Find("#team-review-types h2").TextContent);
        Assert.Contains(policyLabel, page.Find("#team-policy-changes").TextContent);
        Assert.Contains(changedBy, page.Find("#team-policy-changes").TextContent);
        Assert.Empty(page.FindAll("#team-policies-form"));
        Assert.Empty(page.FindAll("#team-policies-preview"));
    }

    [Theory]
    [InlineData("en", "Only leads and Dispatchers can assign tasks inside this team.", "Members can claim open tasks from this team's Intake.", "Dispatchers who can triage Intake: منى السعود.", "Intake items waiting longer than 5 working days are past target.")]
    [InlineData("ar", "القادة والموزّعون فقط يستطيعون إسناد المهام داخل هذا الفريق.", "يمكن للأعضاء سحب المهام المفتوحة من طلبات هذا الفريق.", "الموزّعون القادرون على فرز طلبات الفريق: منى السعود.", "العناصر المنتظرة في طلبات الفريق لأكثر من 5 أيام عمل تتجاوز الهدف.")]
    public void A_lead_previews_policy_effects_before_saving_and_saves_changes(string code, string leadOnlyPreview, string claimingPreview, string dispatchersPreview, string triagePreview)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Lead, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers)));
        Server.Answer<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default),
            [DefaultServerAnswers.HUDA, DefaultServerAnswers.SAAD, DefaultServerAnswers.MONA]);

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();

        page.Find("#policy-lead-only").Change(true);
        page.Find("#policy-claiming").Change(true);
        page.Find("#policy-triage-target").Change("5");
        page.Pick("policy-dispatchers", 1);

        Assert.Equal(leadOnlyPreview, page.Find("#preview-assignment").TextContent);
        Assert.Equal(claimingPreview, page.Find("#preview-claiming").TextContent);
        Assert.Equal(dispatchersPreview, page.Find("#preview-dispatchers").TextContent);
        Assert.Equal(triagePreview, page.Find("#preview-triage-target").TextContent);
        Assert.Empty(Server.CallsTo<ITeamService>(service => service.ChangePoliciesAsync(default!, default)));

        page.Find("#team-policies-form").Submit();

        Assert.NotNull(page.Find("#policies-saved"));
        page.Find("#policy-dispatchers-option-1").Click();
        Assert.Empty(page.FindAll("#policies-saved"));
        TeamPoliciesForm sent = Assert.Single(Server.CallsTo<ITeamService>(service => service.ChangePoliciesAsync(default!, default)))
            .Argument<TeamPoliciesForm>();
        Assert.True(sent.IsLeadOnly);
        Assert.True(sent.IsClaimingAllowed);
        Assert.Equal(5, sent.TriageTargetWorkingDays);
        Assert.Equal([DefaultServerAnswers.MONA.Id], sent.DispatcherIds);
    }

    [Theory]
    [InlineData("en", "This team offers no open form, so requiring one has no effect.", "People outside this team can assign it a task without a form until it offers an open one.", "People outside this team and agents must fill in one of its forms to assign it a task.")]
    [InlineData("ar", "لا يعرض هذا الفريق أي نموذج مفتوح، لذا لا أثر لاشتراطه.", "يمكن لمن هم خارج هذا الفريق إسناد مهمة إليه دون نموذج إلى أن يعرض نموذجًا مفتوحًا.", "على من هم خارج هذا الفريق وعلى الوكلاء تعبئة أحد نماذجه لإسناد مهمة إليه.")]
    public void A_lead_requires_a_form_and_reads_when_that_has_no_effect(string code, string idle, string idlePreview, string preview)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Lead, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers)));
        IRenderedComponent<TeamPage> closed = ShowPolicies(false);
        closed.Find("#policy-form-required").Change(true);
        Assert.Equal((idle, idlePreview), (closed.Find("#form-requirement-idle").TextContent, closed.Find("#preview-form-required").TextContent));

        IRenderedComponent<TeamPage> open = ShowPolicies(true);
        open.Find("#policy-form-required").Change(true);
        Assert.Empty(open.FindAll("#form-requirement-idle"));
        Assert.Equal(preview, open.Find("#preview-form-required").TextContent);
        open.Find("#team-policies-form").Submit();

        Assert.True(Assert.Single(Server.CallsTo<ITeamService>(service => service.ChangePoliciesAsync(default!, default))).Argument<TeamPoliciesForm>().IsFormRequired);
    }

    [Theory]
    [InlineData("en", "Form requirement", "On")]
    [InlineData("ar", "اشتراط نموذج", "قيد التشغيل")]
    public void Anyone_reads_the_Form_requirement_and_its_changes(string code, string policy, string on)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));

        IRenderedComponent<TeamPage> page = ShowPolicies(false, new PolicyChange { Policy = TeamPolicy.FormRequirement, From = ["False"], To = ["True"], ChangedBy = "Saad", ChangedAt = new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero) });

        Assert.Contains(policy, page.Find("#team-policies-readonly").TextContent);
        Assert.NotNull(page.Find("#team-policies-readonly #form-requirement-idle"));
        Assert.Contains(policy, page.Find("#team-policy-changes").TextContent);
        Assert.Contains(on, page.Find("#team-policy-changes").TextContent);
    }

    [Fact]
    public void Under_group_mapping_a_lead_sees_dispatchers_read_only_and_edits_other_policies()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Lead, TeamRight.Lead | TeamRight.Dispatch | TeamRight.ManageMembers)) with { Source = TeamSource.ProviderGroups });
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            _ => new TeamPolicies(
                DefaultServerAnswers.CHARACTERS,
                false,
                false,
                2,
                [new TeamMember(DefaultServerAnswers.MONA.Id, DefaultServerAnswers.MONA.Name, TeamRole.Dispatcher)],
                [],
                [],
                []));

        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();

        Assert.NotNull(page.Find("#policy-lead-only"));
        Assert.NotNull(page.Find("#policy-claiming"));
        Assert.NotNull(page.Find("#policy-triage-target"));
        Assert.NotNull(page.Find("#policy-dispatchers-readonly"));
        Assert.NotNull(page.Find("#dispatchers-follow-provider"));
        Assert.Equal("Dispatchers who can triage Intake: منى السعود.", page.Find("#preview-dispatchers").TextContent);
        Assert.Empty(page.FindAll("#policy-dispatchers"));

        page.Find("#policy-lead-only").Change(true);
        page.Find("#team-policies-form").Submit();

        TeamPoliciesForm sent = Assert.Single(Server.CallsTo<ITeamService>(service => service.ChangePoliciesAsync(default!, default)))
            .Argument<TeamPoliciesForm>();
        Assert.True(sent.IsLeadOnly);
        Assert.Null(sent.DispatcherIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Team_policies_pane_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();

        AssertFitsAPhone(page);
    }

    /// <summary>Asks to remove <paramref name="person" /> and confirms it.</summary>
    private static void Remove(IRenderedComponent<TeamPage> page, PersonSummary person)
    {
        page.Find($"#remove-{person.Id}").Click();
        page.Find("#remove-member-confirm").Click();
    }

    private IRenderedComponent<TeamPage> ShowPolicies(bool hasOpenForm, params PolicyChange[] changes)
    {
        Server.Answer<ITeamService, long, TeamPolicies>(service => service.GetPoliciesAsync(0, default),
            _ => new TeamPolicies(DefaultServerAnswers.CHARACTERS, false, false, 2, [], changes, [], []) { HasOpenForm = hasOpenForm });
        IRenderedComponent<TeamPage> page = Show(DefaultServerAnswers.CHARACTERS);
        page.Find("#team-actions-button").Click();
        page.Find("#team-policies-button").Click();
        return page;
    }

    private IRenderedComponent<TeamPage> Show(long teamId) =>
        Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, teamId));
}

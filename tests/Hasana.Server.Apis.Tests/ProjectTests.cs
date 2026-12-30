using Hasana.Application.Pins;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_creates_a_Delivery_project_and_a_Backlog_owned_by_their_team()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));

        long sprint = await mona.CreateProjectAsync("Spring release", art);
        long ideas = await mona.CreateBacklogAsync("Ideas", art);

        Assert.Equal(
            [(ideas, "Ideas", ProjectKind.Backlog, art, "Art"), (sprint, "Spring release", ProjectKind.Delivery, art, "Art")],
            (await mona.Projects.GetProjectsAsync(Ct))
                .Where(project => project.TeamId == art)
                .Select(project => (project.Id, project.Name, project.Kind, project.TeamId, project.TeamName)));
    }

    [Fact]
    public async Task The_list_of_projects_counts_tasks_names_the_owner_and_marks_those_the_person_has_to_do_with()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        long web = await workspace.CreateTeamAsync("Web");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Haddad", (web, TeamRole.Member));
        long release = await mona.CreateProjectAsync("Spring release", art);
        long shop = await omar.CreateProjectAsync("Shop", web);
        long basket = await omar.Tasks.QuickAddAsync(new QuickAddForm { ProjectId = shop, Name = "Basket" }, Ct);
        await omar.Tasks.QuickAddAsync(new QuickAddForm { ProjectId = shop, Name = "Gift cards" }, Ct);
        await omar.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = basket, Status = WorkStatus.Done }, Ct);

        IReadOnlyList<ProjectSummary> listed = await mona.Projects.GetProjectsAsync(Ct);

        ProjectSummary seen = listed.Single(project => project.Id == shop);
        Assert.Equal((new ProjectTally(2, 1, null), omar.Id, false), (seen.Tally, seen.Owner?.Id, seen.IsYours));
        Assert.True(listed.Single(project => project.Id == release).IsYours);
        await mona.Pins.PinAsync(NewPinForm.OfProject(shop), Ct);
        Assert.True((await mona.Projects.GetProjectsAsync(Ct)).Single(project => project.Id == shop).IsYours);
    }

    [Theory]
    [InlineData(TeamRole.Lead)]
    [InlineData(TeamRole.Dispatcher)]
    [InlineData(TeamRole.Member)]
    public async Task Leads_Dispatchers_and_members_create_projects_for_their_team(TeamRole role)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member person = await workspace.AddPersonToAsync("Mona Al-Saud", (art, role));

        long project = await person.CreateProjectAsync("Spring release", art);

        Assert.True((await person.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct)).CanEdit);
    }

    [Fact]
    public async Task Every_reader_opens_the_settings_of_a_project_and_is_told_which_of_them_they_may_change()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Farouk", (art, TeamRole.Lead));
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member guest = await workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Guest));
        TestWorkspace.Member outsider = await workspace.AddPersonAsync("Omar Haddad");
        long project = await mona.CreateProjectAsync("Spring release", art);

        ProjectSettings asLead = await lead.Projects.GetProjectSettingsAsync(project, Ct);

        Assert.Equal((project, "Spring release", art, "Art", ItemVisibility.Public), (asLead.Id, asLead.Name, asLead.TeamId, asLead.TeamName, asLead.Visibility));
        Assert.Equal([(true, true), (true, false), (false, false), (false, false), (false, true)], new[]
        {
            await RightsAsync(lead, project), await RightsAsync(mona, project), await RightsAsync(guest, project), await RightsAsync(outsider, project), await RightsAsync(workspace.Admin, project),
        });

        await mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Private }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => outsider.Projects.GetProjectSettingsAsync(project, Ct));
    }

    [Fact]
    public async Task The_settings_offer_a_change_of_fields_tags_and_visibility_to_exactly_those_the_server_lets_make_it()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Farouk", (art, TeamRole.Lead));
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member guest = await workspace.AddPersonToAsync("Huda Karim", (art, TeamRole.Guest));
        long project = await mona.CreateProjectAsync("Spring release", art);

        foreach (TestWorkspace.Member person in new[] { lead, mona, guest, workspace.Admin })
        {
            bool isOffered = (await person.Projects.GetProjectSettingsAsync(project, Ct)).CanEdit;
            Func<Task>[] changes =
            [
                () => person.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = $"Field of {person.Id}" }, Ct),
                () => person.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = project, Name = $"Tag of {person.Id}" }, Ct),
                () => person.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = project, Visibility = ItemVisibility.Public }, Ct),
            ];
            foreach (Func<Task> change in changes)
            {
                if (isOffered)
                    await change();
                else
                    await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, change);
            }
        }
    }

    [Fact]
    public async Task Guests_outsiders_and_admins_with_no_role_in_the_team_create_no_project_there()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        long characters = await workspace.CreateTeamAsync("Characters", art);
        TestWorkspace.Member guest = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Guest));
        TestWorkspace.Member outsider = await workspace.AddPersonAsync("Omar Haddad");
        TestWorkspace.Member artMember = await workspace.AddPersonToAsync("Saad Al-Qahtani", (art, TeamRole.Member));

        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => guest.CreateProjectAsync("Spring release", art));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => outsider.CreateProjectAsync("Spring release", art));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => workspace.Admin.CreateProjectAsync("Spring release", art));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => artMember.CreateProjectAsync("Rigging", characters));
        Assert.DoesNotContain(await workspace.Admin.Projects.GetProjectsAsync(Ct), project => project.TeamId == art || project.TeamId == characters);
    }

    [Fact]
    public async Task A_parent_lead_creates_projects_for_the_teams_below()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        long characters = await workspace.CreateTeamAsync("Characters", art);
        TestWorkspace.Member artDirector = await workspace.AddPersonToAsync("Saad Al-Qahtani", (art, TeamRole.Lead));

        long project = await artDirector.CreateProjectAsync("Rigging", characters);

        Assert.Equal(characters, (await artDirector.Projects.GetProjectsAsync(Ct)).Single(item => item.Id == project).TeamId);
    }

    [Fact]
    public async Task Anyone_signed_in_reads_every_project_but_only_those_who_work_on_it_may_change_it()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member outsider = await workspace.AddPersonAsync("Omar Haddad");
        long project = await mona.CreateProjectAsync("Spring release", art);

        ProjectDetail seen = await outsider.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct);

        Assert.Equal((project, "Spring release", ProjectKind.Delivery, art, "Art", false), (seen.Id, seen.Name, seen.Kind, seen.TeamId, seen.TeamName, seen.CanEdit));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => outsider.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Design" }, Ct));
    }

    [Fact]
    public async Task A_Delivery_project_shows_every_task_by_default_and_a_Backlog_the_open_and_recently_closed_or_on_its_Calendar_the_open()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long delivery = await mona.CreateProjectAsync("Spring release", art);
        long backlog = await mona.CreateBacklogAsync("Ideas", art);
        foreach (long project in new[] { delivery, backlog })
        {
            long old = await mona.QuickAddAsync(project, "Old");
            await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = old, Status = WorkStatus.Done }, Ct);
        }

        workspace.Server.Clock.Advance(TimeSpan.FromDays(20));
        foreach (long project in new[] { delivery, backlog })
        {
            long recent = await mona.QuickAddAsync(project, "Recent");
            await workspace.SetStatusDirectlyAsync(recent, WorkStatus.Rejected);
            await mona.QuickAddAsync(project, "Open");
        }

        workspace.Server.Clock.Advance(TimeSpan.FromDays(3));

        ProjectDetail deliveryView = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = delivery }, Ct);
        ProjectDetail backlogView = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog }, Ct);
        ProjectDetail backlogAll = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog, Filter = TaskFilter.All }, Ct);
        Assert.Equal([TaskFilter.All, TaskFilter.OpenAndRecentlyClosed, TaskFilter.All], [deliveryView.Filter, backlogView.Filter, backlogAll.Filter]);
        Assert.Equal(["Old", "Recent", "Open"], Names(deliveryView));
        Assert.Equal(["Recent", "Open"], Names(backlogView));
        Assert.Equal(["Old", "Recent", "Open"], Names(backlogAll));

        ProjectDetail deliveryCalendar = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = delivery, Layout = ViewLayout.Calendar }, Ct);
        ProjectDetail backlogCalendar = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog, Layout = ViewLayout.Calendar }, Ct);
        ProjectDetail backlogCalendarAll = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog, Layout = ViewLayout.Calendar, Filter = TaskFilter.All }, Ct);
        Assert.Equal((TaskFilter.All, TaskFilter.Incomplete), (deliveryCalendar.Filter, backlogCalendar.Filter));
        Assert.Equal(["Old", "Recent", "Open"], Names(deliveryCalendar));
        Assert.Equal(["Open"], Names(backlogCalendar));
        Assert.Equal(["Old", "Recent", "Open"], Names(backlogCalendarAll));
    }

    [Fact]
    public async Task Each_completion_filter_mode_shows_its_tasks_with_the_window_in_days_or_since_a_date()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long old = await mona.QuickAddAsync(project, "Old");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = old, Status = WorkStatus.Done }, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromDays(20));
        long recent = await mona.QuickAddAsync(project, "Recent");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = recent, Status = WorkStatus.Done }, Ct);
        await mona.QuickAddAsync(project, "Open");
        workspace.Server.Clock.Advance(TimeSpan.FromDays(3));
        DateOnly fiveDaysAgo = DateOnly.FromDateTime(workspace.Server.Clock.GetUtcNow().AddDays(-5).UtcDateTime);

        Assert.Equal(["Open"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.Incomplete }));
        Assert.Equal(["Recent", "Open"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.OpenAndRecentlyClosed }));
        Assert.Equal(["Old", "Recent", "Open"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.OpenAndRecentlyClosed, WindowDays = 30 }));
        Assert.Equal(["Recent", "Open"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.OpenAndRecentlyClosed, Since = fiveDaysAgo }));
        Assert.Equal(["Recent"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly }));
        Assert.Equal(["Old", "Recent"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly, WindowDays = 30 }));
        Assert.Equal(["Recent"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly, Since = fiveDaysAgo }));
        Assert.Equal(["Old", "Recent", "Open"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.All }));
    }

    [Fact]
    public async Task A_window_reaching_past_the_start_of_the_calendar_counts_every_completed_task()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Sketch");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

        Assert.Equal(["Sketch"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly, WindowDays = int.MaxValue }));
        Assert.Equal(["Sketch"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly, Since = DateOnly.MinValue }));
    }

    [Fact]
    public async Task A_since_date_starts_at_midnight_in_the_organisation_time_zone()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        workspace.Server.Clock.Advance(TimeSpan.FromHours(11));
        long before = await mona.QuickAddAsync(project, "Before midnight");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = before, Status = WorkStatus.Done }, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromHours(2));
        long after = await mona.QuickAddAsync(project, "After midnight");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = after, Status = WorkStatus.Done }, Ct);

        string[] names = await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly, Since = new DateOnly(2026, 12, 9) });

        Assert.Equal(["After midnight"], names);
    }

    [Fact]
    public async Task A_view_answers_the_window_it_used_and_a_window_under_one_day_is_refused()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long backlog = await mona.CreateBacklogAsync("Ideas", art);
        DateOnly since = new(2026, 1, 5);

        ProjectDetail byDefault = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog }, Ct);
        ProjectDetail chosen = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog, WindowDays = 30, Since = since }, Ct);

        Assert.Equal([(14, (DateOnly?)null), (30, since)], [(byDefault.WindowDays, byDefault.Since), (chosen.WindowDays, chosen.Since)]);
        Assert.Equal((14, 14), (byDefault.OwnWindowDays, chosen.OwnWindowDays));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidCompletionWindow, () => mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog, WindowDays = 0 }, Ct));
    }

    [Fact]
    public async Task The_window_follows_the_organisation_setting_and_reopening_a_task_clears_its_close_time()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long backlog = await mona.CreateBacklogAsync("Ideas", art);
        long task = await mona.QuickAddAsync(backlog, "Sketch");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromDays(30));

        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromDays(10));

        Assert.Equal(["Sketch"], Names(await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = backlog }, Ct)));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo, false)]
    [InlineData(WorkStatus.InProgress, false)]
    [InlineData(WorkStatus.InReview, false)]
    [InlineData(WorkStatus.AwaitingDecision, false)]
    [InlineData(WorkStatus.Done, true)]
    [InlineData(WorkStatus.Approved, true)]
    [InlineData(WorkStatus.ChangesRequested, false)]
    [InlineData(WorkStatus.ReviewRejected, false)]
    [InlineData(WorkStatus.Rejected, true)]
    public async Task A_status_either_leaves_a_task_open_or_counts_it_as_completed(WorkStatus status, bool isClosed)
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Sketch");

        await workspace.SetStatusDirectlyAsync(task, status);

        Assert.Equal(isClosed ? [] : ["Sketch"], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.Incomplete }));
        Assert.Equal(isClosed ? ["Sketch"] : [], await NamesAsync(mona, new ProjectQuery { ProjectId = project, Filter = TaskFilter.CompletedOnly }));
    }

    [Fact]
    public async Task Moving_between_closed_statuses_keeps_the_time_the_task_was_completed()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long backlog = await mona.CreateBacklogAsync("Ideas", art);
        long task = await mona.QuickAddAsync(backlog, "Sketch");
        await mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);
        workspace.Server.Clock.Advance(TimeSpan.FromDays(20));

        await workspace.SetStatusDirectlyAsync(task, WorkStatus.Approved);

        Assert.Empty(await NamesAsync(mona, new ProjectQuery { ProjectId = backlog }));
    }

    [Fact]
    public async Task Sections_follow_the_tasks_in_no_section_and_list_their_tasks_in_the_order_added()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long design = await mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Design" }, Ct);
        long build = await mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Build" }, Ct);

        await mona.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = build, Name = "Build B" });
        await mona.QuickAddAsync(project, "Loose");
        await mona.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = design, Name = "Design A" });
        await mona.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = build, Name = "Build A" });

        ProjectDetail view = await mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct);
        Assert.Equal(
            [((long?)null, (string?)null, new[] { "Loose" }), (design, "Design", ["Design A"]), (build, "Build", ["Build B", "Build A"])],
            view.Sections.Select(section => (section.Id, section.Name, section.Tasks.Select(task => task.Name).ToArray())));
    }

    [Fact]
    public async Task Blank_names_and_unknown_teams_projects_and_kinds_are_refused()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingProjectName, () => mona.CreateProjectAsync("  ", art));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => mona.CreateProjectAsync("Ideas", TestWorkspace.UNKNOWN_ID));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => mona.Projects.CreateProjectAsync(new NewProjectForm { Name = "Ideas" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProjectKind, () => mona.Projects.CreateProjectAsync(new NewProjectForm { Name = "Ideas", TeamId = art, Kind = (ProjectKind)42 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSectionName,
            () => mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = " " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject,
            () => mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = TestWorkspace.UNKNOWN_ID, Name = "Design" }, Ct));
    }

    private static async Task<string[]> NamesAsync(TestWorkspace.Member member, ProjectQuery query) => Names(await member.Projects.GetProjectAsync(query, Ct));

    private static string[] Names(ProjectDetail view) => view.Sections.SelectMany(section => section.Tasks).Select(task => task.Name).ToArray();

    private static async Task<(bool CanEdit, bool CanDelete)> RightsAsync(TestWorkspace.Member member, long project)
    {
        ProjectSettings settings = await member.Projects.GetProjectSettingsAsync(project, Ct);
        return (settings.CanEdit, settings.CanDelete);
    }
}

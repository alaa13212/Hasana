using Hasana.Application.Capacity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Agents;
using Hasana.Domain.Capacity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using ModelContextProtocol.Client;
using Hasana.Server.Apis.Tests.Extensions;

using static Hasana.Server.Apis.Tests.AgentClientCalls;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class WorkloadTests(PostgresContainer postgres) : WorkloadTestsBase(postgres)
{
    [Fact]
    public async Task The_team_and_the_teams_below_show_their_members_by_week_from_the_current_one()
    {
        await Cast.Workspace.AddPersonToAsync("Guest Gamal", (Cast.ArtId, TeamRole.Guest));

        WorkloadDetail workload = await ReadAsync(Cast.Mona);

        Assert.Equal(("Art", WorkloadQuery.DEFAULT_WEEKS), (workload.Name, workload.WeekStarts.Count));
        Assert.Equal(Enumerable.Range(0, 8).Select(week => Cast.Week.AddDays(7 * week)), workload.WeekStarts);
        Assert.Equal(["Art", "Characters"], workload.Groups.Select(group => group.TeamName));
        Assert.Equal(["Lina Al-Harbi", "Mona Al-Saud"], workload.Groups[0].Members.Select(member => member.Person.Name));
        Assert.Equal(["Sara Al-Noor"], workload.Groups[1].Members.Select(member => member.Person.Name));
        Assert.Equal(SetupForm.DEFAULT_WORK_WEEK, workload.WorkWeek);
    }

    [Fact]
    public async Task Each_team_group_shows_its_own_dated_Intake_tasks_in_the_weeks_shown_above_its_members()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long art = await IntakeTaskOfAsync(Cast.ArtId, new Work("Poster", Cast.Week.AddDays(2)));
        long handed = await IntakeTaskOfAsync(Cast.ArtId, new Work("Banner", Cast.Week.AddDays(9), Project: campaign, By: Cast.Dina));
        long characters = await IntakeTaskOfAsync(Cast.CharactersId, new Work("Hero", Cast.Week.AddDays(3)));
        await IntakeTaskOfAsync(Cast.ArtId, new Work("Later", Cast.Week.AddDays(7 * WorkloadQuery.DEFAULT_WEEKS)));
        long undated = await Cast.Lead.QuickAddAsync(Cast.SpringId, "Undated");
        await Cast.Lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = undated, TeamId = Cast.ArtId }, Ct);
        await TaskOfAsync(Cast.Mona, new Work("Assigned", Cast.Week.AddDays(2)));

        WorkloadDetail workload = await ReadAsync(Cast.Mona);

        Assert.Equal([(art, "Poster", Cast.Week.AddDays(2)), (handed, "Banner", Cast.Week.AddDays(9))],
            workload.Groups[0].Intake!.Tasks.Select(task => (task.TaskId!.Value, task.Name!, task.DueDate)));
        Assert.Equal([(characters, "Hero")], workload.Groups[1].Intake!.Tasks.Select(task => (task.TaskId!.Value, task.Name!)));
        Assert.Equal([WorkloadTaskKind.InView, WorkloadTaskKind.Other], workload.Groups[0].Intake!.Tasks.Select(task => task.Kind));
    }

    [Fact]
    public async Task An_Intake_task_the_reader_may_not_read_stays_off_the_row()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        long task = await Cast.Dina.QuickAddAsync(secret, "Hidden");
        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Cast.Week.AddDays(2)), Ct);
        await Cast.Dina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.ArtId }, Ct);

        WorkloadDetail byMona = await ReadAsync(Cast.Mona);
        WorkloadDetail byLead = await ReadAsync(Cast.Lead);

        Assert.Empty(byMona.Groups[0].Intake!.Tasks);
        Assert.Equal([task], byLead.Groups[0].Intake!.Tasks.Select(shown => shown.TaskId!.Value));
    }

    [Fact]
    public async Task A_member_of_a_team_with_claiming_off_claims_nothing_from_its_Intake()
    {
        WorkloadDetail byMona = await ReadAsync(Cast.Mona);

        Assert.False(byMona.Groups[0].Intake!.Triage.CanClaim);
    }

    [Fact]
    public async Task Each_group_says_whether_the_reader_triages_its_Intake_or_claims_from_it()
    {
        await Cast.Lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsClaimingAllowed = true }, Ct);

        WorkloadDetail byLead = await ReadAsync(Cast.Lead);
        WorkloadDetail byMona = await ReadAsync(Cast.Mona);
        WorkloadDetail bySara = await Workloads(Cast.Sara).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.CharactersId) }, Ct);

        Assert.Equal([new TriageRights(true, false), new TriageRights(true, false)], byLead.Groups.Select(group => group.Intake!.Triage));
        Assert.Equal([new TriageRights(false, true), new TriageRights(false, false)], byMona.Groups.Select(group => group.Intake!.Triage));
        Assert.Equal([new TriageRights(false, false)], bySara.Groups.Select(group => group.Intake!.Triage));
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_a_task_landing_in_the_Intake_of_a_team_below()
    {
        long task = await Cast.Lead.QuickAddAsync(Cast.SpringId, "Hero");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, Cast.ArtId), signal.SignalAsync);

        await Cast.Lead.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, TeamId = Cast.CharactersId }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Another_week_moves_the_range_by_the_week_the_asked_day_falls_in()
    {
        WorkloadDetail workload = await Workloads(Cast.Lead).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), From = Cast.Week.AddDays(-4), Weeks = 2 }, Ct);

        Assert.Equal(WorkloadScope.OfTeam(Cast.ArtId), workload.Scope);
        Assert.Equal([Cast.Week.AddDays(-7), Cast.Week], workload.WeekStarts);
        Assert.Equal(Cast.Week, workload.CurrentWeek);
    }

    [Fact]
    public async Task A_task_counts_once_in_every_week_it_spans_and_an_overdue_one_in_the_weeks_of_its_dates()
    {
        await TaskOfAsync(Cast.Mona, new Work("Three weeks", Cast.Week.AddDays(15), Cast.Week.AddDays(3)));
        await TaskOfAsync(Cast.Mona, new Work("Due only", Cast.Week.AddDays(8)));
        await TaskOfAsync(Cast.Mona, new Work("Overdue", Cast.Week.AddDays(-3)));
        await TaskOfAsync(Cast.Mona, new Work("Long overdue", Cast.Week.AddDays(-9), Cast.Week.AddDays(-10)));
        long undated = await Cast.Lead.QuickAddAsync(Cast.SpringId, "No date");
        await Cast.Lead.AssignAsync(undated, Cast.Mona.Id);
        long done = await TaskOfAsync(Cast.Mona, new Work("Done", Cast.Week.AddDays(2)));
        await Cast.Workspace.SetStatusDirectlyAsync(done, WorkStatus.Done);

        WorkloadMember mona = Member(await ReadAsync(Cast.Lead), Cast.Mona);
        WorkloadMember earlier = Member(await Workloads(Cast.Lead).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), From = Cast.Week.AddDays(-14), Weeks = 2 }, Ct), Cast.Mona);

        Assert.Equal([1m, 2m, 1m, 0m], mona.Weeks.Take(4).Select(week => week.Total));
        Assert.Equal(["Three weeks", "Due only"], mona.Tasks.Select(task => task.Name));
        Assert.Equal(["Long overdue", "Overdue"], earlier.Tasks.Select(task => task.Name));
    }

    [Fact]
    public async Task Work_listed_in_a_project_of_the_team_or_below_is_in_view_and_the_rest_is_other_work()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long rigs = await Cast.Lead.CreateProjectAsync("Rigs", Cast.ArtId);
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Mona.Id, Role = TeamRole.Member }, Ct);
        await TaskOfAsync(Cast.Mona, new Work("Ours", Cast.Week));
        await TaskOfAsync(Cast.Mona, new Work("Theirs", Cast.Week, Project: campaign, By: Cast.Dina));
        await TaskOfAsync(Cast.Mona, new Work("Below", Cast.Week, Project: rigs));
        long listed = await TaskOfAsync(Cast.Mona, new Work("Also ours", Cast.Week, Project: campaign, By: Cast.Dina));
        await Cast.Lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = Cast.SpringId }, Ct);
        long subtask = await Cast.Dina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = listed, Name = "Part of ours" }, Ct);
        await Cast.Dina.AssignAsync(subtask, Cast.Mona.Id);
        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(subtask, Cast.Week), Ct);

        WorkloadMember mona = Member(await ReadAsync(Cast.Lead), Cast.Mona);
        WorkloadMember below = Member(await Workloads(Cast.Sara).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.CharactersId) }, Ct), Cast.Sara);

        Assert.Equal(["Also ours", "Below", "Ours", "Part of ours"], mona.Tasks.Where(task => task.Kind == WorkloadTaskKind.InView).Select(task => task.Name).Order());
        Assert.Equal([("Theirs", "Campaign")], mona.Tasks.Where(task => task.Kind == WorkloadTaskKind.Other).Select(task => (task.Name, task.ProjectName)));
        Assert.Equal("Spring release", mona.Tasks.Single(task => task.Name == "Also ours").ProjectName);
        Assert.Equal((4m, 1m, 0m), (mona.Weeks[0].InView, mona.Weeks[0].Other, mona.Weeks[0].Private));
        Assert.Empty(below.Tasks);
    }

    [Fact]
    public async Task A_listing_in_a_team_project_the_reader_may_not_read_does_not_put_a_task_in_view()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long hidden = await Cast.Sara.CreateProjectAsync("Hidden rigs", (Cast.CharactersId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        long task = await TaskOfAsync(Cast.Sara, new Work("Shared", Cast.Week, Project: campaign, By: Cast.Dina));
        await Cast.Sara.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = hidden }, Ct);

        WorkloadTask seenByMona = Member(await ReadAsync(Cast.Mona), Cast.Sara).Tasks.Single();
        WorkloadTask seenByAdmin = Member(await ReadAsync(Cast.Workspace.Admin), Cast.Sara).Tasks.Single();

        Assert.Equal((task, "Shared", "Campaign", WorkloadTaskKind.Other), (seenByMona.TaskId, seenByMona.Name, seenByMona.ProjectName, seenByMona.Kind));
        Assert.Equal(WorkloadTaskKind.InView, seenByAdmin.Kind);
    }

    [Fact]
    public async Task A_task_the_reader_may_not_read_is_private_work_with_its_dates_and_no_name_or_id()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        await TaskOfAsync(Cast.Sara, new Work("Hush", Cast.Week.AddDays(7), Cast.Week, secret, Cast.Dina));

        WorkloadMember seenByMona = Member(await ReadAsync(Cast.Mona), Cast.Sara);
        WorkloadMember seenBySara = Member(await Workloads(Cast.Sara).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.CharactersId) }, Ct), Cast.Sara);

        Assert.Equal([new WorkloadTask(null, null, null, Cast.Week, Cast.Week.AddDays(7), WorkloadTaskKind.Private)], seenByMona.Tasks);
        Assert.Equal((0m, 0m, 1m), (seenByMona.Weeks[0].InView, seenByMona.Weeks[0].Other, seenByMona.Weeks[0].Private));
        Assert.Equal(("Hush", WorkloadTaskKind.Other), (seenBySara.Tasks[0].Name, seenBySara.Tasks[0].Kind));
    }

    [Fact]
    public async Task Subtasks_and_Milestones_are_each_private_until_the_reader_follows_a_task_above_or_below()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        long parent = await TaskOfAsync(Cast.Sara, new Work("Hush", Cast.Week, Project: secret, By: Cast.Dina));
        long subtask = await Cast.Dina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Part of it" }, Ct);
        await Cast.Dina.AssignAsync(subtask, Cast.Sara.Id);
        await Cast.Dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(subtask, Cast.Week.AddDays(1)), Ct);
        long milestone = await TaskOfAsync(Cast.Sara, new Work("Launch", Cast.Week.AddDays(2), Project: secret, By: Cast.Dina));
        await Cast.Dina.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);

        IReadOnlyList<WorkloadTask> before = Member(await ReadAsync(Cast.Mona), Cast.Sara).Tasks;
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            db.TaskFollowers.Add(new TaskFollower { TaskId = subtask, PersonId = Cast.Mona.Id });
            await db.SaveChangesAsync(Ct);
        }

        IReadOnlyList<WorkloadTask> after = Member(await ReadAsync(Cast.Mona), Cast.Sara).Tasks;

        Assert.Equal(Enumerable.Repeat((WorkloadTaskKind.Private, (string?)null), 3), before.Select(task => (task.Kind, task.Name)));
        Assert.Equal([(WorkloadTaskKind.Other, "Hush"), (WorkloadTaskKind.Other, "Part of it"), (WorkloadTaskKind.Private, null)], after.Select(task => (task.Kind, task.Name)));
    }

    [Fact]
    public async Task A_readable_task_listed_in_no_project_the_reader_may_read_is_other_work_with_no_project()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        long task = await TaskOfAsync(Cast.Sara, new Work("Hush", Cast.Week, Project: secret, By: Cast.Dina));
        await Cast.Dina.Teams.RemoveMemberAsync(Cast.DesignId, Cast.Sara.Id, Ct);

        WorkloadTask seenBySara = Member(await Workloads(Cast.Sara).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.CharactersId) }, Ct), Cast.Sara).Tasks.Single();

        Assert.Equal(new WorkloadTask(task, "Hush", null, Cast.Week, Cast.Week, WorkloadTaskKind.Other), seenBySara);
    }

    [Fact]
    public async Task Each_member_has_their_task_count_capacity_6_until_the_default_or_an_override_says_otherwise()
    {
        Assert.Equal(6m, Member(await ReadAsync(Cast.Lead), Cast.Mona).Capacity);
        IWeeklyCapacityService admin = Cast.Workspace.Server.Api<IWeeklyCapacityService>(Cast.Workspace.Admin.Browser);

        await admin.SetDefaultAsync(new DefaultWeeklyCapacityForm { Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 8 }, Ct);
        await admin.SetOverrideAsync(new MemberWeeklyCapacityForm { PersonId = Cast.Mona.Id, Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 3 }, Ct);
        WorkloadDetail workload = await ReadAsync(Cast.Lead);

        Assert.Equal((3m, 8m), (Member(workload, Cast.Mona).Capacity, Member(workload, Cast.Lead).Capacity));
    }

    [Fact]
    public async Task Members_of_the_team_or_a_team_above_and_admins_open_it_and_others_and_guests_are_refused()
    {
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Guest Gamal", (Cast.ArtId, TeamRole.Guest));

        await ReadAsync(Cast.Workspace.Admin);
        await Workloads(Cast.Mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.CharactersId) }, Ct);
        foreach (TestWorkspace.Member outsider in new[] { Cast.Dina, guest, Cast.Sara })
            await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadNotAllowed, () => ReadAsync(outsider));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Workloads(Cast.Mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(TestWorkspace.UNKNOWN_ID) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, () => ReadAsync(Cast.Mona, WeeklyCapacityMeasure.OfNumber("Hours")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure,
            () => Workloads(Cast.Mona).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), Kind = (WeeklyCapacityMeasureKind)9 }, Ct));
        foreach (WorkloadQuery query in new WorkloadQuery[]
                 {
                     new() { Scope = WorkloadScope.OfTeam(Cast.ArtId), Weeks = 0 },
                     new() { Scope = WorkloadScope.OfTeam(Cast.ArtId), Weeks = WorkloadQuery.MAX_WEEKS + 1 },
                     new() { Scope = WorkloadScope.OfTeam(Cast.ArtId), From = DateOnly.MaxValue },
                     new() { Scope = WorkloadScope.OfTeam(Cast.ArtId), From = DateOnly.MinValue },
                 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWorkloadRange, () => Workloads(Cast.Mona).GetAsync(query, Ct));
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_dates_reassignment_capacity_and_a_new_member_and_of_no_other_teams_work()
    {
        long task = await TaskOfAsync(Cast.Sara, new Work("Rig", Cast.Week));
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, Cast.ArtId), signal.SignalAsync);

        await Cast.Dina.QuickAddAsync(campaign, "Poster");
        await signal.AssertNoneAsync();

        await Cast.Lead.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Cast.Week.AddDays(14)), Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Lead.AssignAsync(task, Cast.Dina.Id);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Workspace.Server.Api<IWeeklyCapacityService>(Cast.Lead.Browser).SetOverrideAsync(
            new MemberWeeklyCapacityForm { PersonId = Cast.Sara.Id, Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 2 }, Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Lead.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.CharactersId, PersonId = Cast.Dina.Id, Role = TeamRole.Member }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task An_outsider_may_not_watch_a_Workload()
    {
        await using HubConnection connection = Cast.Workspace.Server.Connect(Cast.Dina.Browser);
        await connection.StartAsync(Ct);

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Workload, Cast.ArtId), Ct));
    }

    [Fact]
    public async Task A_Read_only_agent_reads_a_team_Workload_over_a_range_of_weeks()
    {
        await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week));
        Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        WorkloadDetail workload = await agent.ReadAsync<WorkloadDetail>("get_workload", new { query = new { scope = new { kind = "Team", id = Cast.ArtId }, weeks = 2 } });

        Assert.Equal(2, workload.WeekStarts.Count);
        Assert.Equal("Sketch", Member(workload, Cast.Mona).Tasks.Single().Name);
    }

    [Fact]
    public async Task A_number_field_is_matched_by_name_across_projects_and_the_first_Home_that_has_it_gives_the_value()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long rigs = await Cast.Lead.CreateProjectAsync("Rigs", Cast.ArtId);
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Mona.Id, Role = TeamRole.Member }, Ct);
        long springHours = await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        long campaignHours = await FieldAsync(Cast.Dina, (campaign, "hours"));
        long ours = await TaskOfAsync(Cast.Mona, new Work("Ours", Cast.Week));
        await SetHoursAsync(Cast.Lead, (ours, springHours, 3));
        long theirs = await TaskOfAsync(Cast.Mona, new Work("Theirs", Cast.Week, Project: campaign, By: Cast.Dina));
        await SetHoursAsync(Cast.Dina, (theirs, campaignHours, 5));
        await Cast.Lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = theirs, ProjectId = Cast.SpringId }, Ct);
        await SetHoursAsync(Cast.Dina, (theirs, springHours, 40));
        long rig = await TaskOfAsync(Cast.Mona, new Work("Rig", Cast.Week, Project: rigs));
        await Cast.Lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = rig, ProjectId = Cast.SpringId }, Ct);
        await SetHoursAsync(Cast.Lead, (rig, springHours, 2));

        WorkloadMember mona = Member(await ReadAsync(Cast.Lead, WeeklyCapacityMeasure.OfNumber("HOURS")), Cast.Mona);

        Assert.Equal([3m, 5m, 2m], new[] { ours, theirs, rig }.Select(id => mona.Tasks.Single(task => task.TaskId == id).Value));
        Assert.Equal((10m, 0m, 0), (mona.Weeks[0].InView, mona.Weeks[0].Other, mona.Weeks[0].Unvalued));

        await Cast.Dina.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = campaignHours, IsListed = false }, Ct);
        WorkloadMember offList = Member(await ReadAsync(Cast.Lead, WeeklyCapacityMeasure.OfNumber("Hours")), Cast.Mona);

        Assert.Equal(40m, offList.Tasks.Single(task => task.TaskId == theirs).Value);
    }

    [Fact]
    public async Task A_number_value_is_spread_evenly_over_the_working_days_the_task_spans()
    {
        long hours = await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        long across = await TaskOfAsync(Cast.Mona, new Work("Across", Cast.Week.AddDays(7), Cast.Week));
        await SetHoursAsync(Cast.Lead, (across, hours, 12));
        long weekend = await TaskOfAsync(Cast.Mona, new Work("Weekend", Cast.Week.AddDays(19), Cast.Week.AddDays(19)));
        await SetHoursAsync(Cast.Lead, (weekend, hours, 4));

        WorkloadMember mona = Member(await ReadAsync(Cast.Lead, WeeklyCapacityMeasure.OfNumber("Hours")), Cast.Mona);

        Assert.Equal([10m, 2m, 4m, 0m], mona.Weeks.Take(4).Select(week => week.Total));
    }

    [Fact]
    public async Task Each_week_counts_the_tasks_with_no_value_for_the_field()
    {
        long hours = await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        long valued = await TaskOfAsync(Cast.Mona, new Work("Valued", Cast.Week));
        await SetHoursAsync(Cast.Lead, (valued, hours, 1));
        await TaskOfAsync(Cast.Mona, new Work("Unvalued", Cast.Week.AddDays(7), Cast.Week));
        await TaskOfAsync(Cast.Mona, new Work("Elsewhere", Cast.Week, Project: await Cast.Lead.CreateProjectAsync("Rigs", Cast.ArtId)));

        WorkloadMember byHours = Member(await ReadAsync(Cast.Lead, WeeklyCapacityMeasure.OfNumber("Hours")), Cast.Mona);
        WorkloadMember byCount = Member(await ReadAsync(Cast.Lead), Cast.Mona);

        Assert.Equal([2, 1, 0], byHours.Weeks.Take(3).Select(week => week.Unvalued));
        Assert.Equal([null, null], byHours.Tasks.Where(task => task.Name != "Valued").Select(task => task.Value));
        Assert.Equal([0, 0], byCount.Weeks.Take(2).Select(week => week.Unvalued));
    }

    [Fact]
    public async Task A_field_name_with_no_default_has_no_capacity_until_the_default_or_an_override_gives_one()
    {
        await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        WeeklyCapacityMeasure measure = WeeklyCapacityMeasure.OfNumber("Hours");
        WorkloadDetail before = await ReadAsync(Cast.Lead, measure);
        IWeeklyCapacityService admin = Cast.Workspace.Server.Api<IWeeklyCapacityService>(Cast.Workspace.Admin.Browser);

        await admin.SetDefaultAsync(new DefaultWeeklyCapacityForm { Kind = WeeklyCapacityMeasureKind.NumberField, FieldName = "Hours", Value = 30 }, Ct);
        await admin.SetOverrideAsync(new MemberWeeklyCapacityForm { PersonId = Cast.Mona.Id, Kind = WeeklyCapacityMeasureKind.NumberField, FieldName = "Hours", Value = 12.5m }, Ct);
        WorkloadDetail after = await ReadAsync(Cast.Lead, measure);

        Assert.True(measure.IsSameAs(before.Measure));
        Assert.Equal((null, null), (Member(before, Cast.Mona).Capacity, Member(before, Cast.Lead).Capacity));
        Assert.Equal((12.5m, 30m), (Member(after, Cast.Mona).Capacity, Member(after, Cast.Lead).Capacity));
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_a_changed_number_value()
    {
        long hours = await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        long task = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, Cast.ArtId), signal.SignalAsync);

        await SetHoursAsync(Cast.Lead, (task, hours, 3));

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_task_the_reader_may_not_read_adds_its_value_to_the_weeks_but_shows_none_to_the_API_or_an_agent()
    {
        long secret = await Cast.Dina.CreateProjectAsync("Secret", (Cast.DesignId, ItemVisibility.Private));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Sara.Id, Role = TeamRole.Member }, Ct);
        long secretHours = await FieldAsync(Cast.Dina, (secret, "Hours"));
        long hush = await TaskOfAsync(Cast.Sara, new Work("Hush", Cast.Week, Project: secret, By: Cast.Dina));
        await SetHoursAsync(Cast.Dina, (hush, secretHours, 7));
        Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        WorkloadMember seen = Member(await ReadAsync(Cast.Mona, WeeklyCapacityMeasure.OfNumber("Hours")), Cast.Sara);
        WorkloadDetail byAgent = await agent.ReadAsync<WorkloadDetail>("get_workload", new { query = new { scope = new { kind = "Team", id = Cast.ArtId }, weeks = 1, kind = "NumberField", fieldName = "Hours" } });

        Assert.Equal([new WorkloadTask(null, null, null, Cast.Week, Cast.Week, WorkloadTaskKind.Private)], seen.Tasks);
        Assert.Equal((7m, 0), (seen.Weeks[0].Private, seen.Weeks[0].Unvalued));
        Assert.Null(Member(byAgent, Cast.Sara).Tasks.Single().Value);
        Assert.Equal(7m, Member(byAgent, Cast.Sara).Weeks[0].Private);
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_a_number_field_renamed_or_taken_off_its_list_in_any_project()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long hours = await FieldAsync(Cast.Dina, (campaign, "Hours"));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, Cast.ArtId), signal.SignalAsync);

        await Cast.Dina.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = hours, Name = "Effort" }, Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await Cast.Dina.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = hours, IsListed = false }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task An_agent_reads_a_Workload_in_a_number_field()
    {
        long hours = await FieldAsync(Cast.Lead, (Cast.SpringId, "Hours"));
        long task = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week));
        await SetHoursAsync(Cast.Lead, (task, hours, 3));
        Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        WorkloadDetail workload = await agent.ReadAsync<WorkloadDetail>("get_workload", new { query = new { scope = new { kind = "Team", id = Cast.ArtId }, weeks = 1, kind = "NumberField", fieldName = "Hours" } });

        Assert.Equal(3m, Member(workload, Cast.Mona).Weeks[0].Total);
    }

    [Fact]
    public async Task A_Duration_field_is_summed_in_hours_by_name_across_projects_apart_from_a_Number_field_of_the_name()
    {
        long campaign = await Cast.Dina.CreateProjectAsync("Campaign", Cast.DesignId);
        long effort = await DurationAsync(Cast.Lead, (Cast.SpringId, "Effort"));
        long campaignEffort = await DurationAsync(Cast.Dina, (campaign, "effort"));
        long number = await FieldAsync(Cast.Lead, (Cast.SpringId, "Points"));
        long sketch = await TaskOfAsync(Cast.Mona, new Work("Sketch", Cast.Week));
        await Cast.Dina.Teams.SetMemberAsync(new MembershipForm { TeamId = Cast.DesignId, PersonId = Cast.Mona.Id, Role = TeamRole.Member }, Ct);
        long poster = await TaskOfAsync(Cast.Mona, new Work("Poster", Cast.Week, Project: campaign, By: Cast.Dina));
        await Cast.Lead.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = sketch, FieldId = effort, Seconds = 5400 }, Ct);
        await Cast.Dina.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = poster, FieldId = campaignEffort, Seconds = 88200 }, Ct);
        await SetHoursAsync(Cast.Lead, (sketch, number, 7));
        await Cast.Workspace.Server.Api<IWeeklyCapacityService>(Cast.Workspace.Admin.Browser)
            .SetDefaultAsync(new DefaultWeeklyCapacityForm { Kind = WeeklyCapacityMeasureKind.DurationField, FieldName = "Effort", Value = 40 }, Ct);

        WorkloadMember mona = Member(await ReadAsync(Cast.Mona, WeeklyCapacityMeasure.OfDuration("EFFORT")), Cast.Mona);

        Assert.Equal((26m, 40m), (mona.Weeks[0].Total, mona.Capacity));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, () => ReadAsync(Cast.Mona, WeeklyCapacityMeasure.OfNumber("Effort")));
    }

    private static WorkloadMember Member(WorkloadDetail workload, TestWorkspace.Member member) =>
        workload.Groups.SelectMany(group => group.Members).Single(row => row.Person.Id == member.Id);

    private IWorkloadService Workloads(TestWorkspace.Member member) => Cast.Workspace.Server.Api<IWorkloadService>(member.Browser);

    private Task<WorkloadDetail> ReadAsync(TestWorkspace.Member member) => Workloads(member).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId) }, Ct);

    private Task<WorkloadDetail> ReadAsync(TestWorkspace.Member member, WeeklyCapacityMeasure measure) =>
        Workloads(member).GetAsync(new WorkloadQuery { Scope = WorkloadScope.OfTeam(Cast.ArtId), Kind = measure.Kind, FieldName = measure.FieldName }, Ct);

    private static Task<long> FieldAsync(TestWorkspace.Member maker, (long ProjectId, string Name) field) =>
        maker.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = CustomFieldKind.Number }, Ct);

    private static Task<long> DurationAsync(TestWorkspace.Member maker, (long ProjectId, string Name) field) =>
        maker.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = CustomFieldKind.Duration }, Ct);

    private static Task SetHoursAsync(TestWorkspace.Member setter, (long TaskId, long FieldId, decimal Number) value) =>
        setter.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = value.TaskId, FieldId = value.FieldId, Number = value.Number }, Ct);
}

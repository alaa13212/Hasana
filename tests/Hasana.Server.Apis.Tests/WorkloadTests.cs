using Hasana.Application.Capacity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Workload;
using Hasana.Domain.Agents;
using Hasana.Domain.Capacity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using ModelContextProtocol.Client;
using Hasana.Server.Apis.Tests.Extensions;

using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

public sealed class WorkloadTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private long _art;
    private long _characters;
    private long _design;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _dina = null!;
    private long _spring;
    private DateOnly _week;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _characters = await _workspace.CreateTeamAsync("Characters", _art);
        _design = await _workspace.CreateTeamAsync("Design");
        _lead = await _workspace.AddPersonToAsync("Lina Al-Harbi", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Al-Noor", (_characters, TeamRole.Member));
        _dina = await _workspace.AddPersonToAsync("Dina Al-Otaibi", (_design, TeamRole.Lead));
        _spring = await _lead.CreateProjectAsync("Spring release", _art);
        _week = (await ReadAsync(_lead)).CurrentWeek;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_team_and_the_teams_below_show_their_members_by_week_from_the_current_one()
    {
        await _workspace.AddPersonToAsync("Guest Gamal", (_art, TeamRole.Guest));

        TeamWorkload workload = await ReadAsync(_mona);

        Assert.Equal(("Art", TeamWorkloadQuery.DEFAULT_WEEKS), (workload.TeamName, workload.WeekStarts.Count));
        Assert.Equal(Enumerable.Range(0, 8).Select(week => _week.AddDays(7 * week)), workload.WeekStarts);
        Assert.Equal(["Art", "Characters"], workload.Groups.Select(group => group.TeamName));
        Assert.Equal(["Lina Al-Harbi", "Mona Al-Saud"], workload.Groups[0].Members.Select(member => member.Person.Name));
        Assert.Equal(["Sara Al-Noor"], workload.Groups[1].Members.Select(member => member.Person.Name));
        Assert.Equal(SetupForm.DEFAULT_WORK_WEEK, workload.WorkWeek);
    }

    [Fact]
    public async Task Another_week_moves_the_range_by_the_week_the_asked_day_falls_in()
    {
        TeamWorkload workload = await Workloads(_lead).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art, From = _week.AddDays(-4), Weeks = 2 }, Ct);

        Assert.Equal(_art, workload.TeamId);
        Assert.Equal([_week.AddDays(-7), _week], workload.WeekStarts);
        Assert.Equal(_week, workload.CurrentWeek);
    }

    [Fact]
    public async Task A_task_counts_once_in_every_week_it_spans_and_an_overdue_one_in_the_weeks_of_its_dates()
    {
        await TaskOfAsync(_mona, new Work("Three weeks", _week.AddDays(15), _week.AddDays(3)));
        await TaskOfAsync(_mona, new Work("Due only", _week.AddDays(8)));
        await TaskOfAsync(_mona, new Work("Overdue", _week.AddDays(-3)));
        await TaskOfAsync(_mona, new Work("Long overdue", _week.AddDays(-9), _week.AddDays(-10)));
        long undated = await _lead.QuickAddAsync(_spring, "No date");
        await _lead.AssignAsync(undated, _mona.Id);
        long done = await TaskOfAsync(_mona, new Work("Done", _week.AddDays(2)));
        await _workspace.SetStatusDirectlyAsync(done, WorkStatus.Done);

        WorkloadMember mona = Member(await ReadAsync(_lead), _mona);
        WorkloadMember earlier = Member(await Workloads(_lead).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art, From = _week.AddDays(-14), Weeks = 2 }, Ct), _mona);

        Assert.Equal([1m, 2m, 1m, 0m], mona.Weeks.Take(4).Select(week => week.Total));
        Assert.Equal(["Three weeks", "Due only"], mona.Tasks.Select(task => task.Name));
        Assert.Equal(["Long overdue", "Overdue"], earlier.Tasks.Select(task => task.Name));
    }

    [Fact]
    public async Task Work_listed_in_a_project_of_the_team_or_below_is_in_view_and_the_rest_is_other_work()
    {
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        long rigs = await _lead.CreateProjectAsync("Rigs", _art);
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        await TaskOfAsync(_mona, new Work("Ours", _week));
        await TaskOfAsync(_mona, new Work("Theirs", _week, Project: campaign, By: _dina));
        await TaskOfAsync(_mona, new Work("Below", _week, Project: rigs));
        long listed = await TaskOfAsync(_mona, new Work("Also ours", _week, Project: campaign, By: _dina));
        await _lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = _spring }, Ct);
        long subtask = await _dina.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = listed, Name = "Part of ours" }, Ct);
        await _dina.AssignAsync(subtask, _mona.Id);
        await _dina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(subtask, _week), Ct);

        WorkloadMember mona = Member(await ReadAsync(_lead), _mona);
        WorkloadMember below = Member(await Workloads(_sara).GetTeamAsync(new TeamWorkloadQuery { TeamId = _characters }, Ct), _sara);

        Assert.Equal(["Also ours", "Below", "Ours", "Part of ours"], mona.Tasks.Where(task => task.Kind == WorkloadTaskKind.InView).Select(task => task.Name).Order());
        Assert.Equal([("Theirs", "Campaign")], mona.Tasks.Where(task => task.Kind == WorkloadTaskKind.Other).Select(task => (task.Name, task.ProjectName)));
        Assert.Equal("Spring release", mona.Tasks.Single(task => task.Name == "Also ours").ProjectName);
        Assert.Equal((4m, 1m, 0m), (mona.Weeks[0].InView, mona.Weeks[0].Other, mona.Weeks[0].Private));
        Assert.Empty(below.Tasks);
    }

    [Fact]
    public async Task A_listing_in_a_team_project_the_reader_may_not_read_does_not_put_a_task_in_view()
    {
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        long hidden = await _sara.CreateProjectAsync("Hidden rigs", (_characters, ProjectVisibility.Private));
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _sara.Id, Role = TeamRole.Member }, Ct);
        long task = await TaskOfAsync(_sara, new Work("Shared", _week, Project: campaign, By: _dina));
        await _sara.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = hidden }, Ct);

        WorkloadTask seenByMona = Member(await ReadAsync(_mona), _sara).Tasks.Single();
        WorkloadTask seenByAdmin = Member(await ReadAsync(_workspace.Admin), _sara).Tasks.Single();

        Assert.Equal((task, "Shared", "Campaign", WorkloadTaskKind.Other), (seenByMona.TaskId, seenByMona.Name, seenByMona.ProjectName, seenByMona.Kind));
        Assert.Equal(WorkloadTaskKind.InView, seenByAdmin.Kind);
    }

    [Fact]
    public async Task A_task_the_reader_may_not_read_is_private_work_with_its_dates_and_no_name_or_id()
    {
        long secret = await _dina.CreateProjectAsync("Secret", (_design, ProjectVisibility.Private));
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _sara.Id, Role = TeamRole.Member }, Ct);
        await TaskOfAsync(_sara, new Work("Hush", _week.AddDays(7), _week, secret, _dina));

        WorkloadMember seenByMona = Member(await ReadAsync(_mona), _sara);
        WorkloadMember seenBySara = Member(await Workloads(_sara).GetTeamAsync(new TeamWorkloadQuery { TeamId = _characters }, Ct), _sara);

        Assert.Equal([new WorkloadTask(null, null, null, _week, _week.AddDays(7), WorkloadTaskKind.Private)], seenByMona.Tasks);
        Assert.Equal((0m, 0m, 1m), (seenByMona.Weeks[0].InView, seenByMona.Weeks[0].Other, seenByMona.Weeks[0].Private));
        Assert.Equal(("Hush", WorkloadTaskKind.Other), (seenBySara.Tasks[0].Name, seenBySara.Tasks[0].Kind));
    }

    [Fact]
    public async Task A_readable_task_listed_in_no_project_the_reader_may_read_is_other_work_with_no_project()
    {
        long secret = await _dina.CreateProjectAsync("Secret", (_design, ProjectVisibility.Private));
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _sara.Id, Role = TeamRole.Member }, Ct);
        long task = await TaskOfAsync(_sara, new Work("Hush", _week, Project: secret, By: _dina));
        await _dina.Teams.RemoveMemberAsync(_design, _sara.Id, Ct);

        WorkloadTask seenBySara = Member(await Workloads(_sara).GetTeamAsync(new TeamWorkloadQuery { TeamId = _characters }, Ct), _sara).Tasks.Single();

        Assert.Equal(new WorkloadTask(task, "Hush", null, _week, _week, WorkloadTaskKind.Other), seenBySara);
    }

    [Fact]
    public async Task Each_member_has_their_task_count_capacity_6_until_the_default_or_an_override_says_otherwise()
    {
        Assert.Equal(6m, Member(await ReadAsync(_lead), _mona).Capacity);
        IWeeklyCapacityService admin = _workspace.Server.Api<IWeeklyCapacityService>(_workspace.Admin.Browser);

        await admin.SetDefaultAsync(new DefaultWeeklyCapacityForm { Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 8 }, Ct);
        await admin.SetOverrideAsync(new MemberWeeklyCapacityForm { PersonId = _mona.Id, Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 3 }, Ct);
        TeamWorkload workload = await ReadAsync(_lead);

        Assert.Equal((3m, 8m), (Member(workload, _mona).Capacity, Member(workload, _lead).Capacity));
    }

    [Fact]
    public async Task Members_of_the_team_or_a_team_above_and_admins_open_it_and_others_and_guests_are_refused()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Guest Gamal", (_art, TeamRole.Guest));

        await ReadAsync(_workspace.Admin);
        await Workloads(_mona).GetTeamAsync(new TeamWorkloadQuery { TeamId = _characters }, Ct);
        foreach (TestWorkspace.Member outsider in new[] { _dina, guest, _sara })
            await TestWorkspace.AssertRefusedAsync(Refusal.WorkloadNotAllowed, () => ReadAsync(outsider));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Workloads(_mona).GetTeamAsync(new TeamWorkloadQuery { TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, () => ReadAsync(_mona, WeeklyCapacityMeasure.OfField("Hours")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure,
            () => Workloads(_mona).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art, Kind = (WeeklyCapacityMeasureKind)9 }, Ct));
        foreach (TeamWorkloadQuery query in new TeamWorkloadQuery[]
                 {
                     new() { TeamId = _art, Weeks = 0 },
                     new() { TeamId = _art, Weeks = TeamWorkloadQuery.MAX_WEEKS + 1 },
                     new() { TeamId = _art, From = DateOnly.MaxValue },
                     new() { TeamId = _art, From = DateOnly.MinValue },
                 })
            await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWorkloadRange, () => Workloads(_mona).GetTeamAsync(query, Ct));
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_dates_reassignment_capacity_and_a_new_member_and_of_no_other_teams_work()
    {
        long task = await TaskOfAsync(_sara, new Work("Rig", _week));
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, _art), signal.SignalAsync);

        await _dina.QuickAddAsync(campaign, "Poster");
        await signal.AssertNoneAsync();

        await _lead.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, _week.AddDays(14)), Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await _lead.AssignAsync(task, _dina.Id);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await _workspace.Server.Api<IWeeklyCapacityService>(_lead.Browser).SetOverrideAsync(
            new MemberWeeklyCapacityForm { PersonId = _sara.Id, Kind = WeeklyCapacityMeasureKind.TaskCount, Value = 2 }, Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await _lead.Teams.SetMemberAsync(new MembershipForm { TeamId = _characters, PersonId = _dina.Id, Role = TeamRole.Member }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task An_outsider_may_not_watch_a_Workload()
    {
        await using HubConnection connection = _workspace.Server.Connect(_dina.Browser);
        await connection.StartAsync(Ct);

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Workload, _art), Ct));
    }

    [Fact]
    public async Task A_Read_only_agent_reads_a_team_Workload_over_a_range_of_weeks()
    {
        await TaskOfAsync(_mona, new Work("Sketch", _week));
        Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        TeamWorkload workload = await agent.ReadAsync<TeamWorkload>("get_workload", new { query = new { teamId = _art, weeks = 2 } });

        Assert.Equal(2, workload.WeekStarts.Count);
        Assert.Equal("Sketch", Member(workload, _mona).Tasks.Single().Name);
    }

    [Fact]
    public async Task A_number_field_is_matched_by_name_across_projects_and_the_first_Home_that_has_it_gives_the_value()
    {
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        long rigs = await _lead.CreateProjectAsync("Rigs", _art);
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        long springHours = await FieldAsync(_lead, (_spring, "Hours"));
        long campaignHours = await FieldAsync(_dina, (campaign, "hours"));
        long ours = await TaskOfAsync(_mona, new Work("Ours", _week));
        await SetHoursAsync(_lead, (ours, springHours, 3));
        long theirs = await TaskOfAsync(_mona, new Work("Theirs", _week, Project: campaign, By: _dina));
        await SetHoursAsync(_dina, (theirs, campaignHours, 5));
        await _lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = theirs, ProjectId = _spring }, Ct);
        await SetHoursAsync(_dina, (theirs, springHours, 40));
        long rig = await TaskOfAsync(_mona, new Work("Rig", _week, Project: rigs));
        await _lead.Homes.AddHomeAsync(new AddHomeForm { TaskId = rig, ProjectId = _spring }, Ct);
        await SetHoursAsync(_lead, (rig, springHours, 2));

        WorkloadMember mona = Member(await ReadAsync(_lead, WeeklyCapacityMeasure.OfField("HOURS")), _mona);

        Assert.Equal([3m, 5m, 2m], new[] { ours, theirs, rig }.Select(id => mona.Tasks.Single(task => task.TaskId == id).Value));
        Assert.Equal((10m, 0m, 0), (mona.Weeks[0].InView, mona.Weeks[0].Other, mona.Weeks[0].Unvalued));

        await _dina.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = campaignHours, IsListed = false }, Ct);
        WorkloadMember offList = Member(await ReadAsync(_lead, WeeklyCapacityMeasure.OfField("Hours")), _mona);

        Assert.Equal(40m, offList.Tasks.Single(task => task.TaskId == theirs).Value);
    }

    [Fact]
    public async Task A_number_value_is_spread_evenly_over_the_working_days_the_task_spans()
    {
        long hours = await FieldAsync(_lead, (_spring, "Hours"));
        long across = await TaskOfAsync(_mona, new Work("Across", _week.AddDays(7), _week));
        await SetHoursAsync(_lead, (across, hours, 12));
        long weekend = await TaskOfAsync(_mona, new Work("Weekend", _week.AddDays(19), _week.AddDays(19)));
        await SetHoursAsync(_lead, (weekend, hours, 4));

        WorkloadMember mona = Member(await ReadAsync(_lead, WeeklyCapacityMeasure.OfField("Hours")), _mona);

        Assert.Equal([10m, 2m, 4m, 0m], mona.Weeks.Take(4).Select(week => week.Total));
    }

    [Fact]
    public async Task Each_week_counts_the_tasks_with_no_value_for_the_field()
    {
        long hours = await FieldAsync(_lead, (_spring, "Hours"));
        long valued = await TaskOfAsync(_mona, new Work("Valued", _week));
        await SetHoursAsync(_lead, (valued, hours, 1));
        await TaskOfAsync(_mona, new Work("Unvalued", _week.AddDays(7), _week));
        await TaskOfAsync(_mona, new Work("Elsewhere", _week, Project: await _lead.CreateProjectAsync("Rigs", _art)));

        WorkloadMember byHours = Member(await ReadAsync(_lead, WeeklyCapacityMeasure.OfField("Hours")), _mona);
        WorkloadMember byCount = Member(await ReadAsync(_lead), _mona);

        Assert.Equal([2, 1, 0], byHours.Weeks.Take(3).Select(week => week.Unvalued));
        Assert.Equal([null, null], byHours.Tasks.Where(task => task.Name != "Valued").Select(task => task.Value));
        Assert.Equal([0, 0], byCount.Weeks.Take(2).Select(week => week.Unvalued));
    }

    [Fact]
    public async Task A_field_name_with_no_default_has_no_capacity_until_the_default_or_an_override_gives_one()
    {
        await FieldAsync(_lead, (_spring, "Hours"));
        WeeklyCapacityMeasure measure = WeeklyCapacityMeasure.OfField("Hours");
        TeamWorkload before = await ReadAsync(_lead, measure);
        IWeeklyCapacityService admin = _workspace.Server.Api<IWeeklyCapacityService>(_workspace.Admin.Browser);

        await admin.SetDefaultAsync(new DefaultWeeklyCapacityForm { Kind = WeeklyCapacityMeasureKind.NumberField, FieldName = "Hours", Value = 30 }, Ct);
        await admin.SetOverrideAsync(new MemberWeeklyCapacityForm { PersonId = _mona.Id, Kind = WeeklyCapacityMeasureKind.NumberField, FieldName = "Hours", Value = 12.5m }, Ct);
        TeamWorkload after = await ReadAsync(_lead, measure);

        Assert.True(measure.IsSameAs(before.Measure));
        Assert.Equal((null, null), (Member(before, _mona).Capacity, Member(before, _lead).Capacity));
        Assert.Equal((12.5m, 30m), (Member(after, _mona).Capacity, Member(after, _lead).Capacity));
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_a_changed_number_value()
    {
        long hours = await FieldAsync(_lead, (_spring, "Hours"));
        long task = await TaskOfAsync(_mona, new Work("Sketch", _week));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, _art), signal.SignalAsync);

        await SetHoursAsync(_lead, (task, hours, 3));

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_task_the_reader_may_not_read_adds_its_value_to_the_weeks_but_shows_none_to_the_API_or_an_agent()
    {
        long secret = await _dina.CreateProjectAsync("Secret", (_design, ProjectVisibility.Private));
        await _dina.Teams.SetMemberAsync(new MembershipForm { TeamId = _design, PersonId = _sara.Id, Role = TeamRole.Member }, Ct);
        long secretHours = await FieldAsync(_dina, (secret, "Hours"));
        long hush = await TaskOfAsync(_sara, new Work("Hush", _week, Project: secret, By: _dina));
        await SetHoursAsync(_dina, (hush, secretHours, 7));
        Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        WorkloadMember seen = Member(await ReadAsync(_mona, WeeklyCapacityMeasure.OfField("Hours")), _sara);
        TeamWorkload byAgent = await agent.ReadAsync<TeamWorkload>("get_workload", new { query = new { teamId = _art, weeks = 1, kind = "NumberField", fieldName = "Hours" } });

        Assert.Equal([new WorkloadTask(null, null, null, _week, _week, WorkloadTaskKind.Private)], seen.Tasks);
        Assert.Equal((7m, 0), (seen.Weeks[0].Private, seen.Weeks[0].Unvalued));
        Assert.Null(Member(byAgent, _sara).Tasks.Single().Value);
        Assert.Equal(7m, Member(byAgent, _sara).Weeks[0].Private);
    }

    [Fact]
    public async Task A_watched_Workload_hears_of_a_number_field_renamed_or_taken_off_its_list_in_any_project()
    {
        long campaign = await _dina.CreateProjectAsync("Campaign", _design);
        long hours = await FieldAsync(_dina, (campaign, "Hours"));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, _art), signal.SignalAsync);

        await _dina.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = hours, Name = "Effort" }, Ct);
        await signal.WaitAsync();
        await signal.DrainAsync();

        await _dina.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = hours, IsListed = false }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task An_agent_reads_a_Workload_in_a_number_field()
    {
        long hours = await FieldAsync(_lead, (_spring, "Hours"));
        long task = await TaskOfAsync(_mona, new Work("Sketch", _week));
        await SetHoursAsync(_lead, (task, hours, 3));
        Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadOnly);
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        TeamWorkload workload = await agent.ReadAsync<TeamWorkload>("get_workload", new { query = new { teamId = _art, weeks = 1, kind = "NumberField", fieldName = "Hours" } });

        Assert.Equal(3m, Member(workload, _mona).Weeks[0].Total);
    }

    private static WorkloadMember Member(TeamWorkload workload, TestWorkspace.Member member) =>
        workload.Groups.SelectMany(group => group.Members).Single(row => row.Person.Id == member.Id);

    private IWorkloadService Workloads(TestWorkspace.Member member) => _workspace.Server.Api<IWorkloadService>(member.Browser);

    private Task<TeamWorkload> ReadAsync(TestWorkspace.Member member) => Workloads(member).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art }, Ct);

    private Task<TeamWorkload> ReadAsync(TestWorkspace.Member member, WeeklyCapacityMeasure measure) =>
        Workloads(member).GetTeamAsync(new TeamWorkloadQuery { TeamId = _art, Kind = measure.Kind, FieldName = measure.FieldName }, Ct);

    private static Task<long> FieldAsync(TestWorkspace.Member maker, (long ProjectId, string Name) field) =>
        maker.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = CustomFieldKind.Number }, Ct);

    private static Task SetHoursAsync(TestWorkspace.Member setter, (long TaskId, long FieldId, decimal Number) value) =>
        setter.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = value.TaskId, FieldId = value.FieldId, Number = value.Number }, Ct);

    private async Task<long> TaskOfAsync(TestWorkspace.Member assignee, Work work)
    {
        TestWorkspace.Member maker = work.By ?? _lead;
        long task = await maker.QuickAddAsync(work.Project ?? _spring, work.Name);
        await maker.AssignAsync(task, assignee.Id);
        await maker.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, work.Due), Ct);
        if (work.Start is { } start)
            await maker.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(task, start), Ct);

        return task;
    }

    private sealed record Work(string Name, DateOnly Due, DateOnly? Start = null, long? Project = null, TestWorkspace.Member? By = null);
}

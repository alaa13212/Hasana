using Hasana.Application.Capacity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Capacity;
using Hasana.Domain.Organisations;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

public sealed class WeeklyCapacityTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private IWeeklyCapacityService _admin = null!;
    private long _art;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _saad = null!;
    private long _spring;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _admin = Capacity(_workspace.Admin);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _saad = await _workspace.AddPersonToAsync("Saad Al-Qahtani", (_art, TeamRole.Lead));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Task_count_defaults_to_6_a_week_and_a_Number_field_name_has_no_capacity_until_one_is_set()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);

        IReadOnlyList<WeeklyCapacityLine> lines = await Capacity(_mona).GetDefaultsAsync(Ct);

        Assert.Equal([(WeeklyCapacityMeasure.TASK_COUNT, (decimal?)6m), (WeeklyCapacityMeasure.OfNumber("Story points"), null)], lines.Select(line => (line.Measure, line.Default)));
    }

    [Fact]
    public async Task Each_Number_and_Duration_field_name_is_offered_once_a_kind_whatever_the_project_or_case_and_text_and_dropdown_fields_are_not()
    {
        long summer = await _mona.CreateProjectAsync("Summer release", _art);
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "story points"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "Hours"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "Notes"), CustomFieldKind.Text);
        await CreateFieldAsync((_spring, "hours"), CustomFieldKind.Duration);
        await CreateFieldAsync((summer, "Ship by"), CustomFieldKind.Date);

        IReadOnlyList<WeeklyCapacityLine> lines = await _admin.GetDefaultsAsync(Ct);

        Assert.Equal([WeeklyCapacityMeasure.TASK_COUNT, WeeklyCapacityMeasure.OfNumber("Hours"), WeeklyCapacityMeasure.OfDuration("hours"), WeeklyCapacityMeasure.OfNumber("Story points")],
            lines.Select(line => line.Measure).OrderBy(measure => measure.FieldName, StringComparer.OrdinalIgnoreCase).ThenBy(measure => measure.Kind));
    }

    [Fact]
    public async Task A_workspace_admin_sets_the_defaults_and_every_member_reads_them_under_the_override_that_applies()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await SetDefaultAsync(WeeklyCapacityMeasure.TASK_COUNT, 8m);
        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("story POINTS"), 12.5m);
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 3m)), Ct);

        IReadOnlyList<MemberWeeklyCapacities> read = await Capacity(_saad).GetForWorkspaceAsync(Ct);

        MemberWeeklyCapacities mona = Assert.Single(read, capacities => capacities.PersonId == _mona.Id);
        MemberWeeklyCapacities saad = Assert.Single(read, capacities => capacities.PersonId == _saad.Id);
        Assert.Equal([(WeeklyCapacityMeasure.TASK_COUNT, (decimal?)8m, (decimal?)3m, (decimal?)3m), (WeeklyCapacityMeasure.OfNumber("Story points"), 12.5m, null, 12.5m)],
            mona.Lines.Select(line => (line.Measure, line.Default, line.Override, line.Effective)));
        Assert.Equal([8m, 12.5m], saad.Lines.Select(line => line.Effective));
    }

    [Fact]
    public async Task A_default_may_be_zero_a_field_default_is_cleared_and_a_member_without_one_has_no_capacity()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("Story points"), 0m);

        Assert.Equal(0m, (await _admin.GetDefaultsAsync(Ct)).Single(line => line.Measure.FieldName == "Story points").Default);

        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("Story points"), null);

        MemberWeeklyCapacities mona = await ReadAsync(_mona);
        Assert.Null(mona.Lines.Single(line => line.Measure.FieldName == "Story points").Effective);
    }

    [Fact]
    public async Task Only_a_workspace_admin_sets_a_default()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Capacity(_saad).SetDefaultAsync(DefaultOf(WeeklyCapacityMeasure.TASK_COUNT, 9m), Ct));

        Assert.Equal(6m, (await _admin.GetDefaultsAsync(Ct)).Single().Default);
    }

    [Fact]
    public async Task A_default_is_a_number_from_0_whole_for_tasks_that_names_a_measure_of_the_workspace_and_task_count_is_never_cleared()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await CreateFieldAsync((_spring, "Notes"), CustomFieldKind.Text);

        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (WeeklyCapacityMeasure.TASK_COUNT, -1m));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (WeeklyCapacityMeasure.TASK_COUNT, 2.5m));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (WeeklyCapacityMeasure.TASK_COUNT, null));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (WeeklyCapacityMeasure.OfNumber("Story points"), -0.5m));
        await AssertDefaultRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, (WeeklyCapacityMeasure.OfNumber("Notes"), 4m));
        await AssertDefaultRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, (WeeklyCapacityMeasure.OfNumber("Hours"), 4m));

        Assert.Equal([6m], (await _admin.GetDefaultsAsync(Ct)).Select(line => line.Default!.Value).Take(1));
    }

    [Fact]
    public async Task A_workspace_admin_a_lead_of_a_team_the_member_is_in_and_a_lead_of_a_team_above_it_override_a_members_capacity()
    {
        long characters = await _workspace.CreateTeamAsync("Characters", _art);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Al-Noor", (characters, TeamRole.Member));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = sara.Id, Role = TeamRole.Member }, Ct);

        await Capacity(_saad).SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 4m)), Ct);
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 5m)), Ct);
        await Capacity(_saad).SetOverrideAsync(Override(sara.Id, (WeeklyCapacityMeasure.TASK_COUNT, 2m)), Ct);

        Assert.Equal([5m, 2m], new[] { _mona, sara }.Select(member => ReadAsync(member).Result.Lines[0].Override!.Value));
    }

    [Fact]
    public async Task A_member_a_lead_of_another_team_and_the_member_themself_may_not_override_a_capacity()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member dina = await _workspace.AddPersonToAsync("Dina Al-Harbi", (design, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Dara Al-Otaibi", (_art, TeamRole.Dispatcher));

        foreach (TestWorkspace.Member caller in new[] { dina, dispatcher, _mona })
            await TestWorkspace.AssertRefusedAsync(Refusal.WeeklyCapacityChangeNotAllowed, () => Capacity(caller).SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 1m)), Ct));

        Assert.Null((await ReadAsync(_mona)).Lines[0].Override);
    }

    [Fact]
    public async Task Clearing_an_override_returns_the_member_to_the_default_and_a_field_override_works_without_a_default()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 3m)), Ct);
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.OfNumber("Story points"), 7.5m)), Ct);

        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, null)), Ct);

        MemberWeeklyCapacities mona = await ReadAsync(_mona);
        Assert.Equal([6m, 7.5m], mona.Lines.Select(line => line.Effective!.Value));
    }

    [Fact]
    public async Task An_override_is_refused_for_an_unknown_person_a_bad_number_or_an_unknown_measure()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _admin.SetOverrideAsync(Override(TestWorkspace.UNKNOWN_ID, (WeeklyCapacityMeasure.TASK_COUNT, 1m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWeeklyCapacity, () => _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, -1m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWeeklyCapacity, () => _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 1.5m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownWeeklyCapacityMeasure, () => _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.OfNumber("Hours"), 1m)), Ct));
    }

    [Fact]
    public async Task Setting_and_clearing_a_default_is_listed_with_its_measure_and_both_values_and_the_same_value_again_is_not()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);

        await SetDefaultAsync(WeeklyCapacityMeasure.TASK_COUNT, 6m);
        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("Story points"), null);
        await SetDefaultAsync(WeeklyCapacityMeasure.TASK_COUNT, 9m);
        await SetDefaultAsync(WeeklyCapacityMeasure.TASK_COUNT, 9.0m);
        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("story POINTS"), 12.5m);
        await SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("Story points"), null);

        IReadOnlyList<SettingChange> changes = await ReadChangesAsync();
        Assert.All(changes, change => Assert.Equal(OrganisationSetting.WeeklyCapacity, change.Setting));
        Assert.Equal([" 6 > 9", "Story points > Story points 12.5", "Story points 12.5 > Story points"], changes.Reverse().Select(change => $"{string.Join(' ', change.From)} > {string.Join(' ', change.To)}".Replace(">  9", "> 9")));
    }

    [Fact]
    public async Task Admins_who_set_one_default_at_once_each_find_the_other_ones_value_in_the_change_list()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);

        await Task.WhenAll(Enumerable.Range(1, 6).Select(value => SetDefaultAsync(WeeklyCapacityMeasure.OfNumber("Story points"), value)));

        List<SettingChange> changes = (await ReadChangesAsync()).ToList();
        Assert.Equal(6, changes.Count);
        Assert.Equal(changes.Select(change => change.To.Skip(1).SingleOrDefault()).Order(), Enumerable.Range(1, 6).Select(value => $"{value}"));
        Assert.Equal(6, changes.Select(change => change.From.Skip(1).SingleOrDefault()).Distinct().Count());
    }

    [Fact]
    public async Task Overrides_are_listed_nowhere_and_neither_they_nor_defaults_tell_anybody()
    {
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, 3m)), Ct);
        Assert.Empty(await ReadChangesAsync());
        await SetDefaultAsync(WeeklyCapacityMeasure.TASK_COUNT, 8m);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await db.InboxItems.Where(item => item.RecipientId == _mona.Id).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_agent_has_no_tool_for_Weekly_capacity_and_its_token_opens_no_web_API_to_read_or_change_it()
    {
        Connected agent = await _workspace.Server.Agents.ConnectAsync(_workspace.Admin.Browser);
        await using McpClient client = await _workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: Ct);

        Assert.DoesNotContain(tools, tool => tool.Name.Contains("capacity", StringComparison.OrdinalIgnoreCase));
        foreach (string call in new[] { "SetOverride", "SetDefault", "GetDefaults", "GetForWorkspace" })
            Assert.Equal(System.Net.HttpStatusCode.Unauthorized, (await bearer.PostAsJsonAsync($"/api/app/WeeklyCapacityService/{call}", new { }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_team_reads_the_capacity_of_its_active_members_only()
    {
        TestWorkspace.Member gone = await _workspace.AddPersonToAsync("Gone Al-Saud", (_art, TeamRole.Member));
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(gone.Id, Ct);

        IReadOnlyList<MemberWeeklyCapacities> team = await Capacity(_mona).GetForTeamAsync(_art, Ct);
        IReadOnlyList<MemberWeeklyCapacities> workspace = await Capacity(_mona).GetForWorkspaceAsync(Ct);

        Assert.Equal([_mona.Id, _saad.Id], team.Select(capacities => capacities.PersonId));
        Assert.DoesNotContain(workspace, capacities => capacities.PersonId == gone.Id);
        Assert.Empty(await Capacity(_mona).GetForTeamAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_deactivated_persons_capacity_is_not_overridden()
    {
        TestWorkspace.Member gone = await _workspace.AddPersonToAsync("Gone Al-Saud", (_art, TeamRole.Member));
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(gone.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => _admin.SetOverrideAsync(Override(gone.Id, (WeeklyCapacityMeasure.TASK_COUNT, 2m)), Ct));
    }

    [Fact]
    public async Task A_capacity_above_the_largest_is_refused_and_the_largest_is_kept()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        decimal tooMuch = WeeklyCapacityMeasure.MAX_VALUE + 1m;

        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (WeeklyCapacityMeasure.OfNumber("Story points"), tooMuch));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWeeklyCapacity, () => _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.TASK_COUNT, tooMuch)), Ct));
        await _admin.SetOverrideAsync(Override(_mona.Id, (WeeklyCapacityMeasure.OfNumber("Story points"), WeeklyCapacityMeasure.MAX_VALUE)), Ct);

        Assert.Equal(WeeklyCapacityMeasure.MAX_VALUE, (await ReadAsync(_mona)).Lines[1].Override);
    }

    private Task<IReadOnlyList<SettingChange>> ReadChangesAsync() => _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser).GetChangesAsync(Ct);

    private async Task<MemberWeeklyCapacities> ReadAsync(TestWorkspace.Member member) =>
        Assert.Single(await _admin.GetForWorkspaceAsync(Ct), capacities => capacities.PersonId == member.Id);

    private IWeeklyCapacityService Capacity(TestWorkspace.Member member) => _workspace.Server.Api<IWeeklyCapacityService>(member.Browser);

    private Task CreateFieldAsync((long ProjectId, string Name) field, CustomFieldKind kind) =>
        _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = kind }, Ct);

    private static DefaultWeeklyCapacityForm DefaultOf(WeeklyCapacityMeasure measure, decimal? value) =>
        new() { Kind = measure.Kind, FieldName = measure.FieldName, Value = value };

    private static MemberWeeklyCapacityForm Override(long personId, (WeeklyCapacityMeasure Measure, decimal? Value) capacity) =>
        new() { PersonId = personId, Kind = capacity.Measure.Kind, FieldName = capacity.Measure.FieldName, Value = capacity.Value };

    private Task SetDefaultAsync(WeeklyCapacityMeasure measure, decimal? value) => _admin.SetDefaultAsync(DefaultOf(measure, value), Ct);

    private Task AssertDefaultRefusedAsync(Refusal expected, (WeeklyCapacityMeasure Measure, decimal? Value) capacity) =>
        TestWorkspace.AssertRefusedAsync(expected, () => SetDefaultAsync(capacity.Measure, capacity.Value));
}

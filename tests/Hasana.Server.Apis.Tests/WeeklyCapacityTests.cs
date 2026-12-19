using Hasana.Application.Capacity;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Capacity;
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
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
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

        IReadOnlyList<CapacityLine> lines = await Capacity(_mona).GetDefaultsAsync(Ct);

        Assert.Equal([(CapacityMeasure.TASK_COUNT, (decimal?)6m), (CapacityMeasure.OfField("Story points"), null)], lines.Select(line => (line.Measure, line.Default)));
    }

    [Fact]
    public async Task Each_Number_field_name_is_offered_once_whatever_the_project_or_case_and_text_and_dropdown_fields_are_not()
    {
        long summer = await _mona.CreateProjectAsync("Summer release", _art);
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "story points"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "Hours"), CustomFieldKind.Number);
        await CreateFieldAsync((summer, "Notes"), CustomFieldKind.Text);

        IReadOnlyList<CapacityLine> lines = await _admin.GetDefaultsAsync(Ct);

        Assert.Equal(["", "Hours", "Story points"], lines.Select(line => line.Measure.FieldName));
    }

    [Fact]
    public async Task A_workspace_admin_sets_the_defaults_and_every_member_reads_them_under_the_override_that_applies()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await SetDefaultAsync(CapacityMeasure.TASK_COUNT, 8m);
        await SetDefaultAsync(CapacityMeasure.OfField("story POINTS"), 12.5m);
        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 3m)), Ct);

        IReadOnlyList<MemberCapacities> read = await Capacity(_saad).GetForPeopleAsync([_mona.Id, _saad.Id], Ct);

        MemberCapacities mona = Assert.Single(read, capacities => capacities.PersonId == _mona.Id);
        MemberCapacities saad = Assert.Single(read, capacities => capacities.PersonId == _saad.Id);
        Assert.Equal([(CapacityMeasure.TASK_COUNT, (decimal?)8m, (decimal?)3m, (decimal?)3m), (CapacityMeasure.OfField("Story points"), 12.5m, null, 12.5m)],
            mona.Lines.Select(line => (line.Measure, line.Default, line.Override, line.Effective)));
        Assert.Equal([8m, 12.5m], saad.Lines.Select(line => line.Effective));
    }

    [Fact]
    public async Task A_default_may_be_zero_a_field_default_is_cleared_and_a_member_without_one_has_no_capacity()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await SetDefaultAsync(CapacityMeasure.OfField("Story points"), 0m);

        Assert.Equal(0m, (await _admin.GetDefaultsAsync(Ct)).Single(line => line.Measure.FieldName == "Story points").Default);

        await SetDefaultAsync(CapacityMeasure.OfField("Story points"), null);

        MemberCapacities mona = Assert.Single(await _admin.GetForPeopleAsync([_mona.Id], Ct));
        Assert.Null(mona.Lines.Single(line => line.Measure.FieldName == "Story points").Effective);
    }

    [Fact]
    public async Task Only_a_workspace_admin_sets_a_default()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Capacity(_saad).SetDefaultAsync(DefaultOf(CapacityMeasure.TASK_COUNT, 9m), Ct));

        Assert.Equal(6m, (await _admin.GetDefaultsAsync(Ct)).Single().Default);
    }

    [Fact]
    public async Task A_default_is_a_number_from_0_whole_for_tasks_that_names_a_measure_of_the_workspace_and_task_count_is_never_cleared()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await CreateFieldAsync((_spring, "Notes"), CustomFieldKind.Text);

        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (CapacityMeasure.TASK_COUNT, -1m));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (CapacityMeasure.TASK_COUNT, 2.5m));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (CapacityMeasure.TASK_COUNT, null));
        await AssertDefaultRefusedAsync(Refusal.InvalidWeeklyCapacity, (CapacityMeasure.OfField("Story points"), -0.5m));
        await AssertDefaultRefusedAsync(Refusal.UnknownCapacityMeasure, (CapacityMeasure.OfField("Notes"), 4m));
        await AssertDefaultRefusedAsync(Refusal.UnknownCapacityMeasure, (CapacityMeasure.OfField("Hours"), 4m));

        Assert.Equal([6m], (await _admin.GetDefaultsAsync(Ct)).Select(line => line.Default!.Value).Take(1));
    }

    [Fact]
    public async Task A_workspace_admin_a_lead_of_a_team_the_member_is_in_and_a_lead_of_a_team_above_it_override_a_members_capacity()
    {
        long characters = await _workspace.CreateTeamAsync("Characters", _art);
        TestWorkspace.Member sara = await _workspace.AddPersonToAsync("Sara Al-Noor", (characters, TeamRole.Member));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = sara.Id, Role = TeamRole.Member }, Ct);

        await Capacity(_saad).SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 4m)), Ct);
        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 5m)), Ct);
        await Capacity(_saad).SetOverrideAsync(Override(sara.Id, (CapacityMeasure.TASK_COUNT, 2m)), Ct);

        Assert.Equal([5m, 2m], (await _admin.GetForPeopleAsync([_mona.Id, sara.Id], Ct)).OrderBy(capacities => capacities.PersonId == sara.Id).Select(capacities => capacities.Lines[0].Override!.Value));
    }

    [Fact]
    public async Task A_member_a_lead_of_another_team_and_the_member_themself_may_not_override_a_capacity()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member dina = await _workspace.AddPersonToAsync("Dina Al-Harbi", (design, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Dara Al-Otaibi", (_art, TeamRole.Dispatcher));

        foreach (TestWorkspace.Member caller in new[] { dina, dispatcher, _mona })
            await TestWorkspace.AssertRefusedAsync(Refusal.CapacityChangeNotAllowed, () => Capacity(caller).SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 1m)), Ct));

        Assert.Null(Assert.Single(await _admin.GetForPeopleAsync([_mona.Id], Ct)).Lines[0].Override);
    }

    [Fact]
    public async Task Clearing_an_override_returns_the_member_to_the_default_and_a_field_override_works_without_a_default()
    {
        await CreateFieldAsync((_spring, "Story points"), CustomFieldKind.Number);
        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 3m)), Ct);
        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.OfField("Story points"), 7.5m)), Ct);

        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, null)), Ct);

        MemberCapacities mona = Assert.Single(await _admin.GetForPeopleAsync([_mona.Id], Ct));
        Assert.Equal([6m, 7.5m], mona.Lines.Select(line => line.Effective!.Value));
    }

    [Fact]
    public async Task An_override_is_refused_for_an_unknown_person_a_bad_number_or_an_unknown_measure()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => _admin.SetOverrideAsync(Override(TestWorkspace.UNKNOWN_ID, (CapacityMeasure.TASK_COUNT, 1m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWeeklyCapacity, () => _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, -1m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidWeeklyCapacity, () => _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 1.5m)), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownCapacityMeasure, () => _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.OfField("Hours"), 1m)), Ct));
    }

    [Fact]
    public async Task Overrides_and_defaults_are_listed_nowhere_and_tell_nobody()
    {
        await _admin.SetOverrideAsync(Override(_mona.Id, (CapacityMeasure.TASK_COUNT, 3m)), Ct);
        await SetDefaultAsync(CapacityMeasure.TASK_COUNT, 8m);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser).GetChangesAsync(Ct));
        Assert.Empty(await db.InboxItems.Where(item => item.RecipientId == _mona.Id).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_agent_has_no_tool_for_Weekly_capacity_and_its_token_opens_no_web_API()
    {
        Connected agent = await _workspace.Server.Agents.ConnectAsync(_workspace.Admin.Browser);
        await using McpClient client = await _workspace.Server.Agents.OpenMcpAsync(agent.AccessToken);
        HttpClient bearer = _workspace.Server.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new("Bearer", agent.AccessToken);

        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: Ct);
        HttpResponseMessage call = await bearer.PostAsJsonAsync("/api/v1/WeeklyCapacityService/SetOverride", new { }, Ct);

        Assert.DoesNotContain(tools, tool => tool.Name.Contains("capacity", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, call.StatusCode);
    }

    private IWeeklyCapacityService Capacity(TestWorkspace.Member member) => _workspace.Server.Api<IWeeklyCapacityService>(member.Browser);

    private Task CreateFieldAsync((long ProjectId, string Name) field, CustomFieldKind kind) =>
        _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = kind }, Ct);

    private static DefaultCapacityForm DefaultOf(CapacityMeasure measure, decimal? value) =>
        new() { Kind = measure.Kind, FieldName = measure.FieldName, Value = value };

    private static MemberCapacityForm Override(long personId, (CapacityMeasure Measure, decimal? Value) capacity) =>
        new() { PersonId = personId, Kind = capacity.Measure.Kind, FieldName = capacity.Measure.FieldName, Value = capacity.Value };

    private Task SetDefaultAsync(CapacityMeasure measure, decimal? value) => _admin.SetDefaultAsync(DefaultOf(measure, value), Ct);

    private Task AssertDefaultRefusedAsync(Refusal expected, (CapacityMeasure Measure, decimal? Value) capacity) =>
        TestWorkspace.AssertRefusedAsync(expected, () => SetDefaultAsync(capacity.Measure, capacity.Value));
}

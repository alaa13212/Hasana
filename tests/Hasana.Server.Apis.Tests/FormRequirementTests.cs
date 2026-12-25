using Hasana.Application.Activity;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Agents;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who may assign the Art team a task while it takes work only through its Forms. Huda leads the Store team, outside it.</summary>
public sealed class FormRequirementTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private FormCast _forms = null!;
    private TestWorkspace.Member _huda = null!;
    private long _storeId;
    private long _shopId;
    private long _task;
    private long _form;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, new DateOnly(2026, 12, 14));
        _forms = new FormCast(_cast);
        _storeId = await _cast.Workspace.CreateTeamAsync("Store");
        _huda = await _cast.Workspace.AddPersonToAsync("Huda Karim", (_storeId, TeamRole.Lead));
        _shopId = await _huda.CreateProjectAsync("Shop", _storeId);
        _task = await _huda.QuickAddAsync(_shopId, "Poster for the window");
        _form = await _forms.OpenAsync();
        await OfferAsync(true);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task It_is_off_at_first_and_the_lead_or_a_lead_above_turns_it_on_for_that_team_alone()
    {
        long posters = await _cast.Workspace.CreateTeamAsync("Posters", _cast.ArtId);
        Assert.False((await _huda.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).IsFormRequired);

        foreach (TestWorkspace.Member denied in new[] { _cast.Dina, _cast.Mona, _huda })
            await TestWorkspace.AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed, () => RequireAsync(true, denied));

        await RequireAsync(true, _cast.Lina);
        await RequireAsync(false, _cast.Sami);

        TeamPolicies policies = await _huda.Teams.GetPoliciesAsync(_cast.ArtId, Ct);
        Assert.Equal([("False", "Sami Nasser"), ("True", "Lina Farouk")],
            policies.Changes.Where(change => change.Policy == TeamPolicy.FormRequirement).Select(change => (change.To.Single(), change.ChangedBy)));
        await RequireAsync(true);
        Assert.False((await _huda.Teams.GetPoliciesAsync(posters, Ct)).IsFormRequired);
    }

    [Fact]
    public async Task Someone_outside_the_team_is_refused_with_its_forms_until_they_fill_one_in()
    {
        Assert.False(Assert.Single(await OfferedAsync(_huda)).IsRequired);
        await RequireAsync(true);

        FormRequiredException refused = await Assert.ThrowsAsync<FormRequiredException>(() => _huda.AssignTeamAsync(_task, _cast.ArtId));
        FormRequiredException suggesting = await Assert.ThrowsAsync<FormRequiredException>(() => _huda.AssignAsync(_task, _cast.Mona.Id));

        Assert.Equal(Refusal.FormRequired, refused.Reason);
        Assert.Equal([_form], refused.Forms.Select(form => form.Id));
        Assert.Equal([_form], suggesting.Forms.Select(form => form.Id));
        Assert.Null((await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam);
        OfferedForm offered = Assert.Single(await OfferedAsync(_huda));
        Assert.True(offered.IsRequired);
        Assert.Equal(["Art"], await RequiringAsync(_huda, _task));

        ITaskFormService filling = _cast.Workspace.Server.Api<ITaskFormService>(_huda.Browser);
        OpenFormView form = await filling.GetFormAsync(new TaskFormQuery { TaskId = _task, Key = offered.LinkKey }, Ct);
        await filling.SendAsync(new TaskFormSubmission { TaskId = _task, Answers = new FormFilling(form, DateOnly.MinValue).ToSubmission() }, Ct);

        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam!.Name);
        Assert.Empty(await RequiringAsync(_huda, _task));
    }

    [Theory]
    [InlineData("its member", TeamRole.Member, "Art", false)]
    [InlineData("its Dispatcher", TeamRole.Dispatcher, "Art", false)]
    [InlineData("its lead", TeamRole.Lead, "Art", false)]
    [InlineData("a lead above", TeamRole.Lead, "Studio", false)]
    [InlineData("a Dispatcher above", TeamRole.Dispatcher, "Studio", false)]
    [InlineData("its Guest", TeamRole.Guest, "Art", true)]
    [InlineData("a member above", TeamRole.Member, "Studio", true)]
    public async Task Only_the_teams_own_people_and_those_leading_or_dispatching_above_assign_it_without_a_form(string who, TeamRole role, string team, bool isHeld)
    {
        await RequireAsync(true);
        TestWorkspace.Member person = await AddStoreMemberAsync(who, (team == "Art" ? _cast.ArtId : _cast.StudioId, role));

        Assert.Equal(isHeld ? ["Art"] : [], await RequiringAsync(person, _task));
        if (isHeld)
            await Assert.ThrowsAsync<FormRequiredException>(() => person.AssignTeamAsync(_task, _cast.ArtId));
        else
            await person.AssignTeamAsync(_task, _cast.ArtId);

        Assert.Equal(isHeld ? null : "Art", (await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam?.Name);
    }

    [Fact]
    public async Task While_the_team_offers_no_open_form_it_has_no_effect()
    {
        await RequireAsync(true);
        Assert.True((await _huda.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).HasOpenForm);

        await OfferAsync(false);
        Assert.False((await _huda.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).HasOpenForm);
        await OfferAsync(true);
        await _forms.SetAudienceAsync(_form, FormAudience.Nobody);
        Assert.False((await _huda.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).HasOpenForm);

        Assert.Empty(await RequiringAsync(_huda, _task));
        await _huda.AssignTeamAsync(_task, _cast.ArtId);
        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task A_Hand_off_goes_through_from_the_assignee_picker_too()
    {
        await RequireAsync(true);
        long other = await _huda.QuickAddAsync(_shopId, "Sign for the door");
        await _huda.AssignAsync(_task, _huda.Id);
        await _huda.AssignAsync(other, _huda.Id);

        await _huda.Tasks.HandOffAsync(new SendToTeamForm { TaskId = _task, TeamId = _cast.ArtId }, Ct);
        Assert.Empty(await RequiringAsync(_huda, other));
        await _huda.AssignTeamAsync(other, _cast.ArtId);

        foreach (long task in new[] { _task, other })
        {
            Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(task, Ct)).AssigneeTeam!.Name);
            Assert.Contains(await _cast.Workspace.Server.Api<ITaskActivityService>(_huda.Browser).GetActivityAsync(task, Ct), entry => entry.Kind == ActivityKind.HandedOff);
        }
    }

    [Fact]
    public async Task A_Forward_goes_through_but_a_member_who_does_not_triage_the_Intake_is_held()
    {
        await RequireAsync(true);
        await _huda.AssignTeamAsync(_task, _storeId);
        TestWorkspace.Member member = await _cast.Workspace.AddPersonToAsync("Rami Aziz", (_storeId, TeamRole.Member));

        await Assert.ThrowsAsync<FormRequiredException>(() => member.AssignTeamAsync(_task, _cast.ArtId));
        await _huda.AssignTeamAsync(_task, _cast.ArtId);

        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task Another_teams_form_goes_through()
    {
        await RequireAsync(true);
        long theirs = await _cast.Lina.CreateProjectAsync("Studio desk", _cast.StudioId);
        IFormService forms = _forms.Of(_cast.Lina);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = theirs, Name = "Studio request" }, Ct);
        FormContentForm content = FormContentForm.From(await forms.GetFormAsync(form, Ct));
        content.Target = new FormTarget(_cast.ArtId);
        await forms.SaveFormAsync(content, Ct);
        await forms.SetAudienceAsync(new FormAudienceForm { FormId = form, Audience = FormAudience.Organisation }, Ct);

        long made = await _forms.SendAsync((_huda, form, "A mural"));

        Assert.Equal("Art", (await _cast.Sami.Tasks.GetTaskAsync(made, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task The_next_copy_of_a_Repeat_goes_through()
    {
        await _huda.AssignTeamAsync(_task, _cast.ArtId);
        await _cast.Sami.AssignAsync(_task, _cast.Mona.Id);
        await _cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, new DateOnly(2026, 12, 15)), Ct);
        await _cast.Sami.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.WorkingDays }, Ct);
        await RequireAsync(true);

        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.Equal(_cast.ArtId, await db.Tasks.Where(task => task.Id != _task).Select(task => task.AssigneeTeamId).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_Task_template_goes_through_for_whoever_uses_it()
    {
        await RequireAsync(true);
        ITaskTemplateService templates = _cast.Workspace.Server.Api<ITaskTemplateService>(_huda.Browser);
        long template = await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = _shopId, Name = "Launch" }, Ct);
        TaskTemplateForm form = TaskTemplateForm.From(await templates.GetTemplateAsync(template, Ct));
        form.Tasks[0].Assignee = TemplateAssignee.Team(_cast.ArtId);
        await templates.ChangeTemplateAsync(form, Ct);

        long made = (await templates.CreateTaskAsync(new TaskFromTemplateForm { TemplateId = template, Name = "Autumn launch" }, Ct)).TaskId;

        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(made, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task A_Milestone_no_form_can_be_filled_in_on_goes_through()
    {
        await RequireAsync(true);
        await MarkMilestoneAsync(_huda, true);

        await _huda.AssignTeamAsync(_task, _cast.ArtId);

        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(_task, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task A_Milestone_becomes_no_task_in_the_Intake_of_a_team_that_holds_the_person_to_a_form()
    {
        await RequireAsync(true);
        TestWorkspace.Member both = await AddStoreMemberAsync("Rami Aziz", (_cast.ArtId, TeamRole.Member));
        await MarkMilestoneAsync(_huda, true);
        await _huda.AssignTeamAsync(_task, _cast.ArtId);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormRequiredForMilestone, () => MarkMilestoneAsync(_huda, false));
        TaskDetail kept = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((true, "Art"), (kept.IsMilestone, kept.AssigneeTeam?.Name));

        await both.AssignTeamAsync(_task, _storeId);
        await MarkMilestoneAsync(_huda, false);
        Assert.False((await _huda.Tasks.GetTaskAsync(_task, Ct)).IsMilestone);
    }

    [Fact]
    public async Task Someone_of_the_team_makes_its_Milestone_a_task_in_its_Intake()
    {
        await RequireAsync(true);
        TestWorkspace.Member both = await AddStoreMemberAsync("Rami Aziz", (_cast.ArtId, TeamRole.Member));
        await MarkMilestoneAsync(_huda, true);
        await _huda.AssignTeamAsync(_task, _cast.ArtId);

        await MarkMilestoneAsync(both, false);

        TaskDetail made = await _huda.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((false, "Art"), (made.IsMilestone, made.AssigneeTeam?.Name));
    }

    [Fact]
    public async Task An_agent_makes_no_task_of_a_Milestone_it_gave_the_team()
    {
        await RequireAsync(true);
        await using McpClient agent = await OpenAgentAsync();
        CallToolResult created = await agent.CallToolAsync("create_task",
            new Dictionary<string, object?> { ["task"] = new { projectId = _cast.ProjectId, name = "Mural", requestToTeamId = _cast.ArtId, isMilestone = true } }, cancellationToken: Ct);
        Assert.NotEqual(true, created.IsError);
        long mural = await FindTaskAsync("Mural");

        CallToolResult refused = await agent.CallToolAsync("update_task", new Dictionary<string, object?> { ["update"] = new { taskId = mural, isMilestone = false } }, cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.StartsWith("Refused: FormRequiredForMilestone.", Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text);
        Assert.True((await _cast.Mona.Tasks.GetTaskAsync(mural, Ct)).IsMilestone);
    }

    [Fact]
    public async Task A_Selection_changes_nothing_for_someone_held_and_goes_to_the_Intake_for_anyone_else()
    {
        long sign = await _huda.QuickAddAsync(_shopId, "Sign for the door");
        long leaflet = await _huda.QuickAddAsync(_shopId, "Leaflet");
        await SelectAsync(_huda, leaflet);
        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(leaflet, Ct)).AssigneeTeam!.Name);
        await RequireAsync(true);

        SelectionRefusedException refused = await Assert.ThrowsAsync<SelectionRefusedException>(() => SelectAsync(_huda, _task, sign));

        Assert.Equal([new BlockingTask(_task, "Poster for the window", Refusal.FormRequiredOneByOne), new BlockingTask(sign, "Sign for the door", Refusal.FormRequiredOneByOne)], refused.Tasks);
        Assert.Null((await _huda.Tasks.GetTaskAsync(sign, Ct)).AssigneeTeam);
        Assert.Equal(["Art"], (await _cast.Workspace.Server.Api<ISelectionService>(_huda.Browser).GetAssigneesAsync([_task, sign], Ct)).Where(team => team.IsFormRequired).Select(team => team.Name));

        TestWorkspace.Member both = await AddStoreMemberAsync("Rami Aziz", (_cast.ArtId, TeamRole.Member));
        await SelectAsync(both, _task, sign);
        Assert.Equal("Art", (await _huda.Tasks.GetTaskAsync(sign, Ct)).AssigneeTeam!.Name);
    }

    [Fact]
    public async Task An_agent_is_refused_with_links_to_the_forms_even_for_a_person_of_the_team()
    {
        await RequireAsync(true);
        await using McpClient agent = await OpenAgentAsync();

        CallToolResult refused = await agent.CallToolAsync("create_task",
            new Dictionary<string, object?> { ["task"] = new { projectId = _cast.ProjectId, name = "Mural", requestToTeamId = _cast.ArtId } }, cancellationToken: Ct);

        Assert.True(refused.IsError);
        string text = Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text;
        Assert.StartsWith("Refused: FormRequired.", text);
        Assert.Contains($"{_form} \"Banner request\": http", text);
        Assert.Contains(FormLink.PathOf(await _forms.KeyAsync(_form)), text);
    }

    /// <summary>A member of the Store team with a second seat.</summary>
    private async Task<TestWorkspace.Member> AddStoreMemberAsync(string name, (long TeamId, TeamRole Role) other)
    {
        TestWorkspace.Member person = await _cast.Workspace.AddPersonToAsync(name, (_storeId, TeamRole.Member));
        await _cast.Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = other.TeamId, PersonId = person.Id, Role = other.Role }, Ct);
        return person;
    }

    /// <summary>An agent of Mona, who is of the Art team, that may change what she may.</summary>
    private async Task<McpClient> OpenAgentAsync() =>
        await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser, AgentAccess.ReadAndChange)).AccessToken);

    private async Task<long> FindTaskAsync(string name)
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        return await db.Tasks.Where(task => task.Name == name).Select(task => task.Id).SingleAsync(Ct);
    }

    private Task MarkMilestoneAsync(TestWorkspace.Member member, bool isMilestone) =>
        member.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = _task, IsMilestone = isMilestone }, Ct);

    private Task RequireAsync(bool isRequired, TestWorkspace.Member? by = null) =>
        (by ?? _cast.Sami).Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _cast.ArtId, IsFormRequired = isRequired, DispatcherIds = null }, Ct);

    private Task OfferAsync(bool isOffered) => _forms.Of(_cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = _form, IsOffered = isOffered }, Ct);

    private Task<IReadOnlyList<OfferedForm>> OfferedAsync(TestWorkspace.Member member) =>
        _cast.Workspace.Server.Api<ITaskFormService>(member.Browser).GetAssignmentFormsAsync(new AssignmentFormsQuery { TaskId = _task, TeamId = _cast.ArtId }, Ct);

    /// <summary>The names of the teams that ask <paramref name="member" /> for a Form to be assigned the task.</summary>
    private static async Task<IReadOnlyList<string>> RequiringAsync(TestWorkspace.Member member, long taskId) =>
        (await member.Tasks.GetDestinationsAsync(taskId, Ct)).Where(team => team.IsFormRequired).Select(team => team.Name).ToList();

    private Task SelectAsync(TestWorkspace.Member member, params long[] tasks) =>
        _cast.Workspace.Server.Api<ISelectionService>(member.Browser).AssignAsync(new SelectionAssignmentForm { TaskIds = [.. tasks], TeamId = _cast.ArtId }, Ct);
}

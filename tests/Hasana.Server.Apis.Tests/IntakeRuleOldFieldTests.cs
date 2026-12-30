using System.Text.Json;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who reads the old name of a Custom field that a Rule of a team's Intake asks for and that is renamed or gone.</summary>
public sealed class IntakeRuleOldFieldTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    private readonly string _codename = $"Codename {postgres.NextUniqueId()}";

    private IDeletionService Deletions => Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);

    [Theory]
    [InlineData(Loss.Renamed)]
    [InlineData(Loss.TakenOffList)]
    [InlineData(Loss.ProjectDeleted)]
    [InlineData(Loss.ProjectPurged)]
    [InlineData(Loss.RenamedThenPurged)]
    public async Task Only_who_may_read_the_project_reads_the_old_name(Loss loss)
    {
        (long project, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        await MakeAskingAsync(_codename);

        await LoseAsync(loss, (project, field));

        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Lina));
        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
        Assert.Equal((null, null), await NamesAsync(Cast.Mona));
    }

    [Fact]
    public async Task A_reader_of_any_one_of_the_projects_that_had_the_field_reads_its_old_name()
    {
        string lower = _codename.ToLowerInvariant();
        (_, long first) = await MakeSecretAsync("First", Cast.Omar);
        (_, long second) = await MakeSecretAsync("Second", Cast.Mona);
        await MakeAskingAsync(lower);

        await RenameAsync(first, "Alias");
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
        Assert.Equal((lower, null), await NamesAsync(Cast.Omar));
        await RenameAsync(second, "Alias");

        Assert.Equal((lower, lower), await NamesAsync(Cast.Omar));
        Assert.Equal((lower, lower), await NamesAsync(Cast.Mona));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task A_field_that_took_the_name_after_the_rule_was_made_is_traced_too()
    {
        (_, long first) = await MakeSecretAsync("First");
        await MakeAskingAsync(_codename);
        (_, long later) = await MakeSecretAsync("Later", Cast.Omar);

        await RenameAsync(first, "Alias");
        await RenameAsync(later, "Alias");

        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Mona));
    }

    [Fact]
    public async Task A_copy_and_a_rule_saved_again_keep_what_they_know_of_the_field()
    {
        (_, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        long made = await MakeAskingAsync(_codename);
        await RenameAsync(field, "Alias");

        RuleForm again = RuleForm.From(Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules), RuleHolder.OfIntake(Cast.ArtId));
        again.Name = "Still asks";
        await Rules.MakeAsync(Cast.Dina, again);
        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));

        await CopyAsync(made);
        await Rules.Of(Cast.Dina).DeleteRuleAsync(made, Ct);
        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task A_field_renamed_twice_and_back_is_read_by_the_name_the_rule_asks_for()
    {
        (_, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        await MakeAskingAsync(_codename);

        await RenameAsync(field, "Alias");
        await RenameAsync(field, "Cover");
        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));
        await RenameAsync(field, _codename);
        Assert.Equal((_codename, null), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
        await RenameAsync(field, "Alias");

        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));
        Assert.Equal([field], await TracedAsync());
    }

    [Fact]
    public async Task Who_loses_access_to_the_project_afterwards_no_longer_reads_the_old_name()
    {
        (long project, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        await MakeAskingAsync(_codename);
        await RenameAsync(field, "Alias");
        Assert.Equal((_codename, _codename), await NamesAsync(Cast.Omar));

        await Cast.Lina.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = project, PersonId = Cast.Omar.Id }, Ct);

        Assert.Equal((null, null), await NamesAsync(Cast.Omar));
    }

    [Theory(DisableParallelization = true)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_rename_waits_for_a_rule_being_saved_or_copied(bool isCopied)
    {
        await MakeSecretAsync("First");
        long made = isCopied ? await MakeAskingAsync(_codename) : 0;
        (_, long later) = await MakeSecretAsync("Later", Cast.Omar);
        long saverId = isCopied ? Cast.Dina.Id : Cast.Lina.Id;

        (Refusal?, Refusal?) refused = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM people WHERE id = {saverId} FOR UPDATE",
            (() => isCopied ? CopyAsync(made) : MakeAskingAsync(_codename), () => RenameAsync(later, "Alias")));

        Assert.Equal((null, null), refused);
        if (isCopied)
            await Rules.Of(Cast.Dina).DeleteRuleAsync(made, Ct);

        Assert.Equal((_codename, null), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task A_copy_waits_for_a_rename_being_made()
    {
        await MakeSecretAsync("First");
        long made = await MakeAskingAsync(_codename);
        (_, long later) = await MakeSecretAsync("Later", Cast.Omar);

        (Refusal?, Refusal?) refused = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM rule_field_namings WHERE rule_id = {made} FOR UPDATE", (() => RenameAsync(later, "Alias"), () => CopyAsync(made)));

        Assert.Equal((null, null), refused);
        await Rules.Of(Cast.Dina).DeleteRuleAsync(made, Ct);
        Assert.Equal((_codename, null), await NamesAsync(Cast.Omar));
    }

    [Fact]
    public async Task A_rule_saved_while_the_only_field_called_so_is_renamed_is_refused()
    {
        (_, long field) = await MakeSecretAsync("Launch");
        long made = await MakeAskingAsync(_codename);

        (Refusal?, Refusal?) refused = await Cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM rule_field_namings WHERE rule_id = {made} FOR UPDATE",
            (() => RenameAsync(field, "Alias"), () => MakeAskingAsync(_codename)));

        Assert.Equal((null, Refusal.InvalidFilter), refused);
    }

    [Fact]
    public async Task Two_fields_traced_at_once_are_both_kept_with_the_rule_and_only_once()
    {
        (_, long first) = await MakeSecretAsync("First");
        await MakeAskingAsync(_codename);
        (_, long second) = await MakeSecretAsync("Second");
        (_, long third) = await MakeSecretAsync("Third");

        await using (AsyncServiceScope scope = Cast.Workspace.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IRuleGoneNames>().TraceFieldsAsync([first, second, third], Ct);

        Assert.Equal([first, second, third], (await TracedAsync()).Order());
    }

    [Fact]
    public async Task A_purged_field_that_a_trigger_and_an_action_name_keeps_its_name_for_who_could_read_the_project()
    {
        (long project, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        await Rules.MakeAsync(Cast.Lina, Rules.InIntake(("Waits", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, FieldId = field }), RuleCast.AnswerField(field, "Nadir")));

        await LoseAsync(Loss.ProjectPurged, (project, field));

        Assert.Equal([_codename, _codename], await FaultNamesAsync(Cast.Omar));
        Assert.Equal([null, null], await FaultNamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task Neither_the_change_list_nor_an_agent_tells_the_old_name_to_who_may_not_read_the_project()
    {
        (_, long field) = await MakeSecretAsync("Launch");
        await MakeAskingAsync(_codename);
        await RenameAsync(field, "Alias");

        Assert.DoesNotContain(_codename, JsonSerializer.Serialize(await Cast.Dina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_codename, await ReadByAgentAsync(Cast.Dina), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(_codename, await ReadByAgentAsync(Cast.Lina), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_field_a_branch_asks_for_is_told_with_the_route_only_to_who_may_read_the_project()
    {
        (long secret, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        FilterCondition asks = new() { Field = FilterField.CustomField, CustomName = _codename, CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsEmpty };
        RuleForm form = Rules.InIntake(("Asks", RuleCast.Lands()));
        form.Branches = [BranchCast.When(asks, RuleCast.Say("Unnamed")), BranchCast.Otherwise(RuleCast.Say("Named"))];
        long rule = await Rules.MakeAsync(Cast.Lina, form);
        long task = await Rules.LandAsync("Sketch");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = Cast.ProjectId }, Ct);
        await Rules.RunAsync();

        foreach ((TestWorkspace.Member reader, string? told) in new[] { (Cast.Omar, _codename), (Cast.Dina, null) })
        {
            Assert.Equal(told, Assert.Single(Assert.Single((await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Branches[0].Conditions!.Conditions).CustomName);
            foreach (RuleRunView run in (await Rules.Of(reader).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs)
                Assert.All(run.Route!.Taken.SelectMany(step => step.Conditions?.Conditions ?? []), condition => Assert.Equal(told, condition.CustomName));
        }

        RuleForm renamed = RuleForm.From(Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules), RuleHolder.OfIntake(Cast.ArtId));
        renamed.Name = "Asks still";
        renamed.Branches[0].Actions.Add(RuleCast.Say("Twice"));
        await Rules.MakeAsync(Cast.Dina, renamed);
        Assert.Equal(_codename, Assert.Single(Assert.Single((await Rules.Of(Cast.Omar).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Branches[0].Conditions!.Conditions).CustomName);
        await RenameAsync(field, "Alias");
        Assert.DoesNotContain(_codename, await ReadByAgentAsync(Cast.Dina), StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(0, secret);
    }

    /// <summary>What an agent of <paramref name="person" /> is told of the Rules of the Intake.</summary>
    private async Task<string> ReadByAgentAsync(TestWorkspace.Member person)
    {
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        return McpClientCalls.TextOf(await agent.CallToolAsync("list_rules", McpClientCalls.Args(new { teamId = Cast.ArtId }), cancellationToken: Ct));
    }

    /// <summary>The name of the Custom field as <paramref name="reader" /> reads it in the only Rule's condition and in its fault.</summary>
    private async Task<(string? InCondition, string? InFault)> NamesAsync(TestWorkspace.Member reader)
    {
        RuleView rule = Assert.Single((await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules);
        return (Assert.Single(rule.Conditions!.Conditions).CustomName, rule.Faults.SingleOrDefault()?.Name);
    }

    /// <summary>What the faults of the only Rule call what it misses, as <paramref name="reader" /> reads them.</summary>
    private async Task<IEnumerable<string?>> FaultNamesAsync(TestWorkspace.Member reader) =>
        Assert.Single((await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Faults.Select(fault => fault.Name);

    /// <summary>The ids of this test's Custom fields kept with the only name a Rule asks for. A test that runs beside it adds its own fields of that name, as tracing changes every Rule in the shared database.</summary>
    private async Task<IReadOnlyList<long>> TracedAsync()
    {
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        long[] traced = await db.RuleFieldNamings.Select(naming => naming.FieldIds).SingleAsync(Ct);
        HashSet<long> own = await db.CustomFields.Select(field => field.Id).ToHashSetAsync(Ct);
        return traced.Where(own.Contains).ToList();
    }

    /// <summary>Has Dina copy the Rule with <paramref name="ruleId" />.</summary>
    private Task CopyAsync(long ruleId) => Rules.Of(Cast.Dina).DuplicateRuleAsync(new DuplicateRuleForm { RuleId = ruleId, Name = "Copy" }, Ct);

    /// <summary>Has Lina make a Private project of Studio with the Custom field Codename and <paramref name="members" />.</summary>
    private async Task<(long ProjectId, long FieldId)> MakeSecretAsync(string name, params TestWorkspace.Member[] members)
    {
        long project = await Cast.Lina.CreateProjectAsync(name, (Cast.StudioId, ItemVisibility.Private));
        foreach (TestWorkspace.Member member in members)
            await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = project, PersonId = member.Id }, Ct);

        return (project, await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = _codename, Kind = CustomFieldKind.Text }, Ct));
    }

    /// <summary>Has Lina make a Rule of the Intake for the tasks whose Text field called <paramref name="fieldName" /> has a word.</summary>
    private Task<long> MakeAskingAsync(string fieldName)
    {
        RuleForm form = Rules.InIntake(("Asks", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));
        form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.CustomField, CustomName = fieldName, CustomKind = CustomFieldKind.Text, Operator = FilterOperator.Contains, Values = ["Nadir"] }] };
        return Rules.MakeAsync(Cast.Lina, form);
    }

    private Task RenameAsync(long fieldId, string name) => Cast.Lina.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = fieldId, Name = name }, Ct);

    private async Task LoseAsync(Loss loss, (long ProjectId, long FieldId) held)
    {
        if (loss is Loss.Renamed or Loss.RenamedThenPurged)
            await RenameAsync(held.FieldId, "Alias");

        if (loss == Loss.TakenOffList)
            await Cast.Lina.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = held.FieldId }, Ct);

        if (loss is Loss.ProjectDeleted or Loss.ProjectPurged or Loss.RenamedThenPurged)
            await Deletions.DeleteProjectAsync(held.ProjectId, Ct);

        if (loss is Loss.ProjectPurged or Loss.RenamedThenPurged)
            await Deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = held.ProjectId }, Ct);
    }

    /// <summary>What becomes of a Custom field.</summary>
    public enum Loss
    {
        Renamed,
        TakenOffList,
        ProjectDeleted,
        ProjectPurged,
        RenamedThenPurged,
    }
}

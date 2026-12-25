using System.Text.Json;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who reads the old name of a Custom field that a Rule of a team's Intake asks for and that is renamed or gone.</summary>
public sealed class IntakeRuleOldFieldTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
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
        await MakeAskingAsync("Codename");

        await LoseAsync(loss, (project, field));

        Assert.Equal(("Codename", "Codename"), await NamesAsync(Cast.Lina));
        Assert.Equal(("Codename", "Codename"), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
        Assert.Equal((null, null), await NamesAsync(Cast.Mona));
    }

    [Fact]
    public async Task A_reader_of_any_one_of_the_projects_that_had_the_field_reads_its_old_name()
    {
        (_, long first) = await MakeSecretAsync("First", Cast.Omar);
        (_, long second) = await MakeSecretAsync("Second", Cast.Mona);
        await MakeAskingAsync("codename");

        await RenameAsync(first, "Alias");
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
        Assert.Equal(("codename", null), await NamesAsync(Cast.Omar));
        await RenameAsync(second, "Alias");

        Assert.Equal(("codename", "codename"), await NamesAsync(Cast.Omar));
        Assert.Equal(("codename", "codename"), await NamesAsync(Cast.Mona));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task A_field_that_took_the_name_after_the_rule_was_made_is_traced_too()
    {
        (_, long first) = await MakeSecretAsync("First");
        await MakeAskingAsync("Codename");
        (_, long later) = await MakeSecretAsync("Later", Cast.Omar);

        await RenameAsync(first, "Alias");
        await RenameAsync(later, "Alias");

        Assert.Equal(("Codename", "Codename"), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Mona));
    }

    [Fact]
    public async Task A_copy_and_a_rule_saved_again_keep_what_they_know_of_the_field()
    {
        (_, long field) = await MakeSecretAsync("Launch", Cast.Omar);
        long made = await MakeAskingAsync("Codename");
        await RenameAsync(field, "Alias");

        RuleForm again = RuleForm.From(Assert.Single((await Rules.Of(Cast.Dina).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules), RuleHolder.OfIntake(Cast.ArtId));
        again.Name = "Still asks";
        await Rules.MakeAsync(Cast.Dina, again);
        Assert.Equal(("Codename", "Codename"), await NamesAsync(Cast.Omar));

        await Rules.Of(Cast.Dina).DuplicateRuleAsync(new DuplicateRuleForm { RuleId = made, Name = "Copy" }, Ct);
        await Rules.Of(Cast.Dina).DeleteRuleAsync(made, Ct);
        Assert.Equal(("Codename", "Codename"), await NamesAsync(Cast.Omar));
        Assert.Equal((null, null), await NamesAsync(Cast.Dina));
    }

    [Fact]
    public async Task Neither_the_change_list_nor_an_agent_tells_the_old_name_to_who_may_not_read_the_project()
    {
        (_, long field) = await MakeSecretAsync("Launch");
        await MakeAskingAsync("Codename");
        await RenameAsync(field, "Alias");

        Assert.DoesNotContain("Codename", JsonSerializer.Serialize(await Cast.Dina.Teams.GetPoliciesAsync(Cast.ArtId, Ct)), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Codename", await ReadByAgentAsync(Cast.Dina), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Codename", await ReadByAgentAsync(Cast.Lina), StringComparison.Ordinal);
    }

    /// <summary>What an agent of <paramref name="person" /> is told of the Rules of the Intake.</summary>
    private async Task<string> ReadByAgentAsync(TestWorkspace.Member person)
    {
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);
        return McpClientCalls.TextOf(await agent.CallToolAsync("test_read_intake_rules", McpClientCalls.Args(new { teamId = Cast.ArtId }), cancellationToken: Ct));
    }

    /// <summary>The name of the Custom field as <paramref name="reader" /> reads it in the only Rule's condition and in its fault.</summary>
    private async Task<(string? InCondition, string? InFault)> NamesAsync(TestWorkspace.Member reader)
    {
        RuleView rule = Assert.Single((await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules);
        return (Assert.Single(rule.Conditions!.Conditions).CustomName, rule.Faults.SingleOrDefault()?.Name);
    }

    /// <summary>Has Lina make a Private project of Studio with the Custom field Codename and <paramref name="members" />.</summary>
    private async Task<(long ProjectId, long FieldId)> MakeSecretAsync(string name, params TestWorkspace.Member[] members)
    {
        long project = await Cast.Lina.CreateProjectAsync(name, (Cast.StudioId, ItemVisibility.Private));
        foreach (TestWorkspace.Member member in members)
            await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = project, PersonId = member.Id }, Ct);

        return (project, await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = "Codename", Kind = CustomFieldKind.Text }, Ct));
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

    /// <inheritdoc />
    private protected override Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartAsync(container, AgentTestTools.ConfigureWebOnly);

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

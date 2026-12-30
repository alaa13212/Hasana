using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Rules of a team's Intake say of themselves while a Custom field or Tag of some project that they use is gone.</summary>
public sealed class IntakeRuleFixingTests(PostgresContainer postgres) : RuleFixingTestsBase(postgres)
{
    [Fact]
    public async Task Deleting_a_project_warns_of_the_rules_that_use_its_fields_and_Tags_and_breaks_them_until_it_is_restored()
    {
        (long requests, long size, long rush) = await MakeProjectAsync("Requests");
        long asking = await MakeAskingAsync("Size");
        long waiting = await Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Waits", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, FieldId = size }), RuleCast.AssignTo(Cast.Dina)));
        long tagging = await Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Tags", RuleCast.Lands()), RuleCast.AddTag(rush)));
        long filling = await Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Fills", RuleCast.Lands()), RuleCast.AnswerField(size, "Large")));
        await Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Other", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina)));

        Assert.Equal([(asking, true), (waiting, true), (tagging, false), (filling, false)], await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, requests)));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(requests, Ct);
        Assert.Equal((2, 2), await ToldAsync(Cast.Sami));
        Assert.Equal([RuleHealth.Stops, RuleHealth.Stops, RuleHealth.SkipsActions, RuleHealth.SkipsActions, RuleHealth.Works], await HealthsAsync());

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = requests }, Ct);
        await Rules.RunAsync();
        Assert.All(await HealthsAsync(), health => Assert.Equal(RuleHealth.Works, health));
        Assert.Equal((0, 0), await NewsAsync(Cast.Sami));
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(requests, Ct);
        Assert.Equal(((2, 2), (2, 2)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
    }

    [Fact]
    public async Task What_a_deleted_project_has_does_not_stand_in_for_what_is_removed()
    {
        (long old, _, long rush) = await MakeProjectAsync("Old");
        (long requests, long size, _) = await MakeProjectAsync("Requests");
        long asking = await MakeAskingAsync("Size");
        long tagging = await Rules.MakeAsync(Cast.Sami, Rules.InIntake(("Tags", RuleCast.Lands()), RuleCast.AddTag(rush)));
        Assert.Empty(await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, requests)));
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(old, Ct);

        Assert.Equal([(asking, true), (tagging, false)], await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, requests)));
        Assert.Equal([(asking, true)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Field, size).In(requests)));
        Assert.Equal([(tagging, false)], await StoppingAsync(Cast.Mona, RuleUseQuery.Of(RuleThing.Tag, rush).In(requests)));
        await Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = size }, Ct);
        await Cast.Mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = requests, TagId = rush }, Ct);
        Assert.Equal((1, 1), await ToldAsync(Cast.Sami));
    }

    [Fact]
    public async Task A_rule_that_knows_a_field_by_name_breaks_when_it_is_renamed_and_mends_when_another_is_called_so()
    {
        (long requests, long size, _) = await MakeProjectAsync("Requests");
        long asking = await MakeAskingAsync("Size");
        long copy = await Rules.Of(Cast.Sami).DuplicateRuleAsync(new DuplicateRuleForm { RuleId = asking, Name = "Copy" }, Ct);

        await RenameAsync(size, "Format");
        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal([RuleHealth.Stops, RuleHealth.Stops], await HealthsAsync());
        await Rules.Of(Cast.Sami).SetOnAsync(new RuleSwitchForm { RuleId = copy, IsOn = true }, Ct);
        Assert.Equal((0, 2), await ToldAsync(Cast.Sami));

        await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = requests, Name = "size", Kind = CustomFieldKind.Text }, Ct);
        Assert.Equal((0, 0), await NewsAsync(Cast.Sami));
        await RenameAsync(Assert.Single(await Cast.Mona.Fields.GetProjectFieldsAsync(requests, Ct), field => field.Name == "size").Id, "Shape");
        Assert.Equal(((0, 2), (0, 2)), (await ToldAsync(Cast.Sami), await NewsAsync(Cast.Sami)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_a_condition_asked_of_a_Private_projects_field_stays_hidden_once_the_field_is_gone(bool isDeleted)
    {
        long secret = await Cast.Sami.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long codename = await Cast.Sami.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Codename", Kind = CustomFieldKind.Text }, Ct);
        await MakeAskingAsync("Codename");

        if (isDeleted)
            await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(secret, Ct);
        else
            await Cast.Sami.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = codename, Name = "Alias" }, Ct);

        FilterCondition read = await ReadConditionAsync(Cast.Omar);
        Assert.Equal((true, null), (read.IsUnavailable, read.CustomName));
        Assert.Empty(read.Values);
        Assert.Equal("Codename", (await ReadConditionAsync(Cast.Sami)).CustomName);
    }

    private async Task<FilterCondition> ReadConditionAsync(TestWorkspace.Member reader) =>
        Assert.Single(Assert.Single((await Rules.Of(reader).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules).Conditions!.Conditions);

    /// <summary>Has Mona make a project of Art with the Custom field Size and the Tag Rush.</summary>
    private async Task<(long Id, long SizeId, long RushId)> MakeProjectAsync(string name)
    {
        long project = await Cast.Mona.CreateProjectAsync(name, Cast.ArtId);
        long size = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = "Size", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = project, Name = "Rush" }, Ct);
        return (project, size, Assert.Single((await Rules.Of(Cast.Mona).GetRuleChoicesAsync(project, null, Ct)).Tags).Id);
    }

    /// <summary>Has Sami make a Rule of the Intake for the tasks whose Text field called <paramref name="fieldName" /> has a word.</summary>
    private Task<long> MakeAskingAsync(string fieldName)
    {
        RuleForm form = Rules.InIntake(("Asks", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));
        form.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.CustomField, CustomName = fieldName, CustomKind = CustomFieldKind.Text, Operator = FilterOperator.Contains, Values = ["Nadir"] }] };
        return Rules.MakeAsync(Cast.Sami, form);
    }

    private Task RenameAsync(long fieldId, string name) => Cast.Mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = fieldId, Name = name }, Ct);

    private async Task<IEnumerable<RuleHealth>> HealthsAsync() => (await Rules.Of(Cast.Sami).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules.Select(rule => rule.Health);
}

using System.Globalization;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Custom fields a Rule sets and clears, and the Tags it adds and removes.</summary>
public sealed class RuleFieldActionTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task A_rule_sets_a_field_of_each_kind_and_clears_it()
    {
        long notes = await AddFieldAsync("Notes", CustomFieldKind.Text);
        long points = await AddFieldAsync("Points", CustomFieldKind.Number);
        long size = await AddFieldAsync("Size", CustomFieldKind.Dropdown);
        await Rules.MakeAsync(("Fill", RuleCast.Added), RuleCast.AnswerField(notes, " Check it "),
            new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = points, FieldNumber = 2.5m }, RuleCast.PickOption(size, await OptionAsync(size, "Large")));
        await Rules.MakeAsync(("Clear", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.ClearField(notes), RuleCast.ClearField(points), RuleCast.ClearField(size));

        long task = await AddAsync("Sketch");
        Assert.Equal(["Check it", "2.5", "Large"], await ValuesAsync(task));

        await Rules.StartAsync(task);
        Assert.Equal([null, null, null], await ValuesAsync(task));
    }

    [Fact]
    public async Task A_removed_option_and_a_field_off_the_list_skip_the_action_with_the_reason()
    {
        long size = await AddFieldAsync("Size", CustomFieldKind.Dropdown);
        long notes = await AddFieldAsync("Notes", CustomFieldKind.Text);
        long rule = await Rules.MakeAsync(("Fill", RuleCast.Added), RuleCast.PickOption(size, await OptionAsync(size, "Large")), RuleCast.AnswerField(notes, "Hello"));
        long large = await OptionAsync(size, "Large");
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            await db.CustomFieldOptions.Where(option => option.Id == large).ExecuteDeleteAsync(Ct);
        }

        await Cast.Mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes }, Ct);

        await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownOption, Refusal.FieldNotOnTask], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_rule_adds_a_tag_and_removes_it()
    {
        long urgent = await AddTagAsync("Urgent");
        await Rules.MakeAsync(("Tag", RuleCast.Added), RuleCast.AddTag(urgent));
        await Rules.MakeAsync(("Untag", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.RemoveTag(urgent));

        long task = await AddAsync("Sketch");
        Assert.Equal(["Urgent"], await TagsAsync(task));

        await Rules.StartAsync(task);
        Assert.Empty(await TagsAsync(task));
    }

    [Fact]
    public async Task Only_a_field_of_the_project_with_a_value_of_its_kind_and_a_tag_it_lists_can_be_named()
    {
        long other = await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId);
        long elsewhere = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = other, Name = "Mood" }, Ct);
        long size = await AddFieldAsync("Size", CustomFieldKind.Dropdown);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = other, Name = "Calm" }, Ct);
        long calm = (await Rules.Of(Cast.Mona).GetRuleChoicesAsync(other, null, Ct)).Tags.Single().Id;

        await RefusedAsync(Refusal.UnknownField, RuleCast.AnswerField(elsewhere, "Blue"));
        await RefusedAsync(Refusal.InvalidFieldValue, RuleCast.AnswerField(size, "Large"));
        await RefusedAsync(Refusal.InvalidFieldValue, RuleCast.PickOption(size, 987654));
        await RefusedAsync(Refusal.IncompleteRule, new RuleActionForm { Kind = RuleActionKind.SetField, FieldId = size });
        await RefusedAsync(Refusal.UnknownTag, RuleCast.AddTag(calm));
    }

    private Task RefusedAsync(Refusal expected, RuleActionForm action) => TestWorkspace.AssertRefusedAsync(expected, () => Rules.MakeAsync(("Fill", RuleCast.Added), action));

    private Task<long> AddFieldAsync(string name, CustomFieldKind kind) =>
        Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = name, Kind = kind, OptionNames = kind == CustomFieldKind.Dropdown ? ["Small", "Large"] : [] }, Ct);

    private async Task<long> AddTagAsync(string name)
    {
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = name }, Ct);
        return (await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct)).Tags.Single(tag => tag.Name == name).Id;
    }

    private async Task<CustomFieldSummary> ReadFieldAsync(long fieldId) => (await Cast.Mona.Fields.GetProjectFieldsAsync(Cast.ProjectId, Ct)).Single(field => field.Id == fieldId);

    private async Task<long> OptionAsync(long fieldId, string name) => (await ReadFieldAsync(fieldId)).Options.Single(option => option.Name == name).Id;

    private async Task<IReadOnlyList<string?>> ValuesAsync(long taskId) =>
        (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Fields.Select(field => field.ReadAs(CultureInfo.InvariantCulture)).ToList();

    private async Task<IReadOnlyList<string>> TagsAsync(long taskId) => (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Tags.Select(tag => tag.Name).ToList();
}

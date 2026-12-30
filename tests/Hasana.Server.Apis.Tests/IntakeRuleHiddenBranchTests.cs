using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What becomes of the conditions on private Custom fields in the Branches of an Intake's Rule when someone who cannot see them saves it.</summary>
public sealed class IntakeRuleHiddenBranchTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    private readonly string _codename = $"Codename {postgres.NextUniqueId()}";
    private readonly string _budget = $"Budget {postgres.NextUniqueId()}";

    [Fact]
    public async Task Saving_over_branches_someone_swapped_leaves_each_condition_in_its_own_branch()
    {
        await MakeAsync();
        RuleForm mine = await OpenAsync(Cast.Dina);
        await SwapAsync();

        mine.Name = "Mine";
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleSavedMeanwhile, () => SaveAsync(mine));
        mine.Version = (await OpenAsync(Cast.Dina)).Version;
        await SaveAsync(mine);

        Assert.Equal([(_codename, "First"), (_budget, "Second")], await ToldAsync());
    }

    [Fact]
    public async Task Saving_again_what_was_changed_while_a_save_ran_leaves_each_condition_in_its_own_branch()
    {
        await MakeAsync();
        RuleForm mine = await OpenAsync(Cast.Dina);
        mine.Branches.Reverse();
        mine.Version = (await SaveAsync(mine)).Version;

        mine.Name = "Mine";
        await SaveAsync(mine);

        Assert.Equal([(_budget, "Second"), (_codename, "First")], await ToldAsync());
    }

    [Fact]
    public async Task A_copy_of_a_branch_keeps_the_condition_after_the_branch_is_removed()
    {
        await MakeAsync();
        RuleForm mine = await OpenAsync(Cast.Dina);
        mine.Branches.Insert(1, mine.Branches[0].Copy());
        mine.Version = (await SaveAsync(mine)).Version;
        Assert.Equal([(_codename, "First"), (_codename, "First"), (_budget, "Second")], await ToldAsync());

        mine.Branches.RemoveAt(0);
        mine.Version = (await SaveAsync(mine)).Version;
        mine.Name = "Mine";
        await SaveAsync(mine);

        Assert.Equal([(_codename, "First"), (_budget, "Second")], await ToldAsync());
    }

    [Fact]
    public async Task A_condition_whose_branch_is_gone_or_asks_for_more_is_refused_and_not_guessed()
    {
        await MakeAsync();
        RuleForm mine = await OpenAsync(Cast.Dina);
        RuleForm theirs = await OpenAsync(Cast.Lina);
        theirs.Branches.RemoveAt(0);
        await Rules.MakeAsync(Cast.Lina, theirs);

        await TestWorkspace.AssertRefusedAsync(Refusal.RuleSavedMeanwhile, () => SaveAsync(mine));
        mine.Version = (await OpenAsync(Cast.Dina)).Version;
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleHiddenConditionLost, () => SaveAsync(mine));
        mine.Branches.RemoveAt(0);
        mine.Branches[0].Conditions!.Conditions.Add(new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["Red"] });
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleHiddenConditionLost, () => SaveAsync(mine));

        mine.Branches[0].Conditions!.Conditions.RemoveAt(0);
        await SaveAsync(mine);
        Assert.Equal([(null, "Second")], await ToldAsync());
    }

    private static FilterCondition Asks(string fieldName) => new() { Field = FilterField.CustomField, CustomName = fieldName, CustomKind = CustomFieldKind.Text, Operator = FilterOperator.IsNotEmpty };

    /// <summary>Has Lina make a Rule of the Intake whose two Branches ask for a field each of her Private project.</summary>
    private async Task MakeAsync()
    {
        long project = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        foreach (string name in new[] { _codename, _budget })
            await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = project, Name = name, Kind = CustomFieldKind.Text }, Ct);

        RuleForm form = Rules.InIntake(("Asks", RuleCast.Lands()));
        form.Branches = [BranchCast.When(Asks(_codename), RuleCast.Say("First")), BranchCast.When(Asks(_budget), RuleCast.Say("Second"))];
        await Rules.MakeAsync(Cast.Lina, form);
    }

    /// <summary>Has Lina put the second Branch first.</summary>
    private async Task SwapAsync()
    {
        RuleForm theirs = await OpenAsync(Cast.Lina);
        theirs.Branches.Reverse();
        await Rules.MakeAsync(Cast.Lina, theirs);
    }

    private Task<SavedRule> SaveAsync(RuleForm form) => Rules.Of(Cast.Dina).SaveRuleAsync(form, Ct);

    private async Task<RuleForm> OpenAsync(TestWorkspace.Member person) => RuleForm.From(await ReadAsync(person), RuleHolder.OfIntake(Cast.ArtId));

    /// <summary>The Custom field each Branch asks for, as Lina reads it, with what the Branch says.</summary>
    private async Task<IEnumerable<(string? Field, string Says)>> ToldAsync() =>
        (await ReadAsync(Cast.Lina)).Branches.Select(branch => (branch.Conditions!.Conditions[0].CustomName, Assert.Single(branch.Actions).Comment!));

    private async Task<RuleView> ReadAsync(TestWorkspace.Member person) => Assert.Single((await Rules.Of(person).GetIntakeRulesAsync(Cast.ArtId, Ct)).Rules);
}

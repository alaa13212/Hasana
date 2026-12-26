using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Rules that start from a Form or name one in their conditions, and what becomes of them once the Form is gone.</summary>
public sealed class RuleFormTests(PostgresContainer postgres) : RuleFixingTestsBase(postgres)
{
    private static RuleTriggerForm Any => new() { Kind = RuleTriggerKind.FormFilledIn };

    private FormCast Forms => new(Cast);

    [Fact]
    public async Task A_form_starts_the_rules_for_it_and_for_any_when_it_makes_a_task_and_each_time_it_is_filled_in_on_one()
    {
        long banner = await Forms.OfferAsync("Banner request");
        long print = await Forms.OfferAsync("Print request");
        long any = await CommentAsync("Any", Any);
        long chosen = await CommentAsync("Banner", Chosen(banner));

        long made = await Forms.SendAsync((Cast.Omar, banner, "Mural"));
        Assert.Equal((1, 1), await CountAsync());
        await Forms.FillInAsync((Cast.Mona, print, made));
        Assert.Equal((2, 1), await CountAsync());

        long typed = await AddAsync("Sketch");
        Assert.Equal((2, 1), await CountAsync());
        await Forms.FillInAsync((Cast.Mona, banner, typed));
        Assert.Equal((3, 2), await CountAsync());
        await Forms.FillInAsync((Cast.Mona, banner, typed));
        Assert.Equal((4, 3), await CountAsync());

        async Task<(int Any, int Chosen)> CountAsync()
        {
            await Rules.RunAsync();
            return (await RunsAsync(any), await RunsAsync(chosen));
        }

        Task<long> CommentAsync(string name, RuleTriggerForm trigger) => Rules.MakeAsync((name, trigger), RuleCast.Say("Thanks"));
    }

    [Fact]
    public async Task A_rule_names_only_a_form_of_its_own_project_and_offers_closed_ones_too()
    {
        long own = await Forms.OfferAsync("Banner request");
        await Forms.SetAudienceAsync(own, FormAudience.Nobody);
        long elsewhere = await Forms.OfferAsync("Print request", await Cast.Mona.CreateProjectAsync("Campaign", Cast.ArtId));

        Assert.Equal([own], (await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct)).Forms.Select(form => form.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => Rules.MakeAsync(("Other", Chosen(elsewhere)), RuleCast.Say("Hi")));
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(("None", new RuleTriggerForm { Kind = RuleTriggerKind.FormFilledIn, Choice = RuleTriggerChoice.Chosen }), RuleCast.Say("Hi")));

        long rule = await Rules.MakeAsync(("Own", Chosen(own)), RuleCast.Say("Hi"));
        ProjectRules read = await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct);
        Assert.Equal((rule, own, "Banner request"), (Assert.Single(read.Rules).Id, read.Rules[0].Trigger.FormId, Assert.Single(read.Choices.Forms).Name));
    }

    [Fact]
    public async Task A_condition_lets_a_rule_run_on_tasks_of_one_form_and_a_task_the_rule_makes_matches_none()
    {
        long banner = await Forms.OfferAsync("Banner request");
        long print = await Forms.OfferAsync("Print request");
        RuleForm form = FormOf(("Copy", RuleCast.Added), RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Copy of {task}" }));
        form.Conditions = FormCast.Where(FilterOperator.Is, banner);
        form.CanBeSetOffByRules = true;
        await Rules.MakeAsync(Cast.Mona, form);

        long mural = await Forms.SendAsync((Cast.Omar, banner, "Mural"));
        long leaflet = await Forms.SendAsync((Cast.Omar, print, "Leaflet"));
        await Rules.RunAsync();

        Assert.Equal([mural, leaflet], await FindAsync(FilterOperator.IsNotEmpty));
        long copy = Assert.Single(await FindAsync(FilterOperator.IsEmpty));
        Assert.Equal("Copy of Mural", (await Cast.Mona.Tasks.GetTaskAsync(copy, Ct)).Name);
    }

    [Fact]
    public async Task A_rule_whose_condition_names_a_form_that_was_deleted_needs_fixing_until_the_form_is_back()
    {
        long campaign = await Cast.Mona.CreateProjectAsync("Secret campaign", (Cast.ArtId, ItemVisibility.Private));
        long banner = await Forms.OfferAsync("Banner request", campaign);
        RuleForm form = FormOf(("Thank", RuleCast.Added), RuleCast.Say("Thanks"));
        form.Conditions = FormCast.Where(FilterOperator.IsNot, banner);
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        Assert.Contains((rule, true), await StoppingAsync(Cast.Sami, RuleUseQuery.Of(RuleThing.Project, campaign)));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Sami.Browser).DeleteProjectAsync(campaign, Ct);
        await AddAsync("Sketch");

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        Assert.Equal(0, await RunsAsync(rule));
        RuleView read = await ReadAsync(rule);
        Assert.Equal<(RuleHealth, RuleThing, long?, string?)>((RuleHealth.Stops, RuleThing.Form, banner, "Banner request"), (read.Health, Assert.Single(read.Faults).Part.Thing, read.Faults[0].Part.Id, read.Faults[0].Name));
        Assert.Null(Assert.Single(Assert.Single((await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct)).Rules).Faults).Name);

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = campaign }, Ct);

        Assert.Empty((await ReadAsync(rule)).Faults);
        await AddAsync("Ink");
        Assert.Equal(1, await RunsAsync(rule));
    }

    [Fact]
    public async Task Deleting_a_form_names_the_rules_that_stop_first_and_restoring_it_repairs_them()
    {
        long banner = await Forms.OfferAsync("Banner request");
        long rule = await Rules.MakeAsync(("Thank", Chosen(banner)), RuleCast.Say("Thanks"));
        RuleUseQuery query = RuleUseQuery.Of(RuleThing.Form, banner);
        Assert.Equal([(rule, true)], await StoppingAsync(Cast.Dina, query));
        foreach (TestWorkspace.Member other in new[] { Cast.Mona, Cast.Omar })
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => UsersOfAsync(other, query));

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySelected, () => UsersOfAsync(Cast.Dina, RuleUseQuery.Of(RuleThing.Form, banner, rule)));
        await Forms.Of(Cast.Dina).DeleteFormAsync(banner, Ct);

        Assert.Equal((0, 1), await ToldAsync(Cast.Sami));
        RuleView read = await ReadAsync(rule);
        Assert.Equal((RuleHealth.Stops, "Banner request"), (read.Health, Assert.Single(read.Faults).Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => UsersOfAsync(Cast.Dina, query));

        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = banner }, Ct);

        Assert.Empty((await ReadAsync(rule)).Faults);
        await Forms.SendAsync((Cast.Omar, banner, "Mural"));
        await Rules.RunAsync();
        Assert.Equal(1, await RunsAsync(rule));
    }

    [Fact]
    public async Task A_purged_form_keeps_its_name_in_the_rules_that_name_it()
    {
        long banner = await Forms.OfferAsync("Banner request");
        long rule = await Rules.MakeAsync(("Thank", Chosen(banner)), RuleCast.Say("Thanks"));
        await Forms.Of(Cast.Dina).DeleteFormAsync(banner, Ct);
        await Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Form, Id = banner }, Ct);
        await Rules.RunAsync();

        Assert.Equal("Banner request", Assert.Single((await ReadAsync(rule)).Faults).Name);
    }

    [Fact]
    public async Task A_form_that_went_with_its_purged_project_keeps_its_name_for_those_who_could_read_it()
    {
        long campaign = await Cast.Mona.CreateProjectAsync("Secret campaign", (Cast.ArtId, ItemVisibility.Private));
        RuleForm form = FormOf(("Thank", RuleCast.Added), RuleCast.Say("Thanks"));
        form.Conditions = FormCast.Where(FilterOperator.IsNot, await Forms.OfferAsync("Banner request", campaign));
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        IDeletionService deletions = Cast.Workspace.Server.Api<IDeletionService>(Cast.Workspace.Admin.Browser);

        await deletions.DeleteProjectAsync(campaign, Ct);
        await deletions.PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Project, Id = campaign }, Ct);
        await Rules.RunAsync();

        Assert.Equal("Banner request", Assert.Single((await ReadAsync(rule)).Faults).Name);
        Assert.Null(Assert.Single(Assert.Single((await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct)).Rules).Faults).Name);
    }

    private static RuleTriggerForm Chosen(long formId) => new() { Kind = RuleTriggerKind.FormFilledIn, Choice = RuleTriggerChoice.Chosen, FormId = formId };

    private async Task<int> RunsAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Total;

    private async Task<IReadOnlyList<long>> FindAsync(FilterOperator filterOperator) =>
        (await Cast.Workspace.Server.Api<ISearchService>(Cast.Mona.Browser).SearchAsync(new SearchForm { Where = FormCast.Where(filterOperator) }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToList();
}

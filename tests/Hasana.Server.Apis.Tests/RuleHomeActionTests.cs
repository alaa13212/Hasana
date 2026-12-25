using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Sections;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The projects a Rule adds a task to and removes it from.</summary>
public sealed class RuleHomeActionTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task A_rule_adds_the_task_to_a_section_of_another_project_of_the_team_and_removes_it_from_its_own()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Archive", Cast.ArtId);
        long done = await Rules.AddSectionAsync("Done", archive);
        long rule = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive, done), RuleCast.RemoveFromProject());

        long task = await AddAsync("Sketch");

        Assert.Equal([null, null], await Rules.SkippedAsync(rule));
        TaskHomeView home = Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Homes);
        Assert.Equal(("Archive", "Done"), (home.ProjectName, home.SectionName));
    }

    [Fact]
    public async Task Removing_a_task_from_its_only_home_is_refused_as_by_hand_and_noted()
    {
        long rule = await Rules.MakeAsync(("Remove", RuleCast.Added), RuleCast.RemoveFromProject());

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.TaskNeedsAHome], await Rules.SkippedAsync(rule));
        Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Homes);
    }

    [Fact]
    public async Task Only_another_project_of_the_team_that_the_caller_may_read_can_be_chosen()
    {
        long studio = await Cast.Lina.CreateProjectAsync("Studio plan", Cast.StudioId);
        await Cast.Sami.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long archive = await Cast.Mona.CreateProjectAsync("Archive", Cast.ArtId);
        long own = await Rules.AddSectionAsync("Doing");

        await RefusedAsync(Refusal.RuleProjectOfOtherTeam, RuleCast.AddTo(studio));
        await RefusedAsync(Refusal.RuleProjectOfOtherTeam, RuleCast.CreateIn(studio, new RuleNewTaskForm { Name = "Test" }));
        await RefusedAsync(Refusal.UnknownProject, RuleCast.AddTo(987654));
        await RefusedAsync(Refusal.IncompleteRule, RuleCast.AddTo(Cast.ProjectId));
        await RefusedAsync(Refusal.UnknownSection, RuleCast.AddTo(archive, own));

        Assert.Equal(["Archive", "Secret launch", "Spring release"], (await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct)).Projects.Select(project => project.Name));
    }

    [Fact]
    public async Task A_project_that_changed_teams_or_was_deleted_since_is_skipped_with_the_reason()
    {
        long archive = await Cast.Lina.CreateProjectAsync("Archive", Cast.ArtId);
        long rule = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive), RuleCast.CreateIn(archive, new RuleNewTaskForm { Name = "Test" }));
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
            await db.Projects.Where(project => project.Id == archive).ExecuteUpdateAsync(setters => setters.SetProperty(project => project.TeamId, Cast.StudioId), Ct);

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.RuleProjectOfOtherTeam, Refusal.RuleProjectOfOtherTeam], await Rules.SkippedAsync(rule));
        Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Homes);
    }

    [Fact]
    public async Task A_section_removed_since_is_skipped_until_the_action_is_chosen_again()
    {
        long archive = await Cast.Mona.CreateProjectAsync("Archive", Cast.ArtId);
        long done = await Rules.AddSectionAsync("Done", archive);
        RuleActionForm create = RuleCast.CreateIn(archive, new RuleNewTaskForm { Name = "Test" });
        create.SectionId = done;
        long rule = await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(archive, done), create);
        await Cast.Workspace.Server.Api<IProjectService>(Cast.Mona.Browser).RemoveSectionAsync(new RemoveSectionForm { OwnerId = archive, SectionId = done }, Ct);

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownSection, Refusal.UnknownSection], await Rules.SkippedAsync(rule));
        TaskDetail left = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal((1, 0), (left.Homes.Count, left.RelatedTasks?.Items.Count ?? 0));

        RuleForm form = RuleForm.From(Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules), Cast.ProjectId);
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(Cast.Mona, form));
        form.Actions = [RuleCast.AddTo(archive)];
        await Rules.MakeAsync(Cast.Mona, form);
        await AddAsync("Ink");
        Assert.Equal([null], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_project_named_by_a_rule_is_left_unnamed_for_a_reader_who_may_not_read_it()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Rules.MakeAsync(("Hand over", RuleCast.Added), RuleCast.AddTo(secret));

        Assert.Equal(["Secret launch"], (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Choices.Projects.Select(project => project.Name));
        Assert.Empty((await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct)).Choices.Projects);
    }

    private Task RefusedAsync(Refusal expected, RuleActionForm action) => TestWorkspace.AssertRefusedAsync(expected, () => Rules.MakeAsync(("Hand over", RuleCast.Added), action));
}

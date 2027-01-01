using System.Text.RegularExpressions;
using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.Import;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Import;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whether a query asks about each row alone, rather than look it up in a list of ids beside another condition or to leave it out.</summary>
public sealed partial class IdListQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    private long _project;

    [Theory]
    [InlineData(FilterField.Project)]
    [InlineData(FilterField.Section)]
    [InlineData(FilterField.Tag)]
    [InlineData(FilterField.RelatedTo)]
    [InlineData(FilterField.CustomField)]
    public async Task A_filter_on_what_has_none_asks_each_task_alone(FilterField field)
    {
        TestWorkspace.Member mona = await FillAsync();
        bool isCustom = field == FilterField.CustomField;
        FilterCondition none = new() { Field = field, Operator = isCustom ? FilterOperator.IsEmpty : FilterOperator.Is, HasNone = !isCustom, CustomName = isCustom ? "Size" : null, CustomKind = isCustom ? CustomFieldKind.Text : null };

        await AssertAskingAloneAsync(() => Workspace.Server.Api<ISearchService>(mona.Browser).SearchAsync(new SearchForm { Where = new FilterGroup { Conditions = [none] } }, Ct));

        Assert.Equal(0, Queries.OfPattern(CountedThroughEveryListing()));
    }

    /// <summary>The one list left is of the people who decided in the project.</summary>
    [Theory]
    [InlineData("flat", "")]
    [InlineData("", "hero")]
    public async Task A_search_of_the_Decisions_of_a_project_asks_about_each_alone(string text, string source)
    {
        TestWorkspace.Member mona = await FillAsync();
        ProjectDecisionsQuery query = new() { ProjectId = _project, Text = text, Source = source };

        await Queries.OfAsync(() => Workspace.Server.Api<IProjectDecisionsService>(mona.Browser).GetAsync(query, Ct));

        Assert.Equal(1, Queries.OfPattern(LookedUpInList()));
    }

    [Fact]
    public async Task The_Rules_that_name_a_task_or_a_subtask_are_found_without_asking_every_task()
    {
        TestWorkspace.Member mona = await FillAsync();
        long task = await mona.QuickAddAsync(_project, "Sketch the hero");

        await AssertAskingAloneAsync(() => Workspace.Server.Api<IRuleUseService>(mona.Browser).FindRulesAndFormsUsingAsync(RuleUseQuery.Of(RuleThing.Task, task), Ct));
    }

    [Fact]
    public async Task Removing_a_trial_finds_whose_Inboxes_it_reaches_without_asking_each_notice_about_every_task()
    {
        TestWorkspace.Member mona = await FillAsync();
        long task = await mona.QuickAddAsync(_project, "Sketch the hero");
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            ImportLoad trial = new() { Kind = ImportLoadKind.Trial, State = ImportLoadState.Finished, IsKept = true, StartedById = Workspace.Admin.Id };
            db.ImportLoads.Add(trial);
            await db.SaveChangesAsync(Ct);
            await db.Tasks.Where(added => added.Id == task).ExecuteUpdateAsync(set => set.SetProperty(added => added.ImportLoadId, trial.Id), Ct);
        }

        await Queries.OfAsync(() => Workspace.Server.Api<IImportLoadService>(Workspace.Admin.Browser).RemoveTrialAsync(Ct));

        Assert.Equal(1, Queries.OfPattern(NoticesOfTasks()));
        Assert.Equal(0, Queries.OfPattern(NoticesOfTasksOrGoals()));
    }

    [GeneratedRegex(@"^SELECT count\(\*\)::int\s+FROM tasks AS \w+\s[\s\S]*UNION")]
    private static partial Regex CountedThroughEveryListing();

    [GeneratedRegex(@"FROM inbox_items AS \w+\s+WHERE \w+\.task_id IN \(")]
    private static partial Regex NoticesOfTasks();

    [GeneratedRegex(@"\) OR \w+\.goal_id IN \(")]
    private static partial Regex NoticesOfTasksOrGoals();

    /// <summary>A row looked up in a list of ids beside another condition, or left out by one.</summary>
    [GeneratedRegex(@"\b(OR|NOT) \w+\.\w+ (NOT )?IN \(\s*SELECT|\bNOT IN \(\s*SELECT|\w+\.\w+ IN \(\s*SELECT(?>[^()]+|\((?<open>)|\)(?<-open>))*(?(open)(?!))\) OR\b")]
    private static partial Regex LookedUpInList();

    private async Task AssertAskingAloneAsync(Func<Task> call)
    {
        int sent = await Queries.OfAsync(call);

        Assert.NotEqual(0, sent);
        Assert.Equal(0, Queries.OfPattern(LookedUpInList()));
    }

    /// <summary>Adds a team with Mona in it and a project of hers with a Custom field; answers her.</summary>
    private async Task<TestWorkspace.Member> FillAsync()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await mona.CreateProjectAsync("Spring release", art);
        await mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Text }, Ct);
        return mona;
    }
}

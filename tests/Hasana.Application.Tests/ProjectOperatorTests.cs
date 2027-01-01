using Hasana.Application.Filtering;
using Hasana.Application.Search;
using Hasana.Domain.Projects;

namespace Hasana.Application.Tests;

/// <summary>The Tasks | Projects switch typed as <c>find:</c>, the operators of a filter of projects, and how a filter of projects is written into a search link.</summary>
public sealed class ProjectOperatorTests
{
    private static readonly IReadOnlyDictionary<string, SearchOperator> NAMES = SearchOperators.EnglishNames;

    [Fact]
    public void Find_projects_switches_the_filter_and_the_operators_after_and_before_it_mean_project_conditions()
    {
        SearchTyped typed = TypedConditions.Tasks.Extract("team:me release find:projects is:late status:at-risk finish:+3d kind:backlog owner:me start:today", NAMES);
        FilterGroup? where = typed.Within(null);

        Assert.Equal("release", typed.Words);
        Assert.Equal(FilterOf.Projects, where!.Of);
        Assert.Equal(
            [FilterField.ProjectTeam, FilterField.ProjectLate, FilterField.ProjectStatus, FilterField.TargetFinish, FilterField.ProjectKind, FilterField.ProjectOwner, FilterField.ProjectStartDate],
            where.Conditions.Select(condition => condition.Field));
        Assert.Equal([nameof(StatusUpdateValue.AtRisk)], where.Conditions[2].Values);
        Assert.Equal([nameof(ProjectKind.Backlog)], where.Conditions[4].Values);
        Assert.True(FilterRules.IsValid(where));
    }

    [Fact]
    public void Switching_kinds_drops_the_other_kind_s_conditions_and_find_tasks_on_tasks_changes_nothing()
    {
        FilterGroup tasks = new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["rig"] }] };
        FilterGroup projects = new() { Of = FilterOf.Projects, Conditions = [new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }] };

        FilterGroup toProjects = TypedConditions.Tasks.Extract("find:projects", NAMES).Within(tasks)!;
        FilterGroup? toTasks = TypedConditions.Projects.Extract("find:tasks", NAMES).Within(projects);
        FilterGroup? stays = TypedConditions.Tasks.Extract("find:tasks", NAMES).Within(tasks);

        Assert.Equal((FilterOf.Projects, 0), (toProjects.Of, toProjects.Conditions.Count));
        Assert.Equal((FilterOf.Tasks, 0), (toTasks!.Of, toTasks.Conditions.Count));
        Assert.Same(tasks, stays);
    }

    [Fact]
    public void Operators_the_kind_lacks_stay_in_the_words()
    {
        SearchTyped onProjects = TypedConditions.Projects.Extract("assignee:me due:today is:blocked", NAMES);
        SearchTyped onTasks = TypedConditions.Tasks.Extract("kind:backlog finish:today status:none is:sometime owner:me", NAMES);

        Assert.Equal(("assignee:me due:today is:blocked", 0), (onProjects.Words, onProjects.Conditions.Count));
        Assert.Equal(("kind:backlog finish:today status:none is:sometime owner:me", 0), (onTasks.Words, onTasks.Conditions.Count));
    }

    [Fact]
    public void Status_none_is_having_no_status_and_open_is_not_completed()
    {
        FilterCondition none = TypedConditions.Projects.ConditionOf(SearchOperator.Status, "NONE")!;
        FilterCondition open = TypedConditions.Projects.ConditionOf(SearchOperator.Is, "open")!;

        Assert.Equal((FilterField.ProjectStatus, FilterOperator.Is, true), (none.Field, none.Operator, none.HasNone));
        Assert.Equal((FilterField.ProjectCompleted, true), (open.Field, open.IsNo));
        Assert.Equal(SearchOperators.NONE, TypedConditions.ValueOf(none)?.Text);
        Assert.Equal(SearchOperators.OPEN, TypedConditions.ValueOf(open)?.Text);
        Assert.Equal(["on-track", "at-risk", "off-track", "on-hold", "complete", "dropped", "none"], TypedConditions.Projects.ValuesOf(SearchOperator.Status).Select(value => value.Text));
        Assert.Equal(["tasks", "projects"], TypedConditions.Tasks.ValuesOf(SearchOperator.Find).Select(value => value.Text));
    }

    [Fact]
    public void A_filter_of_projects_reopens_from_its_link_without_a_scope_and_an_older_link_opens_as_a_filter_of_tasks()
    {
        FilterGroup projects = new() { Of = FilterOf.Projects };
        string link = SearchAddress.Write(new SearchQuery(string.Empty, projects, new SearchScope(SearchScopeKind.Project, 3)));

        SearchQuery read = SearchAddress.Read(new Uri("https://hasana.test" + link).Query);
        SearchQuery older = SearchAddress.Read("?q=&filter=%7B%22conditions%22%3A%5B%7B%22field%22%3A%22Name%22%2C%22operator%22%3A%22Contains%22%2C%22values%22%3A%5B%22rig%22%5D%7D%5D%7D");

        Assert.True(read.IsProjectsOnly);
        Assert.False(read.IsTasksOnly);
        Assert.Null(read.Scope);
        Assert.Equal(FilterOf.Tasks, older.Where!.Of);
        Assert.True(older.IsTasksOnly);
        Assert.DoesNotContain("\"of\"", FilterAddress.Write(older.Where)!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_filter_never_mixes_task_and_project_conditions()
    {
        FilterGroup mixed = new()
        {
            Of = FilterOf.Projects,
            Groups = [new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] }],
        };
        FilterGroup projectInTasks = new() { Conditions = [new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }] };

        Assert.False(FilterRules.IsValid(mixed));
        Assert.False(FilterRules.IsValid(projectInTasks));
        Assert.Null(FilterAddress.Read(FilterAddress.Write(mixed)));
    }
}

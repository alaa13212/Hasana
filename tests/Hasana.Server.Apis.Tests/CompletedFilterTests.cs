using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

/// <summary>A filter that asks for completed tasks shows them whatever the completion filter says.</summary>
public sealed class CompletedFilterTests(PostgresContainer postgres) : ArtTeamCalendarTestsBase(postgres)
{
    private static readonly FilterCondition DONE = Status(FilterOperator.Is, WorkStatus.Done);
    private static readonly FilterCondition NAMED_OPEN = new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["Open"] };

    [Theory]
    [InlineData(ViewLayout.List, TaskFilter.Incomplete)]
    [InlineData(ViewLayout.List, TaskFilter.OpenAndRecentlyClosed)]
    [InlineData(ViewLayout.List, TaskFilter.CompletedOnly)]
    [InlineData(ViewLayout.Board, TaskFilter.Incomplete)]
    [InlineData(ViewLayout.Timeline, TaskFilter.Incomplete)]
    [InlineData(ViewLayout.Calendar, TaskFilter.Incomplete)]
    public async Task A_project_lists_the_completed_tasks_a_status_asks_for_those_from_before_the_window_too(ViewLayout layout, TaskFilter chosen)
    {
        await AddTasksAsync();

        ProjectDetail done = await ReadAsync(new ProjectQuery { Layout = layout, Filter = chosen, Where = All(DONE) });
        ProjectDetail both = await ReadAsync(new ProjectQuery { Layout = layout, Filter = chosen, Where = All(Status(FilterOperator.Is, WorkStatus.ToDo, WorkStatus.Done)) });

        Assert.Equal(["Old", "Recent"], Names(done));
        Assert.Equal(["Old", "Open", "Recent"], Names(both));
        Assert.Equal((chosen, true), (done.Filter, done.IsCompletedAsked));
    }

    [Theory]
    [InlineData(WorkStatus.Approved)]
    [InlineData(WorkStatus.Rejected)]
    public async Task Approved_and_Rejected_are_completed_statuses_too(WorkStatus status)
    {
        long task = await AddAsync("Judged");
        await Cast.Workspace.SetStatusDirectlyAsync(task, status);

        Assert.Equal(["Judged"], Names(await ReadAsync(new ProjectQuery { Filter = TaskFilter.Incomplete, Where = All(Status(FilterOperator.Is, status)) })));
    }

    [Theory]
    [InlineData(FilterOperator.Is, RelativeDay.On, "Old")]
    [InlineData(FilterOperator.Before, RelativeDay.Today, "Old")]
    [InlineData(FilterOperator.OnOrAfter, RelativeDay.On, "Old,Recent")]
    [InlineData(FilterOperator.IsNotEmpty, null, "Old,Recent")]
    public async Task A_day_of_completion_asks_for_completed_tasks(FilterOperator asked, RelativeDay? day, string names)
    {
        await AddTasksAsync();
        FilterCondition completed = new() { Field = FilterField.CompletedOn, Operator = asked, Date = day is { } kind ? new FilterDate { Kind = kind, On = kind == RelativeDay.On ? TODAY : null } : null };

        Assert.Equal(names.Split(','), Names(await ReadAsync(new ProjectQuery { Filter = TaskFilter.Incomplete, Where = All(completed) })));
    }

    [Fact]
    public async Task What_does_not_ask_for_completed_tasks_leaves_the_completion_filter_as_it_is()
    {
        await AddTasksAsync();
        FilterGroup[] filters =
        [
            All(NAMED_OPEN),
            All(Status(FilterOperator.IsNot, WorkStatus.InProgress)),
            All(Status(FilterOperator.IsNot, WorkStatus.Done)),
            All(Status(FilterOperator.Is, WorkStatus.ToDo)),
            All(new FilterCondition { Field = FilterField.CompletedOn, Operator = FilterOperator.IsEmpty }),
            All(new FilterCondition { Field = FilterField.CompletedOn, Operator = FilterOperator.Is }),
            new() { IsAny = true, Conditions = [DONE, NAMED_OPEN] },
            new() { Conditions = [], Groups = [new FilterGroup { IsAny = true, Conditions = [DONE, NAMED_OPEN] }] },
        ];

        foreach (FilterGroup filter in filters)
        {
            ProjectDetail read = await ReadAsync(new ProjectQuery { Filter = TaskFilter.Incomplete, Where = filter });
            Assert.Equal(["Open"], Names(read));
            Assert.False(read.IsCompletedAsked);
        }

        Assert.Empty(Names(await ReadAsync(new ProjectQuery { Filter = TaskFilter.Incomplete, Where = new FilterGroup { Groups = [All(DONE)] } })));
        Assert.Equal(["Open"], Names(await ReadAsync(new ProjectQuery { Filter = TaskFilter.Incomplete })));
        Assert.False((await ReadAsync(new ProjectQuery { Filter = TaskFilter.All, Where = All(DONE) })).IsCompletedAsked);
    }

    [Fact]
    public async Task The_calendars_of_My_Tasks_and_a_team_follow()
    {
        await AddTasksAsync();
        ITaskCalendarService calendars = Cast.Workspace.Server.Api<ITaskCalendarService>(Cast.Mona.Browser);

        Assert.Equal(["Old", "Recent"], await NamesAsync(All(DONE)));
        Assert.Equal(["Open"], await NamesAsync(All(Status(FilterOperator.IsNot, WorkStatus.Done))));
        Assert.Equal(["Open"], await NamesAsync(new FilterGroup { IsAny = true, Conditions = [DONE, NAMED_OPEN] }));

        async Task<List<string>> NamesAsync(FilterGroup where)
        {
            CalendarQuery query = new() { From = TODAY, To = TODAY.AddDays(60), IsOpenOnly = true, Where = where };
            List<string> mine = Ordered((await calendars.GetMineAsync(query, Ct)).Tasks.Select(shown => shown.Task.Name));
            Assert.Equal(mine, Ordered((await calendars.GetOfTeamAsync(Cast.ArtId, query, Ct)).Select(shown => shown.Task.Name)));
            return mine;
        }
    }

    private static FilterGroup All(FilterCondition condition) => new() { Conditions = [condition] };

    private static FilterCondition Status(FilterOperator asked, params WorkStatus[] statuses) =>
        new() { Field = FilterField.Status, Operator = asked, Values = statuses.Select(status => status.ToString()).ToList() };

    private static List<string> Names(ProjectDetail detail) => Ordered(detail.Sections.SelectMany(section => section.Tasks).Select(task => task.Name));

    private static List<string> Ordered(IEnumerable<string> names) => names.Order(StringComparer.Ordinal).ToList();

    private async Task<ProjectDetail> ReadAsync(ProjectQuery query)
    {
        query.ProjectId = Cast.ProjectId;
        return await Cast.Mona.Projects.GetProjectAsync(query, Ct);
    }

    private Task<long> AddAsync(string name) => Cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = name, OwnDueDate = THURSDAY });

    /// <summary>Adds an open task, one completed today and, 20 days on, one completed then.</summary>
    private async Task AddTasksAsync()
    {
        long old = await AddAsync("Old");
        long recent = await AddAsync("Recent");
        await AddAsync("Open");
        await Cast.Workspace.SetStatusDirectlyAsync(old, WorkStatus.Done);
        Cast.MoveTo(TODAY.AddDays(20));
        await Cast.Workspace.SetStatusDirectlyAsync(recent, WorkStatus.Done);
    }
}

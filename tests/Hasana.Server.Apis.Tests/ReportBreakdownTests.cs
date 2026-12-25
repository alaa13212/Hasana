using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Reports;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The table of a Report and the tasks behind its numbers. The clock starts on Tuesday 8 December 2026 at noon, and Friday and Saturday are outside the work week.</summary>
public sealed class ReportBreakdownTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly ReportGroupBy BY_TAG = new(ReportGrouping.Tag);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private EngineeringCast _teams = null!;

    private ArtReviewersCast Cast => _teams.Art;

    private ReportSubject Art => new(ReportSubjectKind.Team, Cast.ArtId);

    private ReportSubject Project => new(ReportSubjectKind.Project, Cast.ProjectId);

    public async ValueTask InitializeAsync() => _teams = await EngineeringCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    [Fact]
    public async Task A_task_with_two_tags_counts_in_the_row_of_each_and_once_in_all()
    {
        long both = await DoneTaskAsync("Sketch the hero", 9);
        await TagAsync(both, "Hero art");
        await TagAsync(both, "Urgent");
        long one = await DoneTaskAsync("Sketch the villain", 13);
        await TagAsync(one, "Urgent");
        await DoneTaskAsync("Sketch the sky", 14);

        WorkReport report = await ReadAsync(Cast.Mona, (Project, BY_TAG));

        Assert.Equal([("Urgent", ReportRowKind.Named, 2), ("Hero art", ReportRowKind.Named, 1), (null, ReportRowKind.None, 1)], RowsOf(report));
        Assert.Equal(3, report.Tasks.Completed);
        Assert.Equal(["Sketch the villain", "Sketch the hero"], await NamesAsync(Cast.Mona, Of(Project, report) with { By = BY_TAG, Row = report.Breakdown!.Rows[0].Key }));
    }

    [Fact]
    public async Task The_table_starts_by_what_fits_the_report_and_ignores_a_grouping_that_does_not()
    {
        ReportGroupBy byProject = new(ReportGrouping.Project);
        Assert.Equal(ReportGrouping.Project, (await ReadAsync(Cast.Lina, Art)).Breakdown!.By.Grouping);
        Assert.Equal(ReportGrouping.ReviewType, (await ReadAsync(Cast.Lina, (Project, byProject))).Breakdown!.By.Grouping);
        Assert.Equal(ReportGrouping.Project, (await Reports(Cast.Mona).GetMineAsync(new ReportQuery(), Ct)).Breakdown!.By.Grouping);

        await Cast.Workspace.CreateTeamAsync("Characters", Cast.ArtId);

        Assert.Equal(ReportGrouping.Team, (await ReadAsync(Cast.Lina, Art)).Breakdown!.By.Grouping);
        Assert.Equal(byProject, (await ReadAsync(Cast.Lina, (Art, byProject))).Breakdown!.By);
    }

    [Fact]
    public async Task Each_team_that_had_a_task_has_a_row_with_its_own_part_and_the_list_shows_that_part()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        GoTo(9);
        await Cast.Mona.HandOffAsync(task, _teams.TeamId);
        GoTo(10);
        await _teams.Omar.AssignAsync(task, _teams.Omar.Id);
        GoTo(14);
        await CompleteAsync(_teams.Omar, task);
        ReportGroupBy byTeam = new(ReportGrouping.Team);

        WorkReport report = await ReadAsync(Cast.Mona, (Project, byTeam));

        Assert.Equal([("Art", TimeSpan.FromDays(1)), ("Engineering", TimeSpan.FromDays(2))], report.Breakdown!.Rows.Select(row => (row.Name, row.Tasks.Typical)));
        ReportCondition engineering = Of(Project, report) with { By = byTeam, Row = report.Breakdown.Rows[1].Key };
        Assert.Equal(TimeSpan.FromDays(2), Assert.Single((await ListAsync(Cast.Mona, engineering)).Tasks.Items).Reported!.Time);
        Assert.Equal(TimeSpan.FromDays(1), Assert.Single((await ListAsync(Cast.Mona, engineering with { Number = ReportNumber.IntakeWait })).Tasks.Items).Reported!.Time);
    }

    [Fact]
    public async Task Private_projects_share_one_row_and_what_is_found_only_there_stands_under_private()
    {
        long open = await DoneTaskAsync("Sketch the hero", 9);
        await TagAsync(open, "Urgent");
        await DoneSecretAsync("Secret", "Urgent");
        await DoneSecretAsync("Also secret", "Hush");

        WorkReport byProject = await ReadAsync(Cast.Sara, (Art, new ReportGroupBy(ReportGrouping.Project)));
        WorkReport byTag = await ReadAsync(Cast.Sara, (Art, BY_TAG));

        Assert.Equal([("Spring release", ReportRowKind.Named, 1), (null, ReportRowKind.Private, 2)], RowsOf(byProject));
        Assert.Equal([("Urgent", ReportRowKind.Named, 2), (null, ReportRowKind.Private, 1)], RowsOf(byTag));
        SearchResults all = await ListAsync(Cast.Sara, Of(Art, byTag));
        Assert.Equal(2, all.Remainder!.PrivateTasks);
        Assert.Equal(["Sketch the hero"], all.Tasks.Items.Select(task => task.Name));
    }

    [Fact]
    public async Task A_dropdown_field_is_matched_by_name_across_projects()
    {
        long other = await Cast.Mona.CreateProjectAsync("Summer release", Cast.ArtId);
        await DoneWithAsync(Cast.ProjectId, ("Size", "Large"));
        await DoneWithAsync(other, ("size", "large"));
        await DoneTaskAsync("Sketch the sky", 14);

        WorkReport report = await ReadAsync(Cast.Lina, (Art, new ReportGroupBy(ReportGrouping.Field, "SIZE")));

        Assert.Equal([new ReportGroupBy(ReportGrouping.Field, "Size")], report.Breakdown!.Groupings.Where(by => by.Grouping == ReportGrouping.Field));
        Assert.Equal([("Large", ReportRowKind.Named, 2), (null, ReportRowKind.None, 1)], RowsOf(report));
    }

    [Fact]
    public async Task Tasks_and_reviews_group_by_their_review_type_and_the_tasks_with_none_last()
    {
        long asked = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.RequestApprovalAsync(asked, Cast.Sara);
        long decided = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Pick a hero");
        await Cast.Mona.AskDecidedAsync(decided, ("Which one?", Cast.Sara));
        await DoneTaskAsync("Sketch the sky", 9);

        IReadOnlyList<ReportRow> rows = (await ReadAsync(Cast.Mona, Project)).Breakdown!.Rows;

        Assert.Equal([(ReviewKind.WorkReview, 0, 1), (ReviewKind.DecisionRequest, 0, 1), (null, 1, 0)],
            rows.OrderBy(row => row.Key.Kind).ThenBy(row => row.Key.TypeAndKind?.Kind).Select(row => (row.Key.TypeAndKind?.Kind, row.Tasks.Completed, row.Reviews.Asked)));
    }

    [Fact]
    public async Task Late_reviews_open_each_one_counted_with_who_when_how_long_and_how_late()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sara, Cast.Huda);
        GoTo(9);
        await ApproveAsync(Cast.Sara, task);
        GoTo(14);

        WorkReport report = await ReadAsync(Cast.Lina, Project);
        SearchResults late = await ListAsync(Cast.Lina, Of(Project, report) with { Number = ReportNumber.Late });
        SearchResults asked = await ListAsync(Cast.Lina, Of(Project, report) with { Number = ReportNumber.Asked });

        ReportedReview review = Assert.Single(Assert.Single(late.Tasks.Items).Reported!.Reviews);
        Assert.Equal(("Huda Karim", HasanaServer.START, TimeSpan.FromDays(4), 2, true), (review.Asked.Name, review.AskedAt, review.Time, review.DaysLate, review.IsWaiting));
        Assert.Equal(["Huda Karim", "Sara Nasser"], Assert.Single(asked.Tasks.Items).Reported!.Reviews.Select(one => one.Asked.Name));
    }

    [Fact]
    public async Task A_review_routed_on_tells_when_it_reached_the_person_named_and_counts_from_when_it_was_first_asked()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { TeamId = Cast.ArtId }] }, Ct);
        GoTo(13);
        await Cast.Lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = task, DeliverableId = await Cast.Lina.FirstDeliverableIdAsync(task), TargetId = Cast.Sara.Id }, Ct);
        GoTo(14);
        await ApproveAsync(Cast.Sara, task);

        WorkReport report = await ReadAsync(Cast.Lina, Project);
        SearchResults answered = await ListAsync(Cast.Lina, Of(Project, report) with { Number = ReportNumber.Answered });

        ReportedReview review = Assert.Single(Assert.Single(answered.Tasks.Items).Reported!.Reviews);
        Assert.Equal(("Sara Nasser", HasanaServer.START.AddDays(5), TimeSpan.FromDays(1)), (review.Asked.Name, review.AskedAt, review.Time));
        Assert.Equal((1, TimeSpan.FromDays(4)), (report.Reviews.Asked, report.Reviews.TypicalAnswer));
    }

    [Fact]
    public async Task Reviews_of_other_reviewers_are_left_out_of_the_list_and_counted_and_their_own_row_is_refused()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch the hero");
        await Cast.Mona.RequestApprovalAsync(task, Cast.Sara, Cast.Huda);
        GoTo(14);

        WorkReport report = await ReadAsync(Cast.Sara, Project);
        ReportCondition late = Of(Project, report) with { Number = ReportNumber.Late };
        SearchResults list = await ListAsync(Cast.Sara, late);

        Assert.Equal((2, true), (report.Reviews.Late, report.Reviews.Listed.Holds(ReportNumber.Late)));
        Assert.Equal(default, report.Awaited!.Rows.Single(row => row.Reviewer.Kind == ReviewerKind.Others).Figures.Listed);
        Assert.Equal(("Sara Nasser", 1), (Assert.Single(Assert.Single(list.Tasks.Items).Reported!.Reviews).Asked.Name, list.Remainder!.OtherReviews));
        Assert.Single((await ListAsync(Cast.Sara, late with { Reviewer = Named(Cast.Sara) })).Tasks.Items);
        await AssertNotShownAsync(Cast.Sara, late with { Reviewer = Named(Cast.Huda) });
        await AssertNotShownAsync(Cast.Sara, late with { Reviewer = new Reviewer(ReviewerKind.Others, null, null) });
        await AssertNotShownAsync(Cast.Sara, late with { Reviewer = new Reviewer(ReviewerKind.FormerMembers, null, null) });
    }

    [Fact]
    public async Task Reviews_a_team_gives_open_those_asked_of_its_people_on_any_work()
    {
        long theirs = await _teams.Omar.QuickAddOwnAsync(await _teams.Omar.CreateProjectAsync("Engine", _teams.TeamId), "Build the hero");
        await _teams.Omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = theirs, Deliverables = [new DeliverableForm { TeamId = Cast.ArtId }] }, Ct);
        await Cast.Lina.Reviews.RouteDeliverableAsync(new RouteDeliverableForm { TaskId = theirs, DeliverableId = await Cast.Lina.FirstDeliverableIdAsync(theirs), TargetId = Cast.Sara.Id }, Ct);
        ReportCondition given = Of(Art, await ReadAsync(Cast.Lina, Art)) with { Number = ReportNumber.Waiting, IsGiven = true };

        Assert.Equal(["Build the hero"], await NamesAsync(Cast.Lina, given));
        Assert.Empty(await NamesAsync(Cast.Lina, given with { IsGiven = false }));
        Assert.Equal(["Build the hero"], await NamesAsync(Cast.Lina, given with { Reviewer = Named(Cast.Sara) }));
        await AssertNotShownAsync(Cast.Lina, given with { Subject = Project });
    }

    [Fact]
    public async Task A_shared_list_is_worked_out_under_the_rights_of_whoever_opens_it()
    {
        await DoneTaskAsync("Sketch the hero", 9);
        ReportCondition own = new() { PersonId = Cast.Mona.Id, Dates = (await ReadAsync(Cast.Mona, Project)).Dates };

        Assert.Equal(["Sketch the hero"], await NamesAsync(Cast.Mona, own));
        await AssertNotShownAsync(Cast.Lina, own);
        await AssertNotShownAsync(Cast.Mona, own with { By = BY_TAG, Row = ReportRowKey.Of(TestWorkspace.UNKNOWN_ID) });
        await AssertNotShownAsync(Cast.Mona, new ReportCondition());
        await TestWorkspace.AssertRefusedAsync(Refusal.ReportNotAllowed, () => ListAsync(_teams.Omar, own with { PersonId = null, Subject = Art }));
        long hidden = await _teams.Omar.CreateProjectAsync("Hidden", (_teams.TeamId, ItemVisibility.Private));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => ListAsync(Cast.Mona, own with { PersonId = null, Subject = new ReportSubject(ReportSubjectKind.Project, hidden) }));
    }

    [Fact]
    public async Task The_list_keeps_its_dates_takes_more_words_and_starts_with_the_longest()
    {
        for (int number = 1; number <= 10; number++)
            await DoneTaskAsync($"Sketch {number}", 9 + number / 10);

        WorkReport report = await ReadAsync(Cast.Mona, Project);
        ReportCondition all = Of(Project, report);
        GoTo(31);
        await DoneTaskAsync("Sketch the sequel", 31);

        Assert.Equal(10, (await ListAsync(Cast.Mona, all)).Tasks.Total);
        Assert.Equal(TimeSpan.FromDays(1), (await ListAsync(Cast.Mona, all)).Tasks.Items[0].Reported!.Time);
        Assert.Equal(["Sketch 7"], (await Search(Cast.Mona).SearchAsync(new SearchForm { Text = "7", Report = all }, Ct)).Tasks.Items.Select(task => task.Name));
        Assert.Equal("Spring release", (await Search(Cast.Mona).NameAsync(new SearchNameForm { Report = all }, Ct)).NameOf(FilterValueType.Project, Cast.ProjectId));
    }

    private static List<(string? Name, ReportRowKind Kind, int Completed)> RowsOf(WorkReport report) =>
        report.Breakdown!.Rows.Select(row => (row.Name, row.Key.Kind, row.Tasks.Completed)).ToList();

    private static ReportCondition Of(ReportSubject subject, WorkReport report) => new() { Subject = subject, Dates = report.Dates };

    private static Reviewer Named(TestWorkspace.Member person) => new(ReviewerKind.Person, person.Id, null);

    private void GoTo(int day) => Cast.Workspace.Server.Clock.Advance(HasanaServer.START.AddDays(day - HasanaServer.START.Day) - Cast.Workspace.Server.Clock.GetUtcNow());

    private IReportService Reports(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<IReportService>(Cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private ISearchService Search(TestWorkspace.Member reader) => Cast.Workspace.Server.Api<ISearchService>(Cast.Workspace.Server.CreateSessionBrowser(reader.Id));

    private Task<WorkReport> ReadAsync(TestWorkspace.Member reader, ReportSubject subject) => ReadAsync(reader, (subject, null));

    private Task<WorkReport> ReadAsync(TestWorkspace.Member reader, (ReportSubject Subject, ReportGroupBy? By) report)
    {
        ReportQuery query = new() { By = report.By };
        return report.Subject.Kind == ReportSubjectKind.Team ? Reports(reader).GetTeamAsync(report.Subject.Id, query, Ct) : Reports(reader).GetProjectAsync(report.Subject.Id, query, Ct);
    }

    private Task<SearchResults> ListAsync(TestWorkspace.Member reader, ReportCondition condition) => Search(reader).SearchAsync(new SearchForm { Report = condition }, Ct);

    private async Task<IEnumerable<string>> NamesAsync(TestWorkspace.Member reader, ReportCondition condition) => (await ListAsync(reader, condition)).Tasks.Items.Select(task => task.Name);

    private Task AssertNotShownAsync(TestWorkspace.Member reader, ReportCondition condition) =>
        TestWorkspace.AssertRefusedAsync(Refusal.ReportNumberNotShown, () => ListAsync(reader, condition));

    /// <summary>A task of Mona's in the project, given to her now and completed at noon on <paramref name="day" />, when the clock is left.</summary>
    private async Task<long> DoneTaskAsync(string name, int day)
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, name);
        GoTo(day);
        await CompleteAsync(Cast.Mona, task);
        return task;
    }

    /// <summary>A task with the tag <paramref name="tag" /> in a new private project of Engineering, which Mona completes.</summary>
    private async Task DoneSecretAsync(string project, string tag)
    {
        long secret = await _teams.Omar.CreateProjectAsync(project, (_teams.TeamId, ItemVisibility.Private));
        long task = await _teams.Omar.QuickAddAsync(secret, "Hidden work");
        await _teams.Omar.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = tag }, Ct);
        await _teams.Omar.AssignTeamAsync(task, Cast.ArtId);
        await Cast.Lina.AssignAsync(task, Cast.Mona.Id);
        await CompleteAsync(Cast.Mona, task);
    }

    /// <summary>A task of Mona's, completed with the option of <paramref name="value" /> in a new dropdown field.</summary>
    private async Task DoneWithAsync(long projectId, (string Field, string Option) value)
    {
        long size = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = projectId, Name = value.Field, Kind = CustomFieldKind.Dropdown, OptionNames = [value.Option] }, Ct);
        long optionId = (await Cast.Mona.Fields.GetProjectFieldsAsync(projectId, Ct)).Single(item => item.Id == size).Options.Single().Id;
        long task = await Cast.Mona.QuickAddOwnAsync(projectId, "Sized");
        await Cast.Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = size, OptionId = optionId }, Ct);
        await CompleteAsync(Cast.Mona, task);
    }

    private Task TagAsync(long task, string name) => Cast.Mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = name }, Ct);

    private static Task CompleteAsync(TestWorkspace.Member by, long task) => by.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

    private static async Task ApproveAsync(TestWorkspace.Member by, long task) =>
        await by.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await by.FirstDeliverableIdAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
}

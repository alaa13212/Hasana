using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The columns and Portfolio fields of Launches, a Public portfolio of Art that lists its Public Spring release and Private Zeppelin and nests its Public
///     Spring and Private Board only: Lina leads Art, Mona is a member of it and created the projects, and Omar belongs to no team.
/// </summary>
public sealed class PortfolioColumnTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _release;
    private long _zeppelin;
    private long _launches;
    private long _spring;
    private long _board;
    private DateOnly _today;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _today = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _release = await _mona.CreateProjectAsync("Spring release", _art);
        _zeppelin = await _mona.CreateProjectAsync("Zeppelin", (_art, ItemVisibility.Private));
        _launches = await CreatePortfolioAsync("Launches", ItemVisibility.Public);
        _spring = await CreatePortfolioAsync("Spring", ItemVisibility.Public);
        _board = await CreatePortfolioAsync("Board only", ItemVisibility.Private);
        await ListAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [_release, _zeppelin], AddedPortfolioIds = [_spring, _board] });
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_new_portfolio_shows_the_five_default_columns_and_an_editor_shows_and_hides_columns_for_every_reader()
    {
        Assert.Equal([PortfolioColumn.OwningTeam, PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LateTasks, PortfolioColumn.LastStatusUpdate],
            (await ReadAsync(_omar)).Columns);

        await ShowAsync(_mona, PortfolioColumn.WaitingInIntake);
        await ShowAsync(_mona, PortfolioColumn.StartDate);
        await ShowAsync(_mona, PortfolioColumn.StartDate);
        await Portfolios(_mona).SetColumnShownAsync(new PortfolioColumnForm { PortfolioId = _launches, Column = PortfolioColumn.LateTasks }, Ct);

        Assert.Equal([PortfolioColumn.OwningTeam, PortfolioColumn.ProjectOwner, PortfolioColumn.MilestoneProgress, PortfolioColumn.LastStatusUpdate, PortfolioColumn.StartDate, PortfolioColumn.WaitingInIntake],
            (await ReadAsync(_omar)).Columns);
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => ShowAsync(_omar, PortfolioColumn.LateTasks));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolioColumn, () => ShowAsync(_mona, (PortfolioColumn)99));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio,
            () => Portfolios(_omar).SetColumnShownAsync(new PortfolioColumnForm { PortfolioId = _board, Column = PortfolioColumn.StartDate, IsShown = true }, Ct));
    }

    [Fact]
    public async Task A_project_row_tells_its_owner_milestones_late_tasks_last_status_update_start_date_and_tasks_in_Intake()
    {
        DateOnly start = _today.AddDays(-20);
        await _mona.Projects.SetOwnerAsync(new ProjectOwnerForm { ProjectId = _release, PersonId = _lina.Id }, Ct);
        await _mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = _release, Start = new DateUpdate(start) }, Ct);
        long reached = await MilestoneAsync("Alpha", _today.AddDays(-5));
        await SetStatusAsync(reached, WorkStatus.Done);
        await RejectAsync(await MilestoneAsync("Dropped", _today.AddDays(1)));
        await MilestoneAsync("Launch", _today.AddDays(30));
        long beta = await MilestoneAsync("Beta", _today.AddDays(10));
        await DueAsync(await _mona.QuickAddAsync(_release, "Late one"), _today.AddDays(-1));
        long lateButDone = await _mona.QuickAddAsync(_release, "Late but done");
        await DueAsync(lateButDone, _today.AddDays(-1));
        await SetStatusAsync(lateButDone, WorkStatus.Done);
        await _mona.AssignTeamAsync(await _mona.QuickAddAsync(_release, "For Art"), _art);
        await _mona.AssignTeamAsync(await _mona.QuickAddAsync(_release, "For Art too"), _art);
        DateTimeOffset postedAt = _workspace.Server.Clock.GetUtcNow();
        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _release, Title = "Week", Value = StatusUpdateValue.OnTrack }, Ct);

        PortfolioDetail seen = await ReadAsync(_omar);

        PortfolioProjectRow row = Assert.Single(seen.Projects);
        Assert.Equal(("Art", "Lina Haddad"), (row.TeamName, row.Facts.Owner!.Name));
        Assert.Equal(new MilestoneProgress(3, 1, new MilestoneView(beta, "Beta", _today.AddDays(10), IsReached: false, IsLate: false)), row.Facts.Milestones);
        Assert.Equal((1, postedAt, start, 2), (row.Facts.LateTaskCount, row.Facts.LastStatusUpdateAt, row.Facts.StartDate, row.Facts.WaitingInIntakeCount));
        Assert.Equal("Art", Assert.Single(seen.Portfolios).TeamName);
    }

    [Fact]
    public async Task A_Backlog_has_no_milestones_status_update_or_start_date_and_counts_the_tasks_it_lists_as_a_project_with_none_counts_zero()
    {
        long chores = await _mona.CreateBacklogAsync("Chores", _art);
        await DueAsync(await _mona.QuickAddAsync(chores, "Sweep"), _today.AddDays(-3));
        await ListAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [chores] });

        PortfolioDetail seen = await ReadAsync(_omar);

        PortfolioProjectFacts backlog = seen.Projects.Single(row => row.ProjectId == chores).Facts;
        Assert.Equal((null, 1, null, null, 0), (backlog.Milestones, backlog.LateTaskCount, backlog.LastStatusUpdateAt, backlog.StartDate, backlog.WaitingInIntakeCount));
        PortfolioProjectFacts empty = seen.Projects.Single(row => row.ProjectId == _release).Facts;
        Assert.Equal((MilestoneProgress.None, 0, null, 0), (empty.Milestones, empty.LateTaskCount, empty.LastStatusUpdateAt, empty.WaitingInIntakeCount));
    }

    [Fact]
    public async Task Each_item_takes_a_value_for_each_kind_of_field_in_this_portfolio_only_and_clears_it()
    {
        long note = await FieldAsync("Note", CustomFieldKind.Text);
        long budget = await FieldAsync("Budget", CustomFieldKind.Number);
        long risk = await DropdownAsync("Risk", "Low", "High");
        PortfolioDetail empty = await ReadAsync(_mona);
        long item = ItemOf(empty, _release);
        long nested = empty.Portfolios.Single(row => row.PortfolioId == _spring).ItemId;
        long high = empty.Fields.Single(field => field.Id == risk).Options.Single(option => option.Name == "High").Id;
        await ListAsync(new PortfolioItemsForm { PortfolioId = _spring, AddedProjectIds = [_release] });

        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = note, Text = " Board asked " });
        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Number = 12.5m });
        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = risk, OptionId = high });
        await SetAsync(new PortfolioFieldValueForm { ItemId = nested, FieldId = budget, Number = 40 });

        PortfolioDetail seen = await ReadAsync(_omar);
        Assert.Equal(["Note", "Budget", "Risk"], seen.Fields.Select(field => field.Name));
        Assert.Equal([new(note, "Board asked", null, null), new(budget, null, 12.5m, null), new(risk, null, null, high)], Assert.Single(seen.Projects).Values.OrderBy(value => value.FieldId));
        Assert.Equal([new PortfolioFieldAnswer(budget, null, 40, null)], Assert.Single(seen.Portfolios).Values);
        Assert.Empty((await ReadAsync(_mona)).Projects.Single(row => row.ProjectId == _zeppelin).Values);
        Assert.Empty(Assert.Single((await Portfolios(_omar).GetPortfolioAsync(_spring, Ct)).Projects).Values);

        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Number = 13 });
        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = note, Text = " " });
        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = risk });

        Assert.Equal([new PortfolioFieldAnswer(budget, null, 13, null)], Assert.Single((await ReadAsync(_omar)).Projects).Values);
    }

    [Theory]
    [InlineData(CustomFieldKind.Date)]
    [InlineData(CustomFieldKind.Duration)]
    public async Task A_date_or_a_duration_field_is_refused(CustomFieldKind kind)
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownFieldKind, () => FieldAsync("Ship by", kind));

        Assert.Empty((await ReadAsync(_mona)).Fields);
    }

    [Fact]
    public async Task A_value_is_refused_for_the_wrong_kind_an_item_not_listed_or_not_readable_and_anyone_who_may_not_change_the_portfolio()
    {
        long budget = await FieldAsync("Budget", CustomFieldKind.Number);
        long risk = await DropdownAsync("Risk", "Low");
        PortfolioDetail portfolio = await ReadAsync(_mona);
        long item = ItemOf(portfolio, _release);
        long hiddenBoard = await CreatePortfolioAsync("Hidden", ItemVisibility.Private);
        long hiddenField = await Fields(_mona).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = hiddenBoard, Name = "Hidden" }, Ct);
        long air = await _workspace.CreateTeamAsync("Air");
        TestWorkspace.Member rami = await _workspace.AddPersonToAsync("Rami Saleh", (air, TeamRole.Lead));
        long airSecret = await rami.CreateProjectAsync("Air secret", (air, ItemVisibility.Private));
        await rami.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = airSecret, PersonId = _lina.Id }, Ct);
        await Portfolios(_lina).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [airSecret] }, Ct);
        long unreadable = ItemOf(await ReadAsync(_lina), airSecret);
        await ListAsync(new PortfolioItemsForm { PortfolioId = _spring, AddedProjectIds = [_release] });
        long elsewhere = Assert.Single((await Portfolios(_mona).GetPortfolioAsync(_spring, Ct)).Projects).ItemId;

        await RefusedAsync(Refusal.InvalidFieldValue, new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Text = "twelve" });
        await RefusedAsync(Refusal.InvalidFieldValue, new PortfolioFieldValueForm { ItemId = item, FieldId = risk, OptionId = -1 });
        await RefusedAsync(Refusal.PortfolioItemNotListed, new PortfolioFieldValueForm { ItemId = elsewhere, FieldId = budget, Number = 1 });
        await RefusedAsync(Refusal.PortfolioItemNotListed, new PortfolioFieldValueForm { ItemId = unreadable, FieldId = budget, Number = 1 });
        await RefusedAsync(Refusal.UnknownField, new PortfolioFieldValueForm { ItemId = item, FieldId = -1, Number = 1 });
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed,
            () => Fields(_omar).SetValueAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Number = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField,
            () => Fields(_omar).SetValueAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = hiddenField, Text = "Mine" }, Ct));
    }

    [Fact]
    public async Task Fields_are_created_renamed_reordered_and_deleted_with_their_values_by_editors_only()
    {
        long note = await FieldAsync("Note", CustomFieldKind.Text);
        long risk = await DropdownAsync("Risk", "Low", "High");
        PortfolioDetail before = await ReadAsync(_mona);
        long item = ItemOf(before, _release);
        IReadOnlyList<CustomFieldOptionSummary> options = before.Fields.Single(field => field.Id == risk).Options;
        await SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = risk, OptionId = options[1].Id });

        await Fields(_mona).EditFieldAsync(new EditPortfolioFieldForm
        {
            FieldId = risk,
            Name = "Exposure",
            Options = [new FieldOptionAnswer(options[1].Id, "Severe"), new FieldOptionAnswer(null, "Unknown"), new FieldOptionAnswer(options[0].Id, "Low")],
        }, Ct);
        await Fields(_mona).MoveFieldAsync(new MovePortfolioFieldForm { FieldId = risk, Places = -1 }, Ct);

        PortfolioDetail changed = await ReadAsync(_omar);
        Assert.Equal(["Exposure", "Note"], changed.Fields.Select(field => field.Name));
        Assert.Equal(["Severe", "Unknown", "Low"], changed.Fields[0].Options.Select(option => option.Name));
        Assert.Equal(options[1].Id, Assert.Single(Assert.Single(changed.Projects).Values).OptionId);

        await TestWorkspace.AssertRefusedAsync(Refusal.DuplicateFieldName, () => FieldAsync("note", CustomFieldKind.Text));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingFieldOptions, () => DropdownAsync("Stage"));
        await TestWorkspace.AssertRefusedAsync(Refusal.FieldOptionRemoved,
            () => Fields(_mona).EditFieldAsync(new EditPortfolioFieldForm { FieldId = risk, Name = "Risk", Options = [new FieldOptionAnswer(options[0].Id, "Low")] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => Fields(_omar).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = _launches, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => Fields(_omar).DeleteFieldAsync(note, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Fields(_omar).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = _board, Name = "Mine" }, Ct));

        await Fields(_mona).DeleteFieldAsync(risk, Ct);

        PortfolioDetail after = await ReadAsync(_omar);
        Assert.Equal(["Note"], after.Fields.Select(field => field.Name));
        Assert.Empty(Assert.Single(after.Projects).Values);
    }

    [Fact]
    public async Task An_editor_saves_the_Dropdown_a_portfolio_opens_grouped_by_for_every_reader_and_saves_it_ungrouped_again()
    {
        long risk = await DropdownAsync("Risk", "Low", "High");
        Assert.Null((await ReadAsync(_omar)).GroupFieldId);

        await GroupAsync(_mona, risk);
        Assert.Equal(risk, (await ReadAsync(_omar)).GroupFieldId);
        Assert.Equal(risk, (await ReadAsync(_lina)).GroupFieldId);

        await GroupAsync(_lina, null);
        Assert.Null((await ReadAsync(_omar)).GroupFieldId);
    }

    [Fact]
    public async Task A_grouping_is_refused_by_a_field_that_is_no_Dropdown_or_another_portfolios_and_from_anyone_who_may_not_change_the_portfolio()
    {
        long note = await FieldAsync("Note", CustomFieldKind.Text);
        long budget = await FieldAsync("Budget", CustomFieldKind.Number);
        long risk = await DropdownAsync("Risk", "Low", "High");
        long elsewhere = await Fields(_mona).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = _spring, Name = "Stage", Kind = CustomFieldKind.Dropdown, OptionNames = ["Early"] }, Ct);

        foreach (long refused in (long[])[note, budget, elsewhere, long.MaxValue])
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownField, () => GroupAsync(_mona, refused));

        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => GroupAsync(_omar, risk));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_omar).SetGroupingAsync(new PortfolioGroupingForm { PortfolioId = _board }, Ct));
        Assert.Null((await ReadAsync(_omar)).GroupFieldId);
    }

    [Fact]
    public async Task Deleting_the_field_a_portfolio_opens_grouped_by_leaves_it_ungrouped()
    {
        long risk = await DropdownAsync("Risk", "Low", "High");
        await GroupAsync(_mona, risk);

        await Fields(_mona).DeleteFieldAsync(risk, Ct);

        Assert.Null((await ReadAsync(_omar)).GroupFieldId);
        await GroupAsync(_mona, await DropdownAsync("Stage", "Early"));
        await Portfolios(_lina).DeletePortfolioAsync(_launches, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => ReadAsync(_mona));
    }

    [Fact]
    public async Task Grouping_by_a_field_as_it_is_deleted_leaves_the_portfolio_ungrouped()
    {
        long risk = await DropdownAsync("Risk", "Low", "High");

        await Task.WhenAll(GroupUnlessGoneAsync(), Fields(_lina).DeleteFieldAsync(risk, Ct));

        PortfolioDetail seen = await ReadAsync(_omar);
        Assert.Null(seen.GroupFieldId);
        Assert.Empty(seen.Fields);

        async Task GroupUnlessGoneAsync()
        {
            try
            {
                await GroupAsync(_mona, risk);
            }
            catch (RefusedException refused)
            {
                Assert.Equal(Refusal.UnknownField, refused.Reason);
            }
        }
    }

    [Fact]
    public async Task Taking_an_item_out_of_the_portfolio_drops_its_values()
    {
        long note = await FieldAsync("Note", CustomFieldKind.Text);
        await SetAsync(new PortfolioFieldValueForm { ItemId = ItemOf(await ReadAsync(_mona), _release), FieldId = note, Text = "Board asked" });

        await ListAsync(new PortfolioItemsForm { PortfolioId = _launches, RemovedProjectIds = [_release] });
        await ListAsync(new PortfolioItemsForm { PortfolioId = _launches, AddedProjectIds = [_release] });

        Assert.Empty(Assert.Single((await ReadAsync(_omar)).Projects).Values);
    }

    [Fact]
    public async Task Two_editors_setting_one_value_at_once_leave_one_of_the_two()
    {
        long budget = await FieldAsync("Budget", CustomFieldKind.Number);
        long item = ItemOf(await ReadAsync(_mona), _release);

        await Task.WhenAll(
            Fields(_mona).SetValueAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Number = 1 }, Ct),
            Fields(_lina).SetValueAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = budget, Number = 2 }, Ct));

        Assert.Contains(Assert.Single(Assert.Single((await ReadAsync(_omar)).Projects).Values).Number, new decimal?[] { 1, 2 });
    }

    [Fact]
    public async Task A_column_a_field_an_option_a_grouping_and_a_value_each_reach_a_reader_watching_the_portfolio()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, _launches), signal.SignalAsync);
        long risk = 0;

        await AssertReachesAsync(signal, () => ShowAsync(_mona, PortfolioColumn.StartDate));
        await AssertReachesAsync(signal, async () => risk = await DropdownAsync("Risk", "Low"));
        CustomFieldOptionSummary low = (await ReadAsync(_mona)).Fields[0].Options[0];
        await AssertReachesAsync(signal, () => Fields(_mona).EditFieldAsync(
            new EditPortfolioFieldForm { FieldId = risk, Name = "Risk", Options = [new FieldOptionAnswer(low.Id, "Slight")] }, Ct));
        await AssertReachesAsync(signal, () => GroupAsync(_mona, risk));
        long item = ItemOf(await ReadAsync(_mona), _release);
        await AssertReachesAsync(signal, () => SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = risk, OptionId = low.Id }));
        await AssertReachesAsync(signal, () => SetAsync(new PortfolioFieldValueForm { ItemId = item, FieldId = risk }));
        await AssertReachesAsync(signal, () => Fields(_mona).DeleteFieldAsync(risk, Ct));
    }

    [Fact]
    public async Task A_Dropdown_of_a_portfolio_has_five_hundred_options_at_most()
    {
        string[] names = Enumerable.Range(1, 501).Select(number => $"Option {number}").ToArray();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFieldOptions, () => DropdownAsync("Size", names));

        long size = await DropdownAsync("Size", names[..500]);
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFieldOptions, async () =>
        {
            IReadOnlyList<CustomFieldOptionSummary> options = (await ReadAsync(_mona)).Fields.Single(field => field.Id == size).Options;
            await Fields(_mona).EditFieldAsync(new EditPortfolioFieldForm { FieldId = size, Name = "Size", Options = [.. options.Select(option => new FieldOptionAnswer(option.Id, option.Name)), new FieldOptionAnswer(null, names[^1])] }, Ct);
        });
    }

    private static async Task AssertReachesAsync(ChangeSignal signal, Func<Task> change)
    {
        await signal.DrainAsync();
        await change();
        await signal.WaitAsync();
    }

    private static long ItemOf(PortfolioDetail portfolio, long projectId) => portfolio.Projects.Single(row => row.ProjectId == projectId).ItemId;

    private async Task<long> MilestoneAsync(string name, DateOnly due)
    {
        long task = await _mona.QuickAddAsync(_release, name);
        await _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task, IsMilestone = true }, Ct);
        await DueAsync(task, due);
        return task;
    }

    private Task DueAsync(long taskId, DateOnly due) => _lina.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, due), Ct);

    private Task SetStatusAsync(long taskId, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private async Task RejectAsync(long taskId)
    {
        await _mona.RequestApprovalAsync(taskId, _lina);
        await _lina.Reviews.GiveVerdictAsync(
            new VerdictForm { TaskId = taskId, DeliverableId = await _lina.FirstDeliverableIdAsync(taskId), Round = 1, Verdict = Verdict.Reject, Comment = "Cut it" }, Ct);
        await SetStatusAsync(taskId, WorkStatus.Rejected);
    }

    private Task<long> CreatePortfolioAsync(string name, ItemVisibility visibility) =>
        Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = _art, Visibility = visibility }, Ct);

    private Task ListAsync(PortfolioItemsForm form) => Portfolios(_mona).ChangeItemsAsync(form, Ct);

    private Task<PortfolioDetail> ReadAsync(TestWorkspace.Member person) => Portfolios(person).GetPortfolioAsync(_launches, Ct);

    private Task ShowAsync(TestWorkspace.Member person, PortfolioColumn column) =>
        Portfolios(person).SetColumnShownAsync(new PortfolioColumnForm { PortfolioId = _launches, Column = column, IsShown = true }, Ct);

    private Task GroupAsync(TestWorkspace.Member person, long? fieldId) =>
        Portfolios(person).SetGroupingAsync(new PortfolioGroupingForm { PortfolioId = _launches, FieldId = fieldId }, Ct);

    private Task<long> FieldAsync(string name, CustomFieldKind kind) =>
        Fields(_mona).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = _launches, Name = name, Kind = kind }, Ct);

    private Task<long> DropdownAsync(string name, params string[] options) =>
        Fields(_mona).CreateFieldAsync(new NewPortfolioFieldForm { PortfolioId = _launches, Name = name, Kind = CustomFieldKind.Dropdown, OptionNames = options }, Ct);

    private Task SetAsync(PortfolioFieldValueForm form) => Fields(_mona).SetValueAsync(form, Ct);

    private Task RefusedAsync(Refusal refusal, PortfolioFieldValueForm form) => TestWorkspace.AssertRefusedAsync(refusal, () => SetAsync(form));

    private IPortfolioService Portfolios(TestWorkspace.Member person) => _workspace.Server.Api<IPortfolioService>(person.Browser);

    private IPortfolioFieldService Fields(TestWorkspace.Member person) => _workspace.Server.Api<IPortfolioFieldService>(person.Browser);
}

using Hasana.Application.Attachments;
using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class FilterTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;

    private DateOnly Today => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_condition_on_words_asks_for_every_one_however_many()
    {
        string[] words = Enumerable.Range(1, 25).Select(number => $"word{number}x").ToArray();
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Notes" }, Ct);
        long whole = await _mona.QuickAddAsync(_project, string.Join(' ', words));
        long part = await _mona.QuickAddAsync(_project, string.Join(' ', words[..24]));
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = whole, FieldId = field, Text = string.Join(' ', words) }, Ct);
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = part, FieldId = field, Text = string.Join(' ', words[..24]) }, Ct);

        Assert.Equal([whole], await FindAsync(_mona, All(Says(FilterField.Name, string.Join(' ', words)))));
        Assert.Equal([whole], await FindAsync(_mona, All(new FilterCondition { Field = FilterField.CustomField, Operator = FilterOperator.Contains, CustomName = "Notes", CustomKind = CustomFieldKind.Text, Values = [string.Join(' ', words)] })));
    }

    [Fact]
    public async Task And_and_or_groups_combine_conditions_and_a_condition_still_missing_its_value_is_ignored()
    {
        long cape = await TaskOfAsync(_mona, "Rig the cape");
        long walk = await TaskOfAsync(_mona, "Judge the walk");
        long boots = await TaskOfAsync(_sara, "Paint the boots");

        FilterGroup either = Any(Is(FilterField.Assignee, _sara.Id), Says(FilterField.Name, "cape"));
        FilterGroup both = new()
        {
            Conditions = [Is(FilterField.Assignee, _mona.Id), new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Is }],
            Groups = [Any(Says(FilterField.Name, "walk"), Says(FilterField.Name, "boots"))],
        };
        FilterGroup neither = All(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = ["me"] });

        Assert.Equal(Sorted(cape, boots), await FindAsync(_mona, either));
        Assert.Equal([walk], await FindAsync(_mona, both));
        Assert.Equal([boots], await FindAsync(_mona, neither));
        Assert.Equal(Sorted(cape, walk, boots), await FindAsync(_mona, All(Says(FilterField.Name, ""))));
        Assert.Equal(Sorted(cape, walk, boots), await FindAsync(_mona, All(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is })));
    }

    [Fact]
    public async Task Relative_dates_follow_today_and_the_working_week()
    {
        long sunday = await TaskOfAsync(_mona, "Sunday");
        long saturday = await TaskOfAsync(_mona, "Saturday");
        long next = await TaskOfAsync(_mona, "Next week");
        long none = await TaskOfAsync(_mona, "Undated");
        DateOnly weekStart = Today.AddDays(-(int)Today.DayOfWeek);
        await SetDueAsync(sunday, weekStart);
        await SetDueAsync(saturday, weekStart.AddDays(6));
        await SetDueAsync(next, weekStart.AddDays(7));

        Assert.Equal(Sorted(sunday, saturday), await FindAsync(_mona, All(Due(FilterOperator.Is, new FilterDate { Kind = RelativeDay.ThisWeek }))));
        Assert.Equal([next], await FindAsync(_mona, All(Due(FilterOperator.Is, new FilterDate { Kind = RelativeDay.NextWeek }))));
        Assert.Equal([next], await FindAsync(_mona, All(Due(FilterOperator.After, new FilterDate { Kind = RelativeDay.ThisWeek }))));
        Assert.Equal(Sorted(next, saturday), await FindAsync(_mona, All(Due(FilterOperator.OnOrAfter, new FilterDate { Kind = RelativeDay.DaysAhead, Count = weekStart.AddDays(6).DayNumber - Today.DayNumber }))));
        Assert.Equal([none], await FindAsync(_mona, All(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsEmpty })));
        Assert.Equal(Sorted(sunday, saturday, next, none), await FindAsync(_mona, All(new FilterCondition { Field = FilterField.CreatedOn, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.ThisMonth } })));
    }

    [Fact]
    public async Task Custom_fields_of_one_name_and_kind_are_one_filter_across_the_projects_I_read_and_tags_and_followers_filter()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", _art);
        long first = await DropdownAsync((_project, "Size"), "Falcon", "Hawk");
        long second = await DropdownAsync((other, "size"), "falcon", "Eagle");
        long spring = await TaskOfAsync(_mona, "Spring");
        long autumn = await _mona.QuickAddAsync(other, "Autumn");
        long plain = await TaskOfAsync(_mona, "Plain");
        await SetOptionAsync(spring, (_project, first, "Falcon"));
        await SetOptionAsync(autumn, (other, second, "falcon"));
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = plain, Name = "Urgent" }, Ct);
        await _sara.Followers.FollowTaskAsync(autumn, Ct);

        FilterChoices choices = await Filters(_mona).GetChoicesAsync(null, Ct);
        FilterCustomField size = Assert.Single(choices.Fields);
        FilterChoices inside = await Filters(_mona).GetChoicesAsync(other, Ct);
        TagSummary tag = Assert.Single(choices.Tags);
        FilterCondition falcon = new() { Field = FilterField.CustomField, Operator = FilterOperator.Is, CustomName = "SIZE", CustomKind = CustomFieldKind.Dropdown, Values = ["FALCON"] };

        Assert.Equal("Size", size.Name);
        Assert.Equal(["Falcon", "Hawk", "Eagle"], size.Options);
        Assert.Equal(["falcon", "Eagle"], Assert.Single(inside.Fields).Options);
        Assert.Empty(inside.Tags);
        Assert.Empty(inside.Projects);
        Assert.Equal(Sorted(spring, autumn), await FindAsync(_mona, All(falcon)));
        Assert.Equal([plain], await FindAsync(_mona, All(Is(FilterField.Tag, tag.Id))));
        Assert.Equal([autumn], await FindAsync(_mona, All(Is(FilterField.Follower, _sara.Id))));
        Assert.Equal([autumn], await FindAsync(_mona, All(Is(FilterField.Project, other))));
        Assert.Equal([spring], await InProjectAsync(_mona, new ProjectQuery { ProjectId = _project, Where = All(falcon) }));
    }

    [Fact]
    public async Task An_archived_project_is_marked_and_named_only_to_who_may_read_it()
    {
        long old = await _mona.CreateProjectAsync("Old launch", _art);
        long secret = await _lead.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = old, IsArchived = true }, Ct);
        await _lead.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = secret, IsArchived = true }, Ct);
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Aziz", (await _workspace.CreateTeamAsync("Audio"), TeamRole.Member));

        IReadOnlyList<FilterChoice> projects = (await Filters(outsider).GetChoicesAsync(null, Ct)).Projects;

        Assert.Equal([("Old launch", true), ("Spring release", false)], projects.Select(project => (project.Name, project.IsArchived)));
    }

    [Fact]
    public async Task A_project_tells_its_members_and_whoever_a_task_in_it_is_assigned_to_from_the_others()
    {
        TestWorkspace.Member done = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
        TestWorkspace.Member elsewhere = await _workspace.AddPersonToAsync("Layla Noor", (_art, TeamRole.Member));
        long quiet = await _mona.CreateProjectAsync("Quiet release", _art);
        long parent = await _mona.QuickAddAsync(quiet, "Set up");
        long part = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Part" }, Ct);
        await _mona.AssignAsync(part, _sara.Id);
        await _mona.AssignAsync(parent, done.Id);
        await done.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = parent, Status = WorkStatus.Done }, Ct);
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = quiet, PersonId = _huda.Id }, Ct);
        await TaskOfAsync(elsewhere, "Of another project");

        FilterChoices choices = await Filters(_mona).GetChoicesAsync(quiet, Ct);

        long[] near = choices.ProjectPersonIds!.ToArray();
        Assert.Subset(near.ToHashSet(), new HashSet<long> { _sara.Id, done.Id, _huda.Id });
        Assert.DoesNotContain(elsewhere.Id, near);
        Assert.Contains(elsewhere.Id, choices.People.Select(person => person.Id));
        Assert.Null((await Filters(_mona).GetChoicesAsync(null, Ct)).ProjectPersonIds);
    }

    [Fact]
    public async Task A_private_projects_fields_are_not_offered_and_a_condition_on_one_narrows_nothing_for_someone_who_cannot_read_it()
    {
        long secret = await _lead.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long outsiderTeam = await _workspace.CreateTeamAsync("Audio");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Aziz", (outsiderTeam, TeamRole.Member));
        long field = await DropdownAsync((secret, "Mood"), "Dark");
        long task = await TaskOfAsync(_mona, "Shared");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await SetOptionAsync(task, (secret, field, "Dark"));
        FilterCondition mood = new() { Field = FilterField.CustomField, Operator = FilterOperator.Is, CustomName = "Mood", CustomKind = CustomFieldKind.Dropdown, Values = ["Dark"] };

        long plain = await TaskOfAsync(_mona, "Plain");

        Assert.Empty((await Filters(outsider).GetChoicesAsync(null, Ct)).Fields);
        Assert.Equal(Sorted(task, plain), await FindAsync(outsider, All(mood)));
        Assert.DoesNotContain("Secret", JsonSerializer.Serialize(await Search(outsider).SearchAsync(new SearchForm { Where = All(mood) }, Ct)));
        Assert.Equal([task], await FindAsync(_mona, All(mood)));
    }

    [Fact]
    public async Task A_task_has_the_project_section_tag_and_field_of_the_task_above_it_as_far_as_the_reader_may_read_them()
    {
        long secret = await _lead.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Aziz", (await _workspace.CreateTeamAsync("Audio"), TeamRole.Member));
        long section = await _lead.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Design" }, Ct);
        long secretSection = await _lead.Projects.AddSectionAsync(new NewSectionForm { ProjectId = secret, Name = "Hidden" }, Ct);
        long placed = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _project, SectionId = section, Name = "Placed" });
        long part = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = placed, Name = "Part" }, Ct);
        long loose = await _mona.QuickAddAsync(_project, "Loose");
        long hidden = await _lead.QuickAddAsync(new QuickAddForm { ProjectId = secret, SectionId = secretSection, Name = "Hidden" });
        long size = await DropdownAsync((_project, "Size"), "Large");
        await SetOptionAsync(part, (_project, size, "Large"));
        await SetOptionAsync(hidden, (secret, await DropdownAsync((secret, "Size"), "Large"), "Large"));
        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = part, Name = "Urgent" }, Ct);
        await _lead.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = hidden, Name = "Hush" }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TaskFollowers.Add(new TaskFollower { TaskId = hidden, PersonId = outsider.Id });
            await db.SaveChangesAsync(Ct);
        }

        long tag = Assert.Single((await Filters(outsider).GetChoicesAsync(null, Ct)).Tags).Id;
        (FilterCondition Named, long[] Found, long[] FoundByLead)[] cases =
        [
            (Is(FilterField.Project, _project), [placed, part, loose], [placed, part, loose, hidden]),
            (Is(FilterField.Section, section), [placed, part], [placed, part, hidden]),
            (Is(FilterField.Tag, tag), [part], [part, hidden]),
            (new FilterCondition { Field = FilterField.CustomField, Operator = FilterOperator.Is, CustomName = "Size", CustomKind = CustomFieldKind.Dropdown, Values = ["Large"] }, [part], [part, hidden]),
        ];
        long[] all = Sorted(placed, part, loose, hidden);

        foreach ((FilterCondition named, long[] found, long[] foundByLead) in cases)
        {
            Assert.Equal(Sorted(found), await FindAsync(outsider, All(named)));
            Assert.Equal(all.Except(found), await FindAsync(outsider, All(named.With(FilterOperator.IsNot))));
            Assert.Equal(Sorted(found), await FindAsync(outsider, All(None(named, FilterOperator.IsNot))));
            Assert.Equal(all.Except(found), await FindAsync(outsider, All(None(named, FilterOperator.Is))));
            Assert.Equal(Sorted([.. found, hidden]), await FindAsync(outsider, Any(None(named, FilterOperator.IsNot), Says(FilterField.Name, "Hidden"))));
            Assert.Equal(Sorted(foundByLead), await FindAsync(_lead, All(None(named, FilterOperator.IsNot))));
            Assert.Equal(all.Except(foundByLead), await FindAsync(_lead, All(None(named, FilterOperator.Is))));
        }
    }

    [Fact]
    public async Task One_value_that_is_gone_or_that_the_reader_may_not_read_makes_the_whole_condition_narrow_nothing()
    {
        long secret = await _lead.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Aziz", (await _workspace.CreateTeamAsync("Audio"), TeamRole.Member));
        long here = await TaskOfAsync(_mona, "Here");
        long elsewhere = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Other", _art), "Elsewhere");

        foreach (long unavailable in new[] { secret, TestWorkspace.UNKNOWN_ID })
        {
            foreach (FilterOperator compared in new[] { FilterOperator.Is, FilterOperator.IsNot })
            {
                FilterCondition either = new() { Field = FilterField.Project, Operator = compared, Values = [$"{_project}", $"{unavailable}"] };
                Assert.Equal(Sorted(here, elsewhere), await FindAsync(outsider, All(either)));
            }
        }

        Assert.Equal([here], await FindAsync(_lead, All(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{_project}", $"{secret}"] })));
    }

    [Fact]
    public async Task A_condition_naming_what_the_reader_may_not_read_is_answered_as_one_naming_what_does_not_exist()
    {
        long secret = await _lead.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long audio = await _workspace.CreateTeamAsync("Audio");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Omar Aziz", (audio, TeamRole.Member));
        long sounds = await outsider.CreateProjectAsync("Sounds", audio);
        long section = await _lead.Projects.AddSectionAsync(new NewSectionForm { ProjectId = secret, Name = "Hidden" }, Ct);
        long hidden = await _lead.QuickAddAsync(secret, "Hidden task");
        await _lead.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = hidden, Name = "Hush" }, Ct);
        long tag = Assert.Single((await Filters(_lead).GetChoicesAsync(secret, Ct)).Tags).Id;
        await DropdownAsync((secret, "Mood"), "Dark");
        long cape = await outsider.QuickAddAsync(sounds, "Rig the cape");
        long walk = await outsider.QuickAddAsync(sounds, "Judge the walk");
        await outsider.AssignAsync(cape, outsider.Id);
        await outsider.AssignAsync(walk, outsider.Id);
        FilterCondition Mood(string name) => new() { Field = FilterField.CustomField, Operator = FilterOperator.Is, CustomName = name, CustomKind = CustomFieldKind.Dropdown, Values = ["Dark"] };
        (FilterCondition Hidden, FilterCondition Missing)[] pairs =
        [
            (Is(FilterField.Project, secret), Is(FilterField.Project, TestWorkspace.UNKNOWN_ID)),
            (Is(FilterField.Section, section), Is(FilterField.Section, TestWorkspace.UNKNOWN_ID)),
            (Is(FilterField.Tag, tag), Is(FilterField.Tag, TestWorkspace.UNKNOWN_ID)),
            (Is(FilterField.RelatedTo, hidden), Is(FilterField.RelatedTo, TestWorkspace.UNKNOWN_ID)),
            (Mood("Mood"), Mood("Nowhere")),
        ];

        foreach (FilterCondition condition in pairs.SelectMany(pair => new[] { pair.Hidden, pair.Missing }))
        {
            foreach (FilterOperator compared in new[] { FilterOperator.Is, FilterOperator.IsNot })
            {
                condition.Operator = compared;
                Assert.Equal(Sorted(cape, walk), await FindAsync(outsider, All(condition)));
                Assert.Equal([cape], await FindAsync(outsider, All(condition, Says(FilterField.Name, "cape"))));
                Assert.Equal([cape], await FindAsync(outsider, Any(condition, Says(FilterField.Name, "cape"))));
                MyTasks mine = await _workspace.Server.Api<IMyWorkService>(outsider.Browser).GetMyTasksAsync(new MyTasksQuery { Where = All(condition) }, Ct);
                Assert.Equal(Sorted(cape, walk), mine.Groups.SelectMany(group => group.YourMove).Select(row => row.Task.Id).Order().ToArray());
            }

            Assert.True((await Filters(outsider).MarkUnavailableAsync(All(condition), null, Ct))!.Conditions.Single().IsUnavailable);
        }

        FilterGroup named = All(pairs.Select(pair => pair.Hidden).ToArray());
        Assert.All((await Filters(_lead).MarkUnavailableAsync(named, null, Ct))!.Conditions, condition => Assert.False(condition.IsUnavailable));
        Assert.True((await Filters(outsider).MarkUnavailableAsync(All(Is(FilterField.Project, secret)), _project, Ct))!.Conditions.Single().IsUnavailable);
    }

    [Fact]
    public async Task Waiting_on_me_is_my_move_my_owed_answers_and_questions_to_me_but_not_Intake()
    {
        long mine = await TaskOfAsync(_mona, "Mine");
        long paused = await TaskOfAsync(_mona, "Paused");
        await RequestAsync(paused, _sara);
        long owed = await TaskOfAsync(_sara, "Owed");
        await RequestAsync(owed, _mona);
        long decide = await TaskOfAsync(_sara, "Decide");
        await _sara.DecisionRequests.AskAsync(new() { TaskId = decide, Question = "Which?", DeciderId = _mona.Id }, Ct);
        long asked = await _mona.QuickAddAsync(_project, "Asked of me");
        await _mona.AssignTeamAsync(asked, _art);
        await Intake(_lead).AskRequesterAsync(new AskRequesterForm { TaskId = asked, Question = "Which size?" }, Ct);

        Assert.Equal(Sorted(mine, owed, decide, asked), await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
        Assert.Equal([asked], await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.RequestedByMe)));
        Assert.Equal([asked], await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.InMyTeamsIntake)));
    }

    [Fact]
    public async Task Waiting_on_me_leaves_a_task_with_one_deliverable_sent_back_and_another_with_reviewers_to_those_it_waits_for()
    {
        long task = await TaskOfAsync(_mona, "Sketch");
        await _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = task,
            Deliverables = [new DeliverableForm { Name = "Art", ReviewerIds = [_sara.Id] }, new DeliverableForm { Name = "Copy", ReviewerIds = [_lead.Id] }],
        }, Ct);
        long art = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == "Art").Id;
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = art, Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);

        Assert.Empty(await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
        Assert.Equal([task], await FindAsync(_lead, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
        Assert.Equal([task], await FindAsync(_mona, All(Is(FilterField.WhoMustAct, _lead.Id))));
    }

    [Fact]
    public async Task Waiting_on_me_counts_a_team_review_as_owed_by_its_lead_and_not_by_its_members()
    {
        long copy = await _workspace.CreateTeamAsync("Copy");
        TestWorkspace.Member writer = await _workspace.AddPersonToAsync("Omar Haddad", (copy, TeamRole.Member));
        TestWorkspace.Member copyLead = await _workspace.AddPersonToAsync("Lina Faris", (copy, TeamRole.Lead));
        long task = await TaskOfAsync(_mona, "Reviewed");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { TeamId = copy }] }, Ct);

        Assert.Equal([task], await FindAsync(copyLead, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
        Assert.Empty(await FindAsync(writer, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
        Assert.Empty(await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.WaitingOnMe)));
    }

    [Fact]
    public async Task Late_leaves_out_the_review_wait_and_the_waited_days_round_count_and_review_state_filter()
    {
        long late = await TaskOfAsync(_mona, "Late");
        long waiting = await TaskOfAsync(_mona, "Waiting");
        long plain = await TaskOfAsync(_mona, "Plain");
        await RequestAsync(waiting, _sara);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        await SetDueAsync(late, Today.AddDays(-1));
        await SetDueAsync(waiting, Today.AddDays(-1));

        Assert.Equal([late], await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.Late)));
        Assert.Equal([waiting], await FindAsync(_mona, All(Number(FilterField.ReviewWaitDays, (FilterOperator.AtLeast, 5)))));
        Assert.Equal(Sorted(late, plain), await FindAsync(_mona, All(Number(FilterField.ReviewWaitDays, (FilterOperator.Is, 0)))));
        Assert.Equal([waiting], await FindAsync(_mona, All(Number(FilterField.RoundCount, (FilterOperator.Is, 1)))));
        Assert.Equal([waiting], await FindAsync(_mona, All(Fixed(FilterField.ReviewState, nameof(ReviewState.Waiting)))));
        Assert.Equal(Sorted(late, plain), await FindAsync(_mona, All(Fixed(FilterField.ReviewState, nameof(ReviewState.NotAsked)))));
        Assert.Equal([waiting], await FindAsync(_mona, All(Is(FilterField.Reviewer, _sara.Id))));

        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = waiting, DeliverableId = await DeliverableOfAsync(waiting), Round = 1, Verdict = Verdict.RequestChanges, Comment = "Darker" }, Ct);

        Assert.Equal([waiting], await FindAsync(_mona, All(Fixed(FilterField.ReviewState, nameof(ReviewState.ChangesRequested)))));
        Assert.Equal([waiting], await FindAsync(_mona, All(Fixed(FilterField.Status, nameof(WorkStatus.ChangesRequested)))));
    }

    [Fact]
    public async Task Waited_days_count_working_days_only_over_review_and_decision_pauses_alike()
    {
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false }, Ct);
        long task = await TaskOfAsync(_mona, "Waiting");
        await RequestAsync(task, _sara);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal([task], await FindAsync(_mona, All(Number(FilterField.ReviewWaitDays, (FilterOperator.Is, 5)))));

        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await DeliverableOfAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
        await _mona.DecisionRequests.AskAsync(new() { TaskId = task, Question = "Which?", DeciderId = _sara.Id }, Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));

        Assert.Equal([task], await FindAsync(_mona, All(Number(FilterField.ReviewWaitDays, (FilterOperator.Is, 10)))));
        Assert.Equal([task], await FindAsync(_mona, All(Number(FilterField.RoundCount, (FilterOperator.AtMost, 1)), Number(FilterField.ReviewWaitDays, (FilterOperator.AtLeast, 10)))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stale_approvals_finds_an_approval_gone_stale_on_the_current_round_only_where_it_does_not_count(bool isKept)
    {
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false, ShouldCountStaleApprovals = isKept }, Ct);
        long task = await TaskOfAsync(_mona, "Sketch");
        await RequestAsync(task, _sara, _lead);
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = await DeliverableOfAsync(task), Round = 1, Verdict = Verdict.Approve }, Ct);
        Assert.Empty(await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.StaleApprovals)));

        DeliverableView deliverable = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0];
        await new AttachmentCalls(_workspace, _mona).Service.AddLinkAsync(
            new NewLinkForm { Place = new AttachmentPlace { TaskId = task, DeliverableId = deliverable.Id, Round = 1 }, Url = "https://drive.example/hero" }, Ct);

        Assert.Equal(isKept ? [] : [task], await FindAsync(_mona, ReadyFilters.Of(ReadyFilter.StaleApprovals)));
    }

    [Fact]
    public async Task Due_versus_Requested_date_has_three_values()
    {
        long after = await TaskOfAsync(_mona, "After");
        long within = await TaskOfAsync(_mona, "Within");
        long unasked = await TaskOfAsync(_mona, "Unasked");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            await db.Tasks.Where(task => task.Id == after).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, Today.AddDays(2)).SetProperty(task => task.RequestedDate, Today), Ct);
            await db.Tasks.Where(task => task.Id == within).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, Today).SetProperty(task => task.RequestedDate, Today), Ct);
        }

        Assert.Equal([after], await FindAsync(_mona, All(Fixed(FilterField.DueVersusRequested, nameof(DueVersusRequested.DueAfterRequested)))));
        Assert.Equal([within], await FindAsync(_mona, All(Fixed(FilterField.DueVersusRequested, nameof(DueVersusRequested.DueOnOrBeforeRequested)))));
        Assert.Equal([unasked], await FindAsync(_mona, All(Fixed(FilterField.DueVersusRequested, nameof(DueVersusRequested.NoRequestedDate)))));
    }

    [Fact]
    public async Task A_project_page_and_My_Tasks_are_narrowed_and_search_combines_words_with_the_filter()
    {
        long cape = await TaskOfAsync(_mona, "Rig the cape");
        long boots = await TaskOfAsync(_mona, "Rig the boots");
        long done = await TaskOfAsync(_mona, "Done cape");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        FilterGroup filter = All(Says(FilterField.Name, "cape"));

        MyTasks mine = await _workspace.Server.Api<IMyWorkService>(_mona.Browser).GetMyTasksAsync(new MyTasksQuery { Where = filter }, Ct);
        SearchResults found = await Search(_mona).SearchAsync(new SearchForm { Text = "rig", Where = filter }, Ct);

        Assert.Equal(Sorted(cape, done), await InProjectAsync(_mona, new ProjectQuery { ProjectId = _project, Where = filter }));
        Assert.Equal([cape], mine.YourMove.Select(row => row.Task.Id));
        Assert.Equal([done], mine.CompletedThisWeek.Select(row => row.Task.Id));
        Assert.Equal([cape], found.Tasks.Items.Select(task => task.Id));
        Assert.Equal(0, found.Projects.Total);
        _ = boots;
    }

    [Fact]
    public async Task A_date_condition_beside_another_is_answered_every_time_it_is_asked()
    {
        long cape = await TaskOfAsync(_mona, "Rig the cape");
        await SetDueAsync(cape, Today.AddDays(-1));
        FilterGroup filter = All(Is(FilterField.Assignee, _mona.Id), new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Before, Date = new FilterDate() });

        Assert.Equal([cape], await FindAsync(_mona, filter));
        Assert.Equal([cape], await FindAsync(_mona, filter));
    }

    [Fact]
    public async Task A_filter_too_large_or_with_a_comparison_its_field_does_not_take_is_refused()
    {
        FilterGroup deep = All();
        deep.Groups = [new FilterGroup { Groups = [new FilterGroup { Groups = [new FilterGroup()] }] }];
        FilterGroup wrong = All(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Before });

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(_mona, deep));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(_mona, wrong));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => FindAsync(_mona, All(Fixed(FilterField.Status, "Nope"))));
    }

    private static long[] Sorted(params long[] ids) => ids.Order().ToArray();

    private static FilterGroup All(params FilterCondition[] conditions) => new() { Conditions = [.. conditions] };

    private static FilterGroup Any(params FilterCondition[] conditions) => new() { IsAny = true, Conditions = [.. conditions] };

    private static FilterCondition Is(FilterField field, long id) => new() { Field = field, Operator = FilterOperator.Is, Values = [id.ToString()] };

    /// <summary>Whether a task has none in the field of <paramref name="condition" />.</summary>
    private static FilterCondition None(FilterCondition condition, FilterOperator filterOperator)
    {
        FilterCondition none = condition.Copy();
        (none.Operator, none.Values, none.HasNone) = (filterOperator, [], true);
        return none;
    }

    private static FilterCondition Says(FilterField field, string words) => new() { Field = field, Operator = FilterOperator.Contains, Values = [words] };

    private static FilterCondition Fixed(FilterField field, string value) => new() { Field = field, Operator = FilterOperator.Is, Values = [value] };

    private static FilterCondition Number(FilterField field, (FilterOperator Operator, int Value) test) => new() { Field = field, Operator = test.Operator, Values = [test.Value.ToString()] };

    private static FilterCondition Due(FilterOperator filterOperator, FilterDate date) =>
        new() { Field = FilterField.DueDate, Operator = filterOperator, Date = date };

    private ITaskFilterService Filters(TestWorkspace.Member member) => _workspace.Server.Api<ITaskFilterService>(member.Browser);

    private ISearchService Search(TestWorkspace.Member member) => _workspace.Server.Api<ISearchService>(member.Browser);

    private IIntakeService Intake(TestWorkspace.Member member) => _workspace.Server.Api<IIntakeService>(member.Browser);

    private async Task<long[]> FindAsync(TestWorkspace.Member member, FilterGroup filter) =>
        (await Search(member).SearchAsync(new SearchForm { Where = filter }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();

    private async Task<long[]> InProjectAsync(TestWorkspace.Member member, ProjectQuery query) =>
        (await member.Projects.GetProjectAsync(query, Ct)).Sections
        .SelectMany(section => section.Tasks).Select(task => task.Id).Order().ToArray();

    private async Task<long> TaskOfAsync(TestWorkspace.Member assignee, string name)
    {
        long task = await assignee.QuickAddAsync(_project, name);
        await assignee.AssignAsync(task, assignee.Id);
        return task;
    }

    private Task RequestAsync(long taskId, params TestWorkspace.Member[] reviewers) =>
        _huda.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = taskId, Deliverables = [new DeliverableForm { ReviewerIds = reviewers.Select(reviewer => reviewer.Id).ToList() }] }, Ct);

    private async Task<long> DeliverableOfAsync(long taskId) => (await _mona.Tasks.GetTaskAsync(taskId, Ct)).Review!.Deliverables[0].Id;

    private Task<long> DropdownAsync((long ProjectId, string Name) field, params string[] options) =>
        _lead.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = CustomFieldKind.Dropdown, OptionNames = options }, Ct);

    private async Task SetOptionAsync(long taskId, (long ProjectId, long FieldId, string Option) value)
    {
        CustomFieldSummary field = (await _lead.Fields.GetProjectFieldsAsync(value.ProjectId, Ct)).Single(item => item.Id == value.FieldId);
        await _lead.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = taskId, FieldId = field.Id, OptionId = field.Options.Single(option => option.Name == value.Option).Id }, Ct);
    }

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }
}

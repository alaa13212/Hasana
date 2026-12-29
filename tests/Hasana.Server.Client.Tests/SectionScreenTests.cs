using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class SectionScreenTests : LocalisedContextBase
{
    private const long RIGGING = 51;
    private const long CHECKS = 52;
    private const long SHIP = 32;

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _feed = new();
    private ProjectDetail _launch = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [.. DefaultServerAnswers.LAUNCH_DETAIL.Sections, new SectionView(SHIP, "Ship", [])],
    };

    public SectionScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), _launch);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with
            {
                SubtaskSections =
                [
                    new SectionView(null, null, [new TaskRow(41, "Skeleton", WorkStatus.Done, 0)]),
                    new SectionView(RIGGING, "Rigging", [new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)]),
                    new SectionView(CHECKS, "Checks", []),
                ],
            });
    }

    [Theory]
    [InlineData("en", "Remove the section \u2068Polish\u2069", "Move \u2068Polish\u2069. Drag it, or press the up and down arrow keys.")]
    [InlineData("ar", "إزالة القسم \u2068Polish\u2069", "نقل \u2068Polish\u2069. اسحبها أو استخدم سهمي الأعلى والأسفل.")]
    public void A_project_s_section_is_renamed_removed_and_moved_from_its_heading_in_the_list_and_on_the_board(string code, string remove, string move)
    {
        UseLanguage(code);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Assert.Equal("Polish", view.Find("#section-edit-31").TextContent.Trim());
            Assert.Equal(remove, view.Find("#section-remove-31").GetAttribute("aria-label"));
            Assert.Equal(move, view.Find("#section-handle-31").GetAttribute("aria-label"));
            Assert.Empty(view.FindAll("#section-handle-none, [id$=-up], [id$=-down]"));
            AssertFitsAPhone(view);
        }
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Removing_a_section_a_rule_uses_names_the_rule_first(string code)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Server.ClearCalls();
            view.Find("#section-remove-31").Click();

            Assert.Equal(DefaultServerAnswers.LAUNCH, view.AssertNamesRuleUse(Server, ("section-rules-rules", RuleThing.Section, [31])).ProjectId);
            Assert.Empty(Server.Sent<IProjectService, RemoveSectionForm>(service => service.RemoveSectionAsync(default!, default)));
            AssertFitsAPhone(view);

            view.Find("#section-rules-confirm").Click();
            Assert.Single(Server.Sent<IProjectService, RemoveSectionForm>(service => service.RemoveSectionAsync(default!, default)));
        }
    }

    [Theory]
    [InlineData("en", "Section \u2068Polish\u2069 removed. Any tasks it held are now in No section.")]
    [InlineData("ar", "أُزيل القسم \u2068Polish\u2069. أي مهام كانت فيه أصبحت بلا قسم.")]
    public async Task Removing_a_section_of_a_project_asks_nothing_and_offers_to_put_it_back(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Server.ClearCalls();
            int reads = 0;
            view.Render(parameters => parameters.Add(shown => shown.OnChanged, () => reads++));
            view.Find("#section-remove-31").Click();
            Assert.Contains(words, message.Markup, StringComparison.Ordinal);
            reads = 0;

            await message.Find("#undo-button").ClickAsync(new MouseEventArgs());

            Assert.Equal([(DefaultServerAnswers.LAUNCH, 31L)],
                Server.Sent<IProjectService, RemoveSectionForm>(service => service.RestoreSectionAsync(default!, default)).Select(sent => (sent.OwnerId, sent.SectionId)));
            view.WaitForAssertion(() => Assert.Equal(1, reads));
        }
    }

    [Theory]
    [InlineData("en", "Sort by section order to move tasks.")]
    [InlineData("ar", "رتّب حسب ترتيب القسم لنقل المهام.")]
    public async Task While_the_tasks_are_sorted_a_drop_within_a_section_says_why_not_and_one_into_another_moves_the_task(string code, string words)
    {
        UseLanguage(code);
        _launch = _launch with { Sort = TaskSort.DueDate, Sections = [.. DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS.Sections, new SectionView(SHIP, "Ship", [])] };
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Keep;

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Server.ClearCalls();
            said.Clear();
            SectionView from = _launch.Sections[0];

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(from.Tasks[0].Id, from.Id, 2)));

            Assert.Equal([words], said);
            Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(from.Tasks[0].Id, SHIP, 1)));

            Assert.Single(said);
            MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
            Assert.Equal((from.Tasks[0].Id, (long?)SHIP), (sent.TaskId, sent.SectionId));
        }

        void Keep(object? sender, string text) => said.Add(text);
    }

    [Fact]
    public void While_the_tasks_are_sorted_an_arrow_key_on_a_handle_moves_a_task_only_into_the_next_section()
    {
        UseLanguage("en");
        _launch = _launch with { Sort = TaskSort.PushCount, Sections = DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS.Sections };
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Keep;
        SectionView from = _launch.Sections[0];
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Showing(_launch));

        list.Find($"#task-handle-{from.Tasks[0].Id}").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal(["Sort by section order to move tasks."], said);
        Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));

        list.Find($"#task-handle-{from.Tasks[^1].Id}").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Single(said);
        Assert.NotEqual(from.Id, Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default))).SectionId);

        void Keep(object? sender, string text) => said.Add(text);
    }

    [Fact]
    public async Task A_section_of_a_project_sends_its_new_name_its_removal_and_how_far_it_moved()
    {
        UseLanguage("en");

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Server.ClearCalls();

            view.Find("#section-edit-31").Click();
            view.Find("#section-edit-31-name").Input("Finish");
            view.Find("#section-edit-31-name").KeyDown("Enter");
            view.Find("#section-handle-31").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
            view.Find("#section-handle-31").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(SHIP, null, 1, true)));
            view.Find("#section-remove-31").Click();

            RenameSectionForm renamed = Assert.Single(Server.Sent<IProjectService, RenameSectionForm>(service => service.RenameSectionAsync(default!, default)));
            Assert.Equal((DefaultServerAnswers.LAUNCH, 31L, "Finish"), (renamed.OwnerId, renamed.SectionId, renamed.Name));
            Assert.Equal([(31L, 1), (SHIP, -1)],
                Server.Sent<IProjectService, MoveSectionForm>(service => service.MoveSectionAsync(default!, default))
                    .Select(sent => (sent.SectionId, sent.Places)));
            Assert.Equal((DefaultServerAnswers.LAUNCH, 31L),
                Server.Sent<IProjectService, RemoveSectionForm>(service => service.RemoveSectionAsync(default!, default))
                    .Select(sent => (sent.OwnerId, sent.SectionId)).Single());
            Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));
        }
    }

    [Fact]
    public async Task A_task_dropped_into_the_group_in_no_section_just_after_a_live_update_hid_it_is_still_sent()
    {
        UseLanguage("en");
        ProjectDetail hidden = _launch with { Sections = [_launch.Sections[0] with { Tasks = [] }, _launch.Sections[1]] };

        foreach (IRenderedComponent<TaskArrangementBase> view in new IRenderedComponent<TaskArrangementBase>[]
                 {
                     Render<ListView>(parameters => parameters.Showing(hidden)),
                     Render<Board>(parameters => parameters.Showing(hidden)),
                 })
        {
            Server.ClearCalls();

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(DefaultServerAnswers.REVIEW_TASK, null, 1)));

            MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
            Assert.Equal((DefaultServerAnswers.REVIEW_TASK, (long?)null, (long?)null), (sent.TaskId, sent.SectionId, sent.NeighbourId));
        }
    }

    [Fact]
    public void Someone_who_may_not_change_a_project_gets_no_section_controls()
    {
        UseLanguage("en");
        _launch = _launch with { CanEdit = false };

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Assert.Empty(view.FindAll("[id^=section-handle], [id^=section-edit], [id^=section-remove]"));
            Assert.Contains("Polish", view.Markup);
        }
    }

    [Fact]
    public void A_refused_section_change_is_shown()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.RemoveSectionAsync(default!, default), Refusal.UnknownSection);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            view.Find("#section-remove-31").Click();

            Assert.Contains("This section no longer exists.", view.Find("[role=alert]").TextContent);
        }
    }

    [Fact]
    public void A_refused_subtask_section_change_is_shown()
    {
        UseLanguage("en");
        Server.Refuse<ISubtaskSectionService>(service => service.RemoveSectionAsync(default!, default), Refusal.UnknownSection);
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#subtask-section-remove-{CHECKS}").Click();

        Assert.Contains("This section no longer exists.", pane.Find("#subtasks-section [role=alert]").TextContent);
    }

    [Fact]
    public void A_section_s_new_name_being_typed_is_kept_when_someone_else_renames_it_and_an_untouched_one_follows()
    {
        UseLanguage("en");
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Showing(_launch));
        SectionView buffed = _launch.Sections[1] with { Name = "Buff" };
        list.Render(parameters => parameters.Add(view => view.Detail, _launch with { Sections = [_launch.Sections[0], buffed] }));
        Assert.Equal("Buff", list.Find("#section-edit-31").TextContent.Trim());
        list.Find("#section-edit-31").Click();
        list.Find("#section-edit-31-name").Input("Finis");

        list.Render(parameters => parameters.Add(view => view.Detail, _launch with { IsPinned = true }));
        Assert.Equal("Finis", list.Find("#section-edit-31-name").GetAttribute("value"));

        SectionView renamed = _launch.Sections[1] with { Name = "Shine" };
        list.Render(parameters => parameters.Add(view => view.Detail, _launch with { Sections = [_launch.Sections[0], renamed] }));
        Assert.Equal("Finis", list.Find("#section-edit-31-name").GetAttribute("value"));
    }

    [Fact]
    public void Dragging_is_switched_on_again_when_a_section_appears_or_goes()
    {
        UseLanguage("en");
        ProjectDetail bare = _launch with { Sections = [_launch.Sections[0]] };
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Showing(bare));
        int enabled = _dragging.Enabled;

        list.Render(parameters => parameters.Add(view => view.Detail, _launch));
        Assert.Equal(enabled + 1, _dragging.Enabled);

        list.Render(parameters => parameters.Add(view => view.Detail, bare));
        Assert.Equal(enabled + 2, _dragging.Enabled);
    }

    [Theory]
    [InlineData("en", "Add section", "Remove the section \u2068Rigging\u2069", "Add subtask…")]
    [InlineData("ar", "إضافة قسم", "إزالة القسم \u2068Rigging\u2069", "أضف مهمة فرعية…")]
    public void The_pane_shows_subtasks_under_their_sections_with_those_in_none_first(string code, string addSection, string remove, string placeholder)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(["Skeleton", "Skin weights"], pane.FindAll("#subtasks-section .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal(["Rigging", "Checks"], pane.FindAll("#subtasks-section h4").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["Skin weights"], pane.FindAll($"#subtasks-{RIGGING} .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal(addSection, pane.Find("#new-subtask-section").TextContent.Trim());
        Assert.Equal("Rigging", pane.Find($"#subtask-section-edit-{RIGGING}").TextContent.Trim());
        Assert.Equal(remove, pane.Find($"#subtask-section-remove-{RIGGING}").GetAttribute("aria-label"));
        Assert.All(pane.FindAll("#subtasks-section input[id^=subtask-name]"), box => Assert.Equal(placeholder, box.GetAttribute("placeholder")));
        Assert.Equal(3, pane.FindAll("#subtasks-section input[id^=subtask-name]").Count);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task The_pane_adds_renames_moves_and_removes_subtask_sections_and_adds_a_subtask_to_none()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#new-subtask-section").Click();
        pane.Find("#new-subtask-section-name").Change("Polish");
        pane.Find("#new-subtask-section-form").Submit();
        pane.Find($"#subtask-section-edit-{RIGGING}").Click();
        pane.Find($"#subtask-section-edit-{RIGGING}-name").Input("Rig");
        pane.Find($"#subtask-section-edit-{RIGGING}-name").KeyDown("Enter");
        pane.Find($"#subtask-section-handle-{RIGGING}").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        pane.Find($"#subtask-section-handle-{RIGGING}").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        await pane.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(CHECKS, null, 1, true)));
        pane.Find($"#subtask-section-remove-{CHECKS}").Click();
        pane.Find("#subtask-name").Change("Weight test");
        pane.Find("#subtask-form-none").Submit();

        Assert.Equal((21L, "Polish"),
            Server.Sent<ISubtaskSectionService, NewSubtaskSectionForm>(service => service.AddSectionAsync(default!, default))
                .Select(sent => (sent.TaskId, sent.Name)).Single());
        Assert.Equal((21L, RIGGING, "Rig"),
            Server.Sent<ISubtaskSectionService, RenameSectionForm>(service => service.RenameSectionAsync(default!, default))
                .Select(sent => (sent.OwnerId, sent.SectionId, sent.Name)).Single());
        Assert.Equal([(RIGGING, 1), (CHECKS, -1)],
            Server.Sent<ISubtaskSectionService, MoveSectionForm>(service => service.MoveSectionAsync(default!, default))
                .Select(sent => (sent.SectionId, sent.Places)));
        Assert.Equal((21L, CHECKS),
            Server.Sent<ISubtaskSectionService, RemoveSectionForm>(service => service.RemoveSectionAsync(default!, default))
                .Select(sent => (sent.OwnerId, sent.SectionId)).Single());
        Assert.Equal((21L, (long?)null, "Weight test"),
            Server.Sent<ITaskService, NewSubtaskForm>(service => service.AddSubtaskAsync(default!, default))
                .Select(sent => (sent.ParentId, sent.SectionId, sent.Name)).Single());
    }

    [Fact]
    public void A_subtask_goes_to_the_person_and_the_day_typed_in_its_line()
    {
        const string line = "Weight test @huda 5 Jan 2027";
        UseLanguage("en");
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewSubtaskReachAsync(0, default), new NewTaskReach([new PersonSummary(7, "Huda Karim", string.Empty)], true));
        Server.Hold<ITaskService, long>(service => service.AddSubtaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#subtask-name-{RIGGING}").Focus();
        pane.Find($"#subtask-name-{RIGGING}").Input(line);
        Assert.Contains("Huda Karim", pane.Find($"#subtask-name-{RIGGING}-parts").TextContent, StringComparison.Ordinal);
        pane.Find($"#subtask-name-{RIGGING}").Change(line);
        pane.Find($"#subtask-form-{RIGGING}").Submit();

        NewSubtaskForm sent = Assert.Single(Server.Sent<ITaskService, NewSubtaskForm>(service => service.AddSubtaskAsync(default!, default)));
        Assert.Equal(("Weight test", 7L, new DateOnly(2027, 1, 5)), (sent.Name, sent.AssigneeId, sent.DueDate));
        Assert.Equal(["Skin weights", "Weight test"], NamesUnder(pane, RIGGING));
        Assert.Contains("Huda Karim", pane.FindAll($"#subtasks-{RIGGING} li")[^1].OuterHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_subtask_shows_before_the_server_answers_and_goes_with_the_reason_when_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<long> answer = Server.HoldNext<ITaskService, long>(service => service.AddSubtaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#subtask-name-{RIGGING}").Change("Weight test");
        pane.Find($"#subtask-form-{RIGGING}").Submit();

        Assert.Equal(["Skin weights", "Weight test"], NamesUnder(pane, RIGGING));
        Assert.True(string.IsNullOrEmpty(pane.Find($"#subtask-name-{RIGGING}").GetAttribute("value")));

        await pane.InvokeAsync(() => answer.SetException(new RefusedException(Refusal.UnknownTask)));

        pane.WaitForAssertion(() => Assert.Equal(["Skin weights"], NamesUnder(pane, RIGGING)));
        Assert.NotEmpty(pane.FindAll("#subtasks-section [role=alert]"));
    }

    [Fact]
    public void A_subtask_moved_to_another_section_shows_there_before_the_server_answers()
    {
        UseLanguage("en");
        Server.Hold<ITaskService>(service => service.MoveSubtaskAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#subtask-handle-42").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Empty(NamesUnder(pane, RIGGING));
        Assert.Equal(["Skin weights"], NamesUnder(pane, CHECKS));
    }

    [Fact]
    public async Task A_subtask_moves_between_sections_by_dragging_and_by_the_arrow_keys_on_its_handle()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        await pane.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(41, CHECKS, 1)));
        await pane.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(41, RIGGING, 1)));
        pane.Find("#subtask-handle-42").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        pane.Find("#subtask-handle-42").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        pane.Find("#subtask-handle-41").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        Assert.Equal(
            [(41L, (long?)CHECKS, (long?)null, false), (41L, RIGGING, 42L, false), (42L, null, 41L, true), (42L, CHECKS, null, false)],
            Server.Sent<ITaskService, MoveSubtaskForm>(service => service.MoveSubtaskAsync(default!, default))
                .Select(sent => (sent.SubtaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour)));
    }

    [Fact]
    public void Someone_who_may_not_change_a_task_reads_its_subtask_sections_without_controls()
    {
        UseLanguage("en");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with
            {
                CanEdit = false,
                SubtaskSections =
                [
                    new SectionView(null, null, [new TaskRow(41, "Skeleton", WorkStatus.Done, 0)]),
                    new SectionView(RIGGING, "Rigging", [new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)]),
                    new SectionView(CHECKS, "Checks", []),
                ],
            });

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(["Rigging", "Checks"], pane.FindAll("#subtasks-section h4").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(pane.FindAll("#new-subtask-section, [id^=subtask-section-], [id^=subtask-name], [id^=subtask-handle]"));
        Assert.False(_dragging.IsDragging);
    }

    [Fact]
    public void An_unfolded_row_lists_subtasks_in_section_order_without_headings()
    {
        UseLanguage("en");
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Showing(_launch));

        list.Find("#task-expand-21").Click();

        Assert.Equal(["task-41", "task-42"], list.FindAll("#task-21-subtasks > li").Select(row => row.Id));
        Assert.DoesNotContain("Rigging", list.Markup);
    }

    [Fact]
    public async Task The_pane_reads_the_task_again_when_one_of_its_projects_changes()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Homes = [new TaskHomeView(DefaultServerAnswers.IDEAS, "أفكار", 9, "Later", true)] });

        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.IDEAS)));

        Assert.Equal("Later", pane.Find($"#home-section-{DefaultServerAnswers.IDEAS}").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", new[]
    {
        "Mona Al-Saud added the subtask section “Ink”",
        "Mona Al-Saud renamed the subtask section “Ink” to “Inking”",
        "Mona Al-Saud moved the subtask section “Inking”",
        "Mona Al-Saud moved the subtask “Outline” to the section “Inking”",
        "Mona Al-Saud moved the subtask “Outline” out of any section",
        "Mona Al-Saud removed the subtask section “Inking”",
    })]
    [InlineData("ar", new[]
    {
        "Mona Al-Saud أضاف قسم المهام الفرعية «Ink»",
        "Mona Al-Saud غيّر اسم قسم المهام الفرعية من «Ink» إلى «Inking»",
        "Mona Al-Saud نقل قسم المهام الفرعية «Inking»",
        "Mona Al-Saud نقل المهمة الفرعية «Outline» إلى القسم «Inking»",
        "Mona Al-Saud نقل المهمة الفرعية «Outline» إلى خارج الأقسام",
        "Mona Al-Saud أزال قسم المهام الفرعية «Inking»",
    })]
    public void Activity_has_a_sentence_for_every_change_to_subtask_sections_in_both_languages(string code, string[] expected)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        Server.AnswerActivity([
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectionRemoved, "Inking", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectioned, "Outline", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectioned, "Outline", "Inking", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectionMoved, null, "Inking", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectionRenamed, "Ink", "Inking", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.SubtaskSectionAdded, null, "Ink", null),
        ]);

        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#feed-mode-All").Change("on");

        Assert.Equal(expected, pane.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.TextContent.Trim()));
    }

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, 21));

    /// <summary>The names of the subtasks shown under the section <paramref name="sectionId" />, in order.</summary>
    private static IEnumerable<string> NamesUnder(IRenderedComponent<TaskPane> pane, long sectionId) => pane.FindAll($"#subtasks-{sectionId} .subtask-name").Select(name => name.TextContent.Trim());

    /// <summary>The Launch project as a List, then as a Board, each rendered when the one before it has been checked.</summary>
    private IEnumerable<IRenderedComponent<TaskArrangementBase>> Arrangements()
    {
        yield return Render<ListView>(parameters => parameters.Showing(_launch));
        yield return Render<Board>(parameters => parameters.Showing(_launch));
    }
}

using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Intake;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class SectionScreenTests : LocalisedContextBase
{
    private const long RIGGING = 51;
    private const long CHECKS = 52;
    private const long SHIP = 32;

    private readonly StubProjectService _projects = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubSubtaskSectionService _sections = new();
    private readonly StubTaskHomeService _homes = new();
    private readonly StubTaskActivityService _activity = new();
    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _feed = new();

    public SectionScreenTests()
    {
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<ISubtaskSectionService>(_sections);
        Services.AddSingleton<ITaskHomeService>(_homes);
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<IIntakeService>(new StubIntakeService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(_activity);
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IWorkingCalendarService>(new StubWorkingCalendarService());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        _projects.Launch = _projects.Launch with { Sections = [.. _projects.Launch.Sections, new SectionView(SHIP, "Ship", [])] };
        _tasks.Tasks[21] = _tasks.Tasks[21] with
        {
            SubtaskSections =
            [
                new SectionView(null, null, [new TaskRow(41, "Skeleton", WorkStatus.Done, 0)]),
                new SectionView(RIGGING, "Rigging", [new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0)]),
                new SectionView(CHECKS, "Checks", []),
            ],
        };
    }

    [Theory]
    [InlineData("en", "Edit Polish", "Remove the section Polish", "Move Polish. Drag it, or press the up and down arrow keys.")]
    [InlineData("ar", "تعديل Polish", "إزالة القسم Polish", "نقل Polish. اسحبها أو استخدم سهمي الأعلى والأسفل.")]
    public void A_project_s_section_is_renamed_removed_and_moved_from_its_heading_in_the_list_and_on_the_board(string code, string edit, string remove, string move)
    {
        UseLanguage(code);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            Assert.Equal(edit, view.Find("#section-edit-31-open").GetAttribute("aria-label"));
            Assert.Equal(remove, view.Find("#section-remove-31").GetAttribute("aria-label"));
            Assert.Equal(move, view.Find("#section-handle-31").GetAttribute("aria-label"));
            Assert.Empty(view.FindAll("#section-handle-none, [id$=-up], [id$=-down]"));
            AssertFitsAPhone(view);
        }
    }

    [Fact]
    public async Task A_section_of_a_project_sends_its_new_name_its_removal_and_how_far_it_moved()
    {
        UseLanguage("en");

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements())
        {
            _projects.Renames.Clear();
            _projects.Moves.Clear();
            _projects.Removals.Clear();

            view.Find("#section-edit-31-name").Change("Finish");
            view.Find("#section-edit-31-form").Submit();
            view.Find("#section-handle-31").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
            view.Find("#section-handle-31").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(SHIP, null, 1, true)));
            view.Find("#section-remove-31").Click();

            RenameSectionForm renamed = Assert.Single(_projects.Renames);
            Assert.Equal((StubProjectService.LAUNCH, 31L, "Finish"), (renamed.OwnerId, renamed.SectionId, renamed.Name));
            Assert.Equal([(31L, 1), (SHIP, -1)], _projects.Moves.Select(sent => (sent.SectionId, sent.Places)));
            Assert.Equal((StubProjectService.LAUNCH, 31L), _projects.Removals.Select(sent => (sent.OwnerId, sent.SectionId)).Single());
            Assert.Empty(_homes.Moves);
        }
    }

    [Fact]
    public void Someone_who_may_not_change_a_project_gets_no_section_controls()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { CanEdit = false };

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
        _projects.Refusal = Refusal.UnknownSection;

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
        _sections.Refusal = Refusal.UnknownSection;
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find($"#subtask-section-remove-{CHECKS}").Click();

        Assert.Contains("This section no longer exists.", pane.Find("#subtasks-section [role=alert]").TextContent);
    }

    [Fact]
    public void A_section_s_new_name_being_typed_is_kept_when_the_project_is_read_again_and_one_given_by_someone_else_replaces_it()
    {
        UseLanguage("en");
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Add(view => view.Detail, _projects.Launch));
        list.Find("#section-edit-31-name").Change("Finis");

        list.Render(parameters => parameters.Add(view => view.Detail, _projects.Launch with { IsPinned = true }));
        Assert.Equal("Finis", list.Find("#section-edit-31-name").GetAttribute("value"));

        SectionView renamed = _projects.Launch.Sections[1] with { Name = "Buff" };
        list.Render(parameters => parameters.Add(view => view.Detail, _projects.Launch with { Sections = [_projects.Launch.Sections[0], renamed] }));
        Assert.Equal("Buff", list.Find("#section-edit-31-name").GetAttribute("value"));
    }

    [Fact]
    public void Dragging_is_switched_on_again_when_a_section_appears_or_goes()
    {
        UseLanguage("en");
        ProjectDetail bare = _projects.Launch with { Sections = [_projects.Launch.Sections[0]] };
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Add(view => view.Detail, bare));
        int enabled = _dragging.Enabled;

        list.Render(parameters => parameters.Add(view => view.Detail, _projects.Launch));
        Assert.Equal(enabled + 1, _dragging.Enabled);

        list.Render(parameters => parameters.Add(view => view.Detail, bare));
        Assert.Equal(enabled + 2, _dragging.Enabled);
    }

    [Theory]
    [InlineData("en", "Add section", "Edit Rigging", "Remove the section Rigging", "Add subtask…")]
    [InlineData("ar", "إضافة قسم", "تعديل Rigging", "إزالة القسم Rigging", "أضف مهمة فرعية…")]
    public void The_pane_shows_subtasks_under_their_sections_with_those_in_none_first(string code, string addSection, string edit, string remove, string placeholder)
    {
        UseLanguage(code);

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(["Skeleton", "Skin weights"], pane.FindAll("#subtasks-section .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal(["Rigging", "Checks"], pane.FindAll("#subtasks-section h4").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["Skin weights"], pane.FindAll($"#subtasks-{RIGGING} .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal(addSection, pane.Find("#new-subtask-section-open").TextContent.Trim());
        Assert.Equal(edit, pane.Find($"#subtask-section-edit-{RIGGING}-open").GetAttribute("aria-label"));
        Assert.Equal(remove, pane.Find($"#subtask-section-remove-{RIGGING}").GetAttribute("aria-label"));
        Assert.Equal(placeholder, pane.Find($"#subtask-name-{CHECKS}").GetAttribute("placeholder"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public async Task The_pane_adds_renames_moves_and_removes_subtask_sections_and_adds_a_subtask_in_one()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();

        pane.Find("#new-subtask-section-name").Change("Polish");
        pane.Find("#new-subtask-section-form").Submit();
        pane.Find($"#subtask-section-edit-{RIGGING}-name").Change("Rig");
        pane.Find($"#subtask-section-edit-{RIGGING}-form").Submit();
        pane.Find($"#subtask-section-handle-{RIGGING}").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        pane.Find($"#subtask-section-handle-{RIGGING}").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        await pane.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(CHECKS, null, 1, true)));
        pane.Find($"#subtask-section-remove-{CHECKS}").Click();
        pane.Find($"#subtask-name-{CHECKS}").Change("Weight test");
        pane.Find($"#subtask-form-{CHECKS}").Submit();

        Assert.Equal((21L, "Polish"), _sections.Added.Select(sent => (sent.TaskId, sent.Name)).Single());
        Assert.Equal((21L, RIGGING, "Rig"), _sections.Renames.Select(sent => (sent.OwnerId, sent.SectionId, sent.Name)).Single());
        Assert.Equal([(RIGGING, 1), (CHECKS, -1)], _sections.Moves.Select(sent => (sent.SectionId, sent.Places)));
        Assert.Equal((21L, CHECKS), _sections.Removals.Select(sent => (sent.OwnerId, sent.SectionId)).Single());
        Assert.Equal((21L, (long?)CHECKS, "Weight test"), _tasks.Subtasks.Select(sent => (sent.ParentId, sent.SectionId, sent.Name)).Single());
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
            _tasks.Moves.Select(sent => (sent.SubtaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour)));
    }

    [Fact]
    public void Someone_who_may_not_change_a_task_reads_its_subtask_sections_without_controls()
    {
        UseLanguage("en");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { CanEdit = false };

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(["Rigging", "Checks"], pane.FindAll("#subtasks-section h4").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(pane.FindAll("#new-subtask-section-open, [id^=subtask-section-], [id^=subtask-name], [id^=subtask-handle]"));
        Assert.False(_dragging.IsDragging);
    }

    [Fact]
    public void An_unfolded_row_lists_subtasks_in_section_order_without_headings()
    {
        UseLanguage("en");
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Add(view => view.Detail, _projects.Launch));

        list.Find("#task-expand-21").Click();

        Assert.Equal(["task-41", "task-42"], list.FindAll("#task-21-subtasks > li").Select(row => row.Id));
        Assert.DoesNotContain("Rigging", list.Markup);
    }

    [Fact]
    public async Task The_pane_reads_the_task_again_when_one_of_its_projects_changes()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = Show();
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Homes = [new TaskHomeView(StubProjectService.IDEAS, "أفكار", 9, "Later", true)] };

        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, StubProjectService.IDEAS)));

        Assert.Contains("in Later", pane.Find("#task-homes").TextContent);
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
        _activity.History.Clear();
        _activity.History.AddRange(
        [
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectionRemoved, "Inking", null, null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectioned, "Outline", null, null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectioned, "Outline", "Inking", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectionMoved, null, "Inking", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectionRenamed, "Ink", "Inking", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.SubtaskSectionAdded, null, "Ink", null),
        ]);

        IRenderedComponent<TaskPane> pane = Show();
        pane.Find("#feed-mode-All").Change("on");

        Assert.Equal(expected, pane.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.TextContent.Trim()));
    }

    private IRenderedComponent<TaskPane> Show() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, 21));

    /// <summary>The Launch project as a List, then as a Board, each rendered when the one before it has been checked.</summary>
    private IEnumerable<IRenderedComponent<TaskArrangementBase>> Arrangements()
    {
        yield return Render<ListView>(parameters => parameters.Add(view => view.Detail, _projects.Launch));
        yield return Render<Board>(parameters => parameters.Add(view => view.Detail, _projects.Launch));
    }
}

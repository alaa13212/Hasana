using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Renders the pane or a row of one task beside what listens to the keys, with the browser stubbed.</summary>
public abstract class ShortcutContextBase : LocalisedContextBase
{
    private protected const long TASK = DefaultServerAnswers.SETUP_TASK;

    private protected static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);
    private protected static readonly PersonSummary MYSELF = new(1, "Huda", "me@alnoor.example");

    /// <summary>A task on which the person may do everything.</summary>
    private protected static readonly TaskDetail MINE_TO_CHANGE = DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEditDueDate = true, CanReturn = true };

    /// <summary>A task the person may only read.</summary>
    private protected static readonly TaskDetail READ_ONLY = MINE_TO_CHANGE with { CanEdit = false, CanAssign = false, CanEditDueDate = false, CanReturn = false, CanAddToProject = false, CanFollow = false };

    private IRenderedComponent<ShortcutKeys> _keys = null!;

    private protected StubBrowserShortcuts Keyboard { get; } = new();

    private protected StubBrowserElements Elements { get; } = new();

    /// <summary>The words shown to the person for a moment.</summary>
    private protected string Said => _keys.Find("#shortcut-message").TextContent.Trim();

    protected ShortcutContextBase()
    {
        Services.AddSingleton<IBrowserShortcuts>(Keyboard);
        Services.AddSingleton<IBrowserElements>(Elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Engineering", [])]);
    }

    private protected void Answer(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    private protected IEnumerable<WorkStatus> Statuses() => Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)).Select(form => form.Status);

    private protected virtual void ShowKeys() => _keys = Render<ShortcutKeys>(parameters => parameters.Add(keys => keys.Me, ME));

    /// <summary>Has the elements the page presses clicked on <paramref name="screen" />.</summary>
    private protected IRenderedComponent<TScreen> Clicking<TScreen>(IRenderedComponent<TScreen> screen) where TScreen : IComponent
    {
        Elements.OnPress = id =>
        {
            if (screen.FindAll($"#{id}") is not [{ } element])
                return false;

            if (!element.HasAttribute("commandfor"))
                _ = screen.InvokeAsync(() => element.Click());

            return true;
        };
        return screen;
    }

    private protected IRenderedComponent<TaskPane> ShowPane()
    {
        ShowKeys();
        return Clicking(WaitUntilEditable(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(pane => pane.TaskId, TASK))));
    }

    /// <summary>Shows the page of <paramref name="detail" />, or of the Launch project, with one task in it.</summary>
    private protected IRenderedComponent<ProjectPage> ShowProject(ProjectDetail? detail = null) => ShowProject(detail ?? DefaultServerAnswers.LAUNCH_DETAIL, new TaskRow(TASK, "Set up the rig", WorkStatus.ToDo, 0));

    /// <summary>Shows the page of the Launch project with what <paramref name="change" /> makes of its one task.</summary>
    private protected IRenderedComponent<ProjectPage> ShowProject(Func<TaskRow, TaskRow> change) => ShowProject(DefaultServerAnswers.LAUNCH_DETAIL, change(new TaskRow(TASK, "Set up the rig", WorkStatus.ToDo, 0)));

    private IRenderedComponent<ProjectPage> ShowProject(ProjectDetail detail, TaskRow task)
    {
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            detail with { Sections = [new SectionView(null, null, [task])] });
        return Clicking(RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
    }

    /// <summary>Shows a view of the Inbox with no item highlighted.</summary>
    private protected IRenderedComponent<InboxPage> ShowInbox(InboxView view)
    {
        ShowKeys();
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(InboxLink.PathOf(view));
        return Clicking(RenderSignedIn<InboxPage>(ME));
    }

    /// <summary>Shows a project with its one task highlighted and no pane open.</summary>
    private protected async Task<IRenderedComponent<ProjectPage>> ShowRowAsync()
    {
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject();
        await Keyboard.PressAsync(Shortcut.NextRow);
        return page;
    }
}

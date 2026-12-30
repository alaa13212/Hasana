using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>Duplicating the task that is open in the pane.</summary>
public sealed class DuplicateTaskPaneTests : ShortcutContextBase
{
    private readonly List<long> _opened = new();

    public DuplicateTaskPaneTests() => Answer(MINE_TO_CHANGE with { CanDuplicate = true });

    [Theory]
    [InlineData("en", "Duplicate task")]
    [InlineData("ar", "إنشاء نسخة من المهمة")]
    public async Task The_menu_duplicates_the_task_and_opens_the_copy(string code, string text)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = await ShowMenuAsync();
        Assert.Equal(text, pane.Find("#duplicate-task").TextContent.Trim());

        pane.Find("#duplicate-task").Click();

        pane.WaitForAssertion(() => Assert.Equal([98L], _opened));
    }

    [Fact]
    public async Task A_refused_copy_says_why_and_the_task_stays_open()
    {
        UseLanguage("en");
        Server.Refuse<ITaskCopyService>(service => service.DuplicateAsync(default!, default), Refusal.TaskChangedMeanwhile);
        IRenderedComponent<TaskPane> pane = await ShowMenuAsync();

        pane.Find("#duplicate-task").Click();

        pane.WaitForAssertion(() => Assert.Contains("changed while it was being duplicated", pane.Find("[role=alert]").TextContent, StringComparison.Ordinal));
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task Undo_closes_the_pane_of_the_copy()
    {
        UseLanguage("en");
        bool isClosed = false;
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<TaskPane> pane = await ShowMenuAsync();
        pane.Find("#duplicate-task").Click();
        message.WaitForElement("#undo-button");
        await pane.InvokeAsync(async () => await pane.Instance.DisposeAsync());
        Answer(MINE_TO_CHANGE with { Id = 98 });
        Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 98).Add(shown => shown.OnClose, () => isClosed = true).AddCascadingValue(ME));

        message.Find("#undo-button").Click();

        message.WaitForAssertion(() => Assert.True(isClosed));
    }

    private async Task<IRenderedComponent<TaskPane>> ShowMenuAsync()
    {
        ShowKeys();
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).Add(shown => shown.OnOpen, id => _opened.Add(id)).AddCascadingValue(ME));
        await pane.WaitForElement($"#{MoreActionsMenu.ButtonIdOf(TaskPane.MENU_ID)}").ClickAsync();
        return pane;
    }
}

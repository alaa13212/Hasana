using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>The check mark of a task: what a press does, and what it says where nothing may be pressed.</summary>
public sealed class CompletionCheckTests : LocalisedContextBase
{
    private static readonly TaskRow OPEN = new(7, "Rig the cape", WorkStatus.ToDo, 0);

    private readonly List<bool> _asked = [];
    private bool _canEdit = true;

    [Fact]
    public async Task A_press_shows_the_new_status_before_the_server_answers()
    {
        TaskCompletionSource answer = new();
        IRenderedComponent<CompletionCheck> check = Show(OPEN, answer.Task);

        Task pressing = check.Find("button").ClickAsync();

        Assert.Equal(nameof(WorkStatus.Done), check.Find("button").GetAttribute("data-status"));
        Assert.Equal([true], _asked);
        answer.SetResult();
        await pressing;
    }

    [Fact]
    public async Task A_change_that_was_refused_shows_the_tasks_own_status_again()
    {
        TaskCompletionSource answer = new();
        IRenderedComponent<CompletionCheck> check = Show(OPEN, answer.Task);
        Task pressing = check.Find("button").ClickAsync();

        answer.SetResult();
        await pressing;

        Assert.Equal(nameof(WorkStatus.ToDo), check.Find("button").GetAttribute("data-status"));
    }

    [Theory]
    [InlineData("en", WorkStatus.ToDo, false, false, "Only the person it is assigned to and the people who work on its project can complete it.")]
    [InlineData("en", WorkStatus.InReview, false, true, "This task is completed through its review.")]
    [InlineData("en", WorkStatus.InProgress, true, true, "This task is completed through its review.")]
    [InlineData("ar", WorkStatus.ToDo, false, false, "لا يستطيع إنجازها إلا من أُسندت إليه ومن يعملون على مشروعها.")]
    public void Where_it_cannot_be_pressed_it_says_why_and_asks_nothing(string code, WorkStatus status, bool isReviewed, bool canEdit, string reason)
    {
        UseLanguage(code);
        _canEdit = canEdit;
        IRenderedComponent<CompletionCheck> check = Show(OPEN with { Status = status, IsReviewed = isReviewed }, Task.CompletedTask);
        IElement button = check.Find("button");

        button.Click();

        Assert.Empty(_asked);
        Assert.Equal("true", button.GetAttribute("aria-disabled"));
        string said = check.Find($"#{button.GetAttribute("popovertarget")}").TextContent;
        Assert.Equal((said, said), (button.GetAttribute("title"), button.GetAttribute("aria-description")));
        Assert.Equal(reason, said);
    }

    private IRenderedComponent<CompletionCheck> Show(TaskRow task, Task answer) => Render<CompletionCheck>(parameters => parameters
        .Add(component => component.Task, task)
        .Add(component => component.CanEdit, _canEdit)
        .Add(component => component.OnToggle, isDone =>
        {
            _asked.Add(isDone);
            return answer;
        }));
}

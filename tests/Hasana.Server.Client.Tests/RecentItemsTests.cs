using Bunit;
using Hasana.Application.SignIn;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class RecentItemsTests : ProjectPageContextBase
{
    private const long OPENER = 1;

    private readonly StubBrowserStorage _storage = new();

    public RecentItemsTests() => Services.AddSingleton<IBrowserStorage>(_storage);

    [Fact]
    public async Task The_last_ten_are_kept_newest_first_for_each_person_apart()
    {
        IRecentItems recent = Services.GetRequiredService<IRecentItems>();
        for (int id = 1; id <= 12; id++)
            await recent.AddAsync(OPENER, new MentionLink(MentionKind.Task, id));

        await recent.AddAsync(OPENER, new MentionLink(MentionKind.Task, 5));

        Assert.Equal([5, 12, 11, 10, 9, 8, 7, 6, 4, 3], (await recent.ReadAsync(OPENER)).Select(link => link.Id));
        Assert.Empty(await recent.ReadAsync(2));
    }

    [Fact]
    public async Task What_another_version_left_in_the_browser_is_passed_over()
    {
        _storage.Values["hasana.recent.1"] = "nonsense hasana:project/4";

        Assert.Equal([new MentionLink(MentionKind.Project, 4)], await Services.GetRequiredService<IRecentItems>().ReadAsync(OPENER));
    }

    [Fact]
    public void Opening_a_project_and_a_task_keeps_their_ids_and_no_name()
    {
        RenderTree.Add<CascadingValue<SignedInPerson>>(parameters => parameters.Add(value => value.Value, DefaultServerAnswers.ADMIN));

        Show();
        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, 21));

        Assert.Equal($"hasana:task/21 hasana:project/{DefaultServerAnswers.LAUNCH}", _storage.Values["hasana.recent.1"]);
    }
}

using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class ShownCommentsTests
{
    private readonly ShownComments _comments = new(() => { });

    [Fact]
    public async Task A_comment_that_was_read_before_its_sending_was_answered_shows_once()
    {
        await ReadAsync(Written(1));
        TaskCompletionSource<long> answer = new();
        Task adding = _comments.AddAsync(Pending(1), () => answer.Task);
        Assert.Equal(2, _comments.Shown!.Count);

        await ReadAsync(Written(1), Written(2));

        Assert.Equal([1L, 2L], Ids());
        answer.SetResult(2);
        await adding;
        Assert.Equal([1L, 2L], Ids());
    }

    [Fact]
    public async Task A_second_comment_shows_beside_the_first_that_is_read_meanwhile()
    {
        await ReadAsync();
        await _comments.AddAsync(Pending(1), () => Task.FromResult(1L));
        TaskCompletionSource<long> answer = new();
        CommentView second = Pending(2);
        Task adding = _comments.AddAsync(second, () => answer.Task);

        await ReadAsync(Written(1));

        Assert.Equal([1L, second.Id], Ids());
        answer.SetResult(2);
        await adding;
    }

    private long[] Ids() => _comments.Shown!.Select(comment => comment.Id).ToArray();

    private Task ReadAsync(params CommentView[] comments) => _comments.ReadAsync(() => Task.FromResult<IReadOnlyList<CommentView>>(comments));

    private static CommentView Pending(int minute) => CommentView.BeingAdded(new WrittenWords("Hi", "<p>Hi</p>", DefaultServerAnswers.POSTED.AddMinutes(minute)), DefaultServerAnswers.ADMIN);

    private static CommentView Written(long id) =>
        new(id, ActorSummary.Of(DefaultServerAnswers.ADMIN), "<p>Hi</p>", DefaultServerAnswers.POSTED, IsDeleted: false, IsOwn: true) { Markdown = "Hi" };
}

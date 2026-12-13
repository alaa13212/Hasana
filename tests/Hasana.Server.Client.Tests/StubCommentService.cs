using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ICommentService" /> whose comments the test sets and whose changes it records.</summary>
internal sealed class StubCommentService : ICommentService
{
    public static readonly DateTimeOffset POSTED = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public List<CommentView> Comments { get; } =
    [
        new CommentView(1, new PersonSummary(7, "هدى الحربي", "huda@alnoor.example"), "Looks **good**", "<p>Looks <strong>good</strong></p>", POSTED, false, false),
        new CommentView(2, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), "Mine", "<p>Mine</p>", POSTED.AddHours(1), false, true),
    ];

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    public List<NewCommentForm> Added { get; } = new();

    public List<long> Deleted { get; } = new();

    public List<long> Restored { get; } = new();

    public Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<CommentView>>(Comments.ToList());

    public Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Added.Add(new NewCommentForm { TaskId = form.TaskId, Body = form.Body, AttachmentIds = [.. form.AttachmentIds], Links = [.. form.Links] });
        return Task.FromResult(100L + Added.Count);
    }

    public Task<string> PreviewCommentAsync(string markdown, CancellationToken cancellationToken) => Task.FromResult($"<p>preview of {markdown}</p>");

    public Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Deleted.Add(commentId);
        Replace(commentId, comment => comment with { IsDeleted = true });
        return Task.CompletedTask;
    }

    public Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Restored.Add(commentId);
        Replace(commentId, comment => comment with { IsDeleted = false });
        return Task.CompletedTask;
    }

    private void Replace(long commentId, Func<CommentView, CommentView> change)
    {
        int index = Comments.FindIndex(comment => comment.Id == commentId);
        Comments[index] = change(Comments[index]);
    }

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}

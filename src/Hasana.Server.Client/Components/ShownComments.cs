using Hasana.Application.Comments;

namespace Hasana.Server.Client.Components;

/// <summary>The comments of one place as they were read, with what the person does to them shown at once and taken back when it is refused.</summary>
/// <param name="onShown">Runs when something else than a read changes what to show.</param>
public sealed class ShownComments(Action onShown)
{
    private readonly ShownWithChanges<IReadOnlyList<CommentView>> _changes = new(onShown);

    /// <summary>The ids the server gave the comments sent from here.</summary>
    private readonly HashSet<long> _sent = [];

    /// <summary>What to show, oldest first; null until the first read.</summary>
    public IReadOnlyList<CommentView>? Shown => _changes.Shown;

    /// <summary>Shows what <paramref name="read" /> gives with the changes made to it that it may not hold yet.</summary>
    public Task ReadAsync(Func<Task<IReadOnlyList<CommentView>>> read) => _changes.ReadAsync(read);

    /// <summary>Shows <paramref name="added" />, which is being sent, at the end and has <paramref name="send" /> add it and answer its id.</summary>
    public Task AddAsync(CommentView added, Func<Task<long>> send)
    {
        HashSet<long> known = (Shown ?? []).Select(comment => comment.Id).ToHashSet();
        long? answered = null;
        return _changes.MakeAsync(comments => comments.Any(IsAdded) ? comments : [.. comments, added], async () =>
        {
            answered = await send();
            _sent.Add(answered.Value);
        });

        bool IsAdded(CommentView comment) => answered is { } id
            ? comment.Id == id
            : comment is { Id: > 0, Markdown: not null } && !known.Contains(comment.Id) && !_sent.Contains(comment.Id);
    }

    /// <summary>Shows the new words of a comment and runs <paramref name="send" />.</summary>
    public Task EditAsync(CommentEdit edit, Func<Task> send) => _changes.MakeAsync(On(edit.CommentId, comment => comment.Edited(edit.Words)), send);

    /// <summary>Shows the comment with <paramref name="id" /> as deleted and runs <paramref name="send" />.</summary>
    public Task DeleteAsync(long id, Func<Task> send) => _changes.MakeAsync(On(id, comment => comment.Deleted()), send);

    /// <summary>Shows the deleted comment with <paramref name="id" /> again and runs <paramref name="send" />.</summary>
    public Task RestoreAsync(long id, Func<Task> send) => _changes.MakeAsync(On(id, comment => comment.Restored()), send);

    /// <summary>What makes <paramref name="change" /> to the comment with <paramref name="id" /> among others.</summary>
    private static Func<IReadOnlyList<CommentView>, IReadOnlyList<CommentView>> On(long id, Func<CommentView, CommentView> change) =>
        comments => comments.Select(comment => comment.Id == id ? change(comment) : comment).ToList();
}

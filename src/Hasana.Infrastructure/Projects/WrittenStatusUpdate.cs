using Hasana.Application.Projects;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Projects;

/// <summary>What a Status update of a project or a goal says, its two Rich text parts as they are stored.</summary>
internal sealed record WrittenStatusUpdate<TValue>(TValue Value, string Title, StoredText CurrentProgress, StoredText NextSteps) where TValue : struct, Enum
{
    /// <summary>What <paramref name="form" /> asks an update to say; refuses parts that are too long.</summary>
    public static WrittenStatusUpdate<TValue> Of(StatusUpdateContentBase<TValue> form, IMarkdownText markdown, CancellationToken cancellationToken) => new(form.Value!.Value, form.Title.Trim(),
        TextLimit.OF_STATUS_UPDATE_TEXT.Store(form.CurrentProgress, markdown, cancellationToken),
        TextLimit.OF_STATUS_UPDATE_TEXT.Store(form.NextSteps, markdown, cancellationToken));

    /// <summary>What <paramref name="content" /> says someone saw, its parts however long.</summary>
    public static WrittenStatusUpdate<TValue> Seen(StatusUpdateContent<TValue> content, IMarkdownText markdown, CancellationToken cancellationToken) => new(content.Value, content.Title,
        TextLimit.OF_STATUS_UPDATE_TEXT.Read(content.CurrentProgress, markdown, cancellationToken),
        TextLimit.OF_STATUS_UPDATE_TEXT.Read(content.NextSteps, markdown, cancellationToken));

    /// <summary>Whether <paramref name="update" /> says this.</summary>
    public bool IsIn(StatusUpdateBase<TValue> update) =>
        EqualityComparer<TValue>.Default.Equals(update.Value, Value) && update.Title == Title && update.CurrentProgress == CurrentProgress.Value && update.NextSteps == NextSteps.Value;

    /// <summary>Has <paramref name="update" /> say this.</summary>
    public void WriteTo(StatusUpdateBase<TValue> update) =>
        (update.Value, update.Title, update.CurrentProgress, update.NextSteps) = (Value, Title, CurrentProgress.Value, NextSteps.Value);

    /// <summary>What the two parts mention, each once.</summary>
    public List<MentionLink> Mentions(CancellationToken cancellationToken) =>
        CurrentProgress.Value.Mentions(cancellationToken).Union(NextSteps.Value.Mentions(cancellationToken)).ToList();
}

using Hasana.Application.Likes;

namespace Hasana.Application.Projects;

/// <summary>A Status update of a project or a goal in full; its Markdown parts are empty unless <see cref="CanEdit" />.</summary>
public interface IStatusUpdateView<out TValue> where TValue : struct, Enum
{
    IStatusUpdateSummary<TValue> Summary { get; }

    /// <summary>Whether the reader may edit and delete it.</summary>
    bool CanEdit { get; }

    string CurrentProgress { get; }

    string CurrentProgressHtml { get; }

    string NextSteps { get; }

    string NextStepsHtml { get; }

    /// <summary>The Likes of the update.</summary>
    LikesView Likes { get; }
}

using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a Status update said when the caller read it, its parts as Markdown.</summary>
public sealed record StatusUpdateContent(StatusUpdateValue Value, string Title, string CurrentProgress, string NextSteps)
{
    /// <summary>What <paramref name="view" /> says.</summary>
    public static StatusUpdateContent Of(StatusUpdateView view) => new(view.Summary.Value, view.Summary.Title, view.CurrentProgress, view.NextSteps);
}

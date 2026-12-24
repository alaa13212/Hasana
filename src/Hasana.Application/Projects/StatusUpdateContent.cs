using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What a Status update said when the caller read it, its parts as Markdown.</summary>
public sealed record StatusUpdateContent(
    StatusUpdateValue Value,
    string Title,
    [property: MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    string CurrentProgress,
    [property: MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    string NextSteps)
{
    /// <summary>What <paramref name="view" /> says.</summary>
    public static StatusUpdateContent Of(StatusUpdateView view) => new(view.Summary.Value, view.Summary.Title, view.CurrentProgress, view.NextSteps);
}

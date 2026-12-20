using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What a person writes in a Status update.</summary>
public abstract class StatusUpdateContentBase
{
    /// <summary>How the project is going; null until one is picked.</summary>
    [Chosen(Refusal.MissingStatusUpdateValue)]
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    public StatusUpdateValue? Value { get; set; }

    [NotBlank(Refusal.MissingStatusUpdateTitle)]
    [MaxTextLength(Refusal.StatusUpdateTitleTooLong, DisplayName.MAX_LENGTH)]
    public string Title { get; set; } = string.Empty;

    /// <summary>The current progress as Markdown.</summary>
    [MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string CurrentProgress { get; set; } = string.Empty;

    /// <summary>What is next, as Markdown.</summary>
    [MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    public string NextSteps { get; set; } = string.Empty;
}

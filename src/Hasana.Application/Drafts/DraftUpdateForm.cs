using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.Projects;

namespace Hasana.Application.Drafts;

/// <summary>What the draft of a Status update holds beside its current progress.</summary>
public sealed class DraftUpdateForm
{
    /// <summary>The status picked for a project; null for none.</summary>
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    public StatusUpdateValue? Value { get; set; }

    /// <summary>The status picked for a goal; null for none.</summary>
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    public GoalStatus? GoalStatus { get; set; }

    [MaxTextLength(Refusal.StatusUpdateTitleTooLong, DisplayName.MAX_LENGTH)]
    public string Title { get; set; } = string.Empty;

    /// <summary>What is next, as Markdown.</summary>
    public string NextSteps { get; set; } = string.Empty;
}

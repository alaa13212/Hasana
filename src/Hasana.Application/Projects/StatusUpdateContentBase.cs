using System.ComponentModel;
using System.Text.Json.Serialization;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Names;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Projects;

/// <summary>What a person writes in a Status update.</summary>
/// <typeparam name="TValue">The statuses to pick from.</typeparam>
public abstract class StatusUpdateContentBase<TValue> where TValue : struct, Enum
{
    /// <summary>How the project or goal is going; null until one is picked.</summary>
    [Chosen(Refusal.MissingStatusUpdateValue)]
    [DefinedValue(Refusal.UnknownStatusUpdateValue)]
    [Description("How it is going.")]
    [Needed]
    public TValue? Value { get; set; }

    [NotBlank(Refusal.MissingStatusUpdateTitle, When = nameof(IsTitleNeeded))]
    [MaxTextLength(Refusal.StatusUpdateTitleTooLong, DisplayName.MAX_LENGTH)]
    [Description("A title in one line.")]
    [Needed]
    public string Title { get; set; } = string.Empty;

    /// <summary>The current progress as Markdown.</summary>
    [MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    [Description("The current progress as Markdown.")]
    public string CurrentProgress { get; set; } = string.Empty;

    /// <summary>What is next, as Markdown.</summary>
    [MaxTextLength(Refusal.StatusUpdateTextTooLong, TaskItem.MAX_TYPED_DESCRIPTION_LENGTH)]
    [Description("What is next as Markdown.")]
    public string NextSteps { get; set; } = string.Empty;

    /// <summary>Whether the update needs a title.</summary>
    [JsonIgnore]
    public virtual bool IsTitleNeeded => true;
}

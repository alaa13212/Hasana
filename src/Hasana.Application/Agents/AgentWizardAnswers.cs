using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>What an agent answers of a Wizard round for its person.</summary>
public sealed record AgentWizardAnswers(
    [property: Description("The id of the attachment that is the round.")] long AttachmentId,
    [property: Description("The answers to save, at most 100. May be left out only to finish.")]
    IReadOnlyList<AgentWizardAnswer>? Answers = null,
    [property: Description("Whether to finish the person's answers once these are saved.")] bool ShouldFinish = false);

using Hasana.Application.WizardRounds;
using Hasana.Domain.WizardRounds;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>How far one person is with a Wizard round, as an agent reads it.</summary>
/// <param name="AnswersFileId">The id of the attachment that is their answers file; null before they finish.</param>
/// <param name="Answers">Their finished answers; null before they finish.</param>
public sealed record AgentWizardPerson(long Id, string Name, bool IsAsked, AgentWizardPersonState State, int Answered, DateTimeOffset? FinishedAt, bool IsFinishedByAgent, long? AnswersFileId, IReadOnlyList<WizardReply>? Answers)
{
    /// <summary>The person of <paramref name="progress" />, who finished with <paramref name="answers" /> or not yet.</summary>
    public static AgentWizardPerson Of(WizardProgress progress, IReadOnlyList<WizardReply>? answers) => new(progress.Person.Id, progress.Person.Name, progress.IsAsked, StateOf(progress), progress.Answered,
        progress.FinishedAt, progress.IsFinishedByAgent, progress.FileId, answers);

    private static AgentWizardPersonState StateOf(WizardProgress progress) =>
        progress.FinishedAt is not null ? AgentWizardPersonState.Finished : progress.HasBegun ? AgentWizardPersonState.Answering : AgentWizardPersonState.NotStarted;
}

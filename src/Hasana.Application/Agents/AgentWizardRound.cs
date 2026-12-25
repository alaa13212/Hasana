using Hasana.Domain.WizardRounds;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A Wizard round an agent reads: its questions, how far each person is, and the answers it may see.</summary>
/// <param name="IsClosed">Whether it takes no answers: someone closed it, or its task is closed.</param>
/// <param name="Mine">What the agent's person has answered so far, by themselves or through an agent.</param>
public sealed record AgentWizardRound(long AttachmentId, long TaskId, string Title, string? Tagline, bool IsClosed, IReadOnlyList<WizardQuestion> Questions, IReadOnlyList<WizardReply> Mine, IReadOnlyList<AgentWizardPerson> People)
{
    /// <summary>The round <paramref name="readout" /> read.</summary>
    public static AgentWizardRound From(AgentWizardRoundReadout readout)
    {
        WizardRound round = readout.File.Round!;
        return new AgentWizardRound(readout.AttachmentId, readout.TaskId, round.Title, round.Tagline, readout.File.IsClosed,
            round.Questions.Select(question => question.WithoutPictureData()).ToList(), readout.File.Replies,
            readout.People.Select(person => AgentWizardPerson.Of(person, readout.Finished.GetValueOrDefault(person.Person.Id)?.NeededIn(round))).ToList());
    }
}

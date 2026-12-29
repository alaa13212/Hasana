using Hasana.Application.Refusals;
using Hasana.Application.WizardRounds;

namespace Hasana.Application.Agents;

/// <summary>What an agent does with Wizard rounds, as its person; on the server only.</summary>
public interface IAgentWizardRounds
{
    /// <summary>
    ///     Adds a round to a task and asks the people it names, the agent's own person too, once a malware scan lets them open it; the id of the attachment.
    ///     All or nothing: refuses with <see cref="WizardRoundRefusedException" /> for a file that is no round, as adding an attachment and
    ///     <see cref="IWizardRoundService.ChangeAskedAsync" /> do, and with <see cref="Refusal.WizardRoundClosed" /> on a closed task.
    /// </summary>
    Task<long> AddAsync(NewAgentWizardRound round, CancellationToken cancellationToken);

    /// <summary>A round with how far everyone is and every finished set. Refuses with <see cref="Refusal.UnknownAttachment" /> or <see cref="Refusal.NotWizardRound" />.</summary>
    Task<AgentWizardRound> GetAsync(long attachmentId, CancellationToken cancellationToken);

    /// <summary>
    ///     Saves the answers for the person, all or none, and finishes when asked to. Refuses with <see cref="Refusal.NoWizardAnswers" /> when asked for neither, as
    ///     <see cref="IWizardRoundService.AnswerAsync" /> does, or with <see cref="Refusal.WizardAnswerNotOpen" /> or <see cref="Refusal.WizardFollowUpAnswered" />.
    /// </summary>
    Task AnswerAsync(AgentWizardAnswers answers, CancellationToken cancellationToken);
}

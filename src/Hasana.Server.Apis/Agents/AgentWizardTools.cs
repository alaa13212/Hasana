using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentWizardTools(IAgentWizardRounds rounds) : IAgentWizardTools
{
    public async Task<CreatedItem> AddRoundAsync(NewAgentWizardRound round, CancellationToken cancellationToken) => new(await rounds.AddAsync(round, cancellationToken));

    public Task<AgentWizardRound> GetRoundAsync(long attachmentId, CancellationToken cancellationToken) => rounds.GetAsync(attachmentId, cancellationToken);

    public Task AnswerRoundAsync(AgentWizardAnswers answers, CancellationToken cancellationToken) => rounds.AnswerAsync(answers, cancellationToken);
}

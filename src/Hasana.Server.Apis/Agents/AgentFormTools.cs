using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Forms;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentFormTools(IAgentForms forms) : IAgentFormTools
{
    public async Task<AgentPage<AgentForm>> ListFormsAsync(CancellationToken cancellationToken, long? projectId, long? teamId) => new(await forms.ListAsync(projectId, teamId, cancellationToken));

    public Task<AgentFormDetail> GetFormAsync(CancellationToken cancellationToken, long? formId, Guid? key, long? taskId) => forms.GetAsync(new AgentFormQuery(formId, key, taskId), cancellationToken);

    public Task<SentForm> SendFormAsync(AgentFormSending form, CancellationToken cancellationToken) => forms.SendAsync(form, cancellationToken);
}

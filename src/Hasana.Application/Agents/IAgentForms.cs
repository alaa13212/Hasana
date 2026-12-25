using Hasana.Application.Forms;
using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>What an agent does with Forms, as its person; on the server only. It changes none and leaves no Draft.</summary>
public interface IAgentForms
{
    /// <summary>
    ///     The open Forms of the project with <paramref name="projectId" />, those the team with <paramref name="teamId" /> offers, those that are both, or every Offered form when neither is given.
    ///     Refuses with <see cref="Refusal.UnknownProject" /> a project the person may not read.
    /// </summary>
    Task<IReadOnlyList<AgentForm>> ListAsync(long? projectId, long? teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     An open Form with its questions. Refuses with <see cref="Refusal.UnknownForm" /> one named by an id the person does not find it by, with <see cref="Refusal.FormClosed" /> one that takes no
    ///     answers, and one asked for on a task as <see cref="ITaskFormService.GetFormAsync" /> does.
    /// </summary>
    Task<AgentFormDetail> GetAsync(AgentFormQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Sends an open Form with its files and links, all or nothing, as the person would. Refuses as <see cref="IFormService.SendAsync" /> does, or, on a task, as
    ///     <see cref="ITaskFormService.SendAsync" /> does.
    /// </summary>
    Task<SentForm> SendAsync(AgentFormSending sending, CancellationToken cancellationToken);
}

using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Push;

/// <summary>What the caller has sent to their Push devices; nobody sees or changes another person's choices, and no change of them is recorded.</summary>
[RemoteService]
public interface IPushChoiceService
{
    /// <summary>The caller's choice for every topic, in their order.</summary>
    Task<IReadOnlyList<PushChoiceView>> GetAsync(CancellationToken cancellationToken);

    /// <summary>Sets one of the caller's choices, which holds for messages still waiting too. Refuses with <see cref="Refusal.UnknownNoticeTopic" />.</summary>
    Task SetAsync(PushChoiceForm form, CancellationToken cancellationToken);
}

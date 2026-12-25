using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Inbox;

/// <summary>What the caller has sent to their Push devices and in Slack; nobody sees or changes another person's choices, and no change of them is recorded.</summary>
[RemoteService]
public interface INoticeChoiceService
{
    /// <summary>The caller's choice for every topic, in their order.</summary>
    Task<IReadOnlyList<NoticeChoiceView>> GetAsync(CancellationToken cancellationToken);

    /// <summary>Sets one of the caller's choices, which holds for messages still waiting too. Refuses with <see cref="Refusal.UnknownNoticeTopic" /> or <see cref="Refusal.UnknownNoticeChannel" />.</summary>
    Task SetAsync(NoticeChoiceForm form, CancellationToken cancellationToken);
}

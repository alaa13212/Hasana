using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Projects;

internal sealed class SupersedingNotices(INoticeProducer notices) : ISupersedingNotices
{
    public async Task TellAsync(IReadOnlyList<SupersededDecision> links, bool isStandingAgain, CancellationToken cancellationToken)
    {
        List<DecisionRequest> requests = links.Select(link => link.Request).OfType<DecisionRequest>().ToList();
        if (requests.Count > 0)
            await notices.ProduceSupersedingAsync(new SupersedingNotice(isStandingAgain ? NoticeKind.DecisionStandsAgain : NoticeKind.DecisionSuperseded, requests), cancellationToken);
    }
}

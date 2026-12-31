using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>A request for approval refused with <see cref="Refusal.MissingReviewer" />, as an agent named nobody for <paramref name="items" />, whose approver cannot be worked out.</summary>
public sealed class ApproverNeededException(IReadOnlyList<AgentNamed> items) : RefusedException(Refusal.MissingReviewer)
{
    public override string Details => $"Nothing was asked. Who approves these cannot be worked out, so name them with reviewerIds or teamId, from get_expected_options:\n{string.Join('\n', items.Select(item => $"{item.Id} \"{item.Name}\""))}";
}

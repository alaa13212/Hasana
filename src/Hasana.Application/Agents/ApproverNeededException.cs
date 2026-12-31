using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>A request for approval refused with <see cref="Refusal.MissingReviewer" />, which names <paramref name="items" />: those an agent named nobody for and whose approver cannot be worked out.</summary>
public sealed class ApproverNeededException(IReadOnlyList<AgentNamed> items) : RefusedException(Refusal.MissingReviewer)
{
    public override string Details => $"Nothing was asked. Who approves these cannot be worked out, so name them with reviewerIds or teamId, from get_expected_options:\n{string.Join('\n', items.Select(item => $"{item.Id} \"{item.Name}\""))}";
}

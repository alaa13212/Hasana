using Hasana.Application.Refusals;
using Hasana.Domain.DailyChecks;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of members of a Slack channel, each with an id; an empty one is fine.</summary>
public sealed class ChannelMembersAttribute() : RefusalAttributeBase(Refusal.UnknownChannelMember)
{
    public override bool IsValid(object? value) => value is IReadOnlyList<ChannelMember?> members && members.All(member => !string.IsNullOrWhiteSpace(member?.AccountId));
}

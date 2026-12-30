namespace Hasana.Domain.DailyChecks;

/// <summary>A member of the channel of a Daily check; the same as another of the same account, whatever their names.</summary>
/// <param name="AccountId">Slack's id of the account.</param>
/// <param name="Name">The name the report gives the member; for one left out, the name it gave when they were.</param>
public sealed record ChannelMember(string AccountId, string Name)
{
    public bool Equals(ChannelMember? other) => other is not null && AccountId == other.AccountId;

    public override int GetHashCode() => AccountId.GetHashCode(StringComparison.Ordinal);
}

using Hasana.Application.Refusals;

namespace Hasana.Application.Agents;

/// <summary>An agent's call refused for its list named <paramref name="list" />, which holds more than the <paramref name="max" /> entries one call takes.</summary>
public sealed class AgentListTooLongException(string list, int max) : RefusedException(Refusal.AgentListTooLong)
{
    /// <summary>The reason, the list and how many entries it takes.</summary>
    public override string Message { get; } = $"Refused: {Refusal.AgentListTooLong}. {list} takes at most {max} entries in one call, so nothing was changed; send fewer at a time.";
}

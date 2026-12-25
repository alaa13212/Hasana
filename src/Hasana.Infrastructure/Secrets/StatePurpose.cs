using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Secrets;

/// <summary>What a state is sealed for: its name, unlike any other's, how long the state opens, and what one that does not open is refused with.</summary>
internal sealed record StatePurpose(string Name, TimeSpan Lifetime, Refusal Refusal);

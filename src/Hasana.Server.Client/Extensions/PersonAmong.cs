using Hasana.Application.People;

namespace Hasana.Server.Client.Extensions;

/// <summary>The person with <paramref name="PersonId" /> among <paramref name="People" />, when there is one.</summary>
public readonly record struct PersonAmong(IEnumerable<PersonSummary>? People, long? PersonId);

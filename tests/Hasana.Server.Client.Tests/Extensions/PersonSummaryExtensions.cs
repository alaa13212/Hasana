using Hasana.Application.People;
using Hasana.Domain.People;

namespace Hasana.Server.Client.Tests.Extensions;

internal static class PersonSummaryExtensions
{
    /// <summary>The person as an Actor by themselves.</summary>
    public static ActorSummary AsActor(this PersonSummary person) => new(person.Id, person.Name, ActorKind.Person);
}

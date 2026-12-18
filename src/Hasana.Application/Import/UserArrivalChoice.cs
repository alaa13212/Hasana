using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>How an Asana user arrives.</summary>
public sealed class UserArrivalChoice
{
    public long UserId { get; set; }

    [DefinedValue(Refusal.UnknownArrival)]
    public PersonArrival Arrival { get; set; }
}

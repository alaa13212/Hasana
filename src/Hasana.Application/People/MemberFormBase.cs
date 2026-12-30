using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.People;

/// <summary>What adding a person to a Private project, portfolio or goal, or removing them, asks.</summary>
public abstract class MemberFormBase
{
    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.MissingPerson, Refusal.UnknownPerson)]
    public long? PersonId { get; set; }
}

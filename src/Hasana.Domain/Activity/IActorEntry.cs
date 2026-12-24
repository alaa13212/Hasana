using Hasana.Domain.People;
using Hasana.Domain.Rules;

namespace Hasana.Domain.Activity;

/// <summary>An activity entry whose Actor may be a Rule.</summary>
public interface IActorEntry
{
    ActorKind ActorKind { get; }

    /// <summary>The person behind the change; null when it was made by no person.</summary>
    Person? Actor { get; }

    /// <summary>The Rule that made the change; null for another Actor, and once the Rule's project was purged.</summary>
    Rule? Rule { get; }
}

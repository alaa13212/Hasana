namespace Hasana.Infrastructure.Import;

/// <summary>A share with the id of the person it names, whose row is held; null for an Asana team and for someone Hasana does not know.</summary>
internal readonly record struct HeldShare(AsanaShare Share, long? PersonId);

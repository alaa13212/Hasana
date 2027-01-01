namespace Hasana.Application.Filtering;

/// <summary>How many tasks have each value of a field, and how many have none.</summary>
/// <param name="Always">The tasks shown whatever the value, counted in neither of the others.</param>
public readonly record struct HeldValueNumbers(IReadOnlyDictionary<string, int> ByValue, int None, int Always);

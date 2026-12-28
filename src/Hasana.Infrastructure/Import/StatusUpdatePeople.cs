namespace Hasana.Infrastructure.Import;

/// <summary>The ids of the people that Status updates name, by their Asana ids.</summary>
/// <param name="Listed">Those of the authors and the people mentioned whom Asana lists among its users; an author not among them is a Former Asana user.</param>
/// <param name="Likers">Everyone who liked one of the updates.</param>
internal readonly record struct StatusUpdatePeople(IReadOnlyDictionary<string, long> Listed, IReadOnlyDictionary<string, long> Likers);
